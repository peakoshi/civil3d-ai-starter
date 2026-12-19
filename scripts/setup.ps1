<#
  Sets up MyTools on this computer. Double-click Setup.cmd to run it.

    -Yes              skip the install prompt for an approved unattended install
    -EnableHotReload  allow automatic loads from this trusted local workspace
    -Remove           take MyTools out of Civil 3D (your files stay where they are)

  Works in Windows PowerShell 5.1 and PowerShell 7. No admin rights needed.
#>
param(
    [switch]$Yes,
    [switch]$EnableHotReload,
    [switch]$Remove
)

$ErrorActionPreference = 'Stop'
$env:DOTNET_NOLOGO = '1'
. (Join-Path $PSScriptRoot 'bundle.ps1')

$repo = Split-Path -Parent $PSScriptRoot
$pluginFolder = Join-Path $env:APPDATA 'Autodesk\ApplicationPlugins\MyTools.bundle'
$localDotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
$seriesByYear = @{ 2024 = 'R24.3'; 2025 = 'R25.0'; 2026 = 'R25.1'; 2027 = 'R26.0' }

function Assert-Civil3DClosed {
    if (Get-Process -Name acad -ErrorAction SilentlyContinue) {
        throw 'Close Civil 3D and AutoCAD, then run setup again.'
    }
}

function Test-Sdk($exe, $major) {
    if (-not $exe -or -not (Test-Path -LiteralPath $exe -PathType Leaf)) { return $false }
    foreach ($line in (& $exe --list-sdks)) {
        if ($line -match '^(\d+)\.' -and [int]$Matches[1] -ge $major) { return $true }
    }
    return $false
}

try {
    Assert-Civil3DClosed
    if ($Remove) {
        if ($EnableHotReload) { throw 'Use -Remove or -EnableHotReload by itself.' }
        Remove-MyToolsBundle $pluginFolder
        Write-Host 'MyTools is out of Civil 3D.'
        exit 0
    }

    Get-MyToolsDirectory $repo | Out-Null
    Get-MyToolsDirectory (Split-Path -LiteralPath $pluginFolder) -AllowMissing | Out-Null

    $props = Get-Content -LiteralPath (Join-Path $repo 'Directory.Build.props') -Raw
    $props = [regex]::Replace($props, '<!--.*?-->', '', 'Singleline')
    $pinned = [regex]::Match($props, '<Civil3DYear>\s*(\d{4})\s*</Civil3DYear>')
    $year = 2026
    if ($pinned.Success) {
        $year = [int]$pinned.Groups[1].Value
        if (-not $seriesByYear.ContainsKey($year)) { throw "Civil 3D $year is unsupported." }
    } else {
        $programFiles = $env:ProgramW6432
        if (-not $programFiles) { $programFiles = $env:ProgramFiles }
        foreach ($installed in 2027, 2026, 2025, 2024) {
            if (Test-Path -LiteralPath (Join-Path $programFiles "Autodesk\AutoCAD $installed\C3D")) {
                $year = $installed
                break
            }
        }
    }

    $needMajor = if ($year -eq 2027) { 10 } else { 8 }
    $pathDotnet = Get-Command dotnet -CommandType Application -ErrorAction SilentlyContinue | Select-Object -First 1
    if (Test-Sdk $localDotnet $needMajor) {
        $dotnet = $localDotnet
    } elseif ($pathDotnet -and (Test-Sdk $pathDotnet.Source $needMajor)) {
        $dotnet = $pathDotnet.Source
    } else {
        throw "Install an approved .NET $needMajor SDK from Microsoft or ask IT to install it, then run setup again."
    }

    Write-Host "Build Civil 3D $year tools from $repo"
    Write-Host "Install the loader in $pluginFolder"
    if ($EnableHotReload) {
        Write-Host 'Automatic reload will run builds from this folder. Proceed only if you trust everyone who can write here.'
    }
    if (-not $Yes) {
        [string]$answer = Read-Host 'Build and install? [y/N]'
        if ($answer -notmatch '^(y|yes)$') { exit 0 }
    }

    $buildRoot = Get-MyToolsDirectory (Join-Path $repo "build\$year") -Create
    $setupId = [guid]::NewGuid().ToString('N')
    $scratch = Join-Path $buildRoot "setup-$setupId"
    try {
        & $dotnet build (Join-Path $repo 'MyTools.sln') -nologo -v quiet "-p:Civil3DYear=$year" "-p:SetupBuildId=$setupId"
        if ($LASTEXITCODE -ne 0) { throw 'The build failed. See the errors above.' }

        $useSystemMarker = Join-Path $repo 'build\use-system-dotnet'
        if (Test-Path -LiteralPath $useSystemMarker) { Assert-MyToolsFile $useSystemMarker }
        if ($dotnet -eq $localDotnet) {
            if (Test-Path -LiteralPath $useSystemMarker) { Remove-Item -LiteralPath $useSystemMarker -Force }
        } elseif (Test-Path -LiteralPath $localDotnet) {
            [IO.File]::WriteAllText($useSystemMarker, 'build.cmd uses the dotnet on PATH')
        }

        Assert-Civil3DClosed
        $install = @{
            Source = Join-Path $scratch 'MyTools.bundle'
            Destination = $pluginFolder
            Repo = $repo
            Series = $seriesByYear[$year]
            EnableHotReload = $EnableHotReload
        }
        Install-MyToolsBundle @install
    } finally {
        try {
            if (Get-MyToolsDirectory $scratch -AllowMissing) {
                Assert-MyToolsTree $scratch
                Remove-Item -LiteralPath $scratch -Recurse -Force
            }
        } catch {
            Write-Warning "Setup could not clear its temporary build folder: $scratch"
        }
    }

    Write-Host 'MyTools installed. Start Civil 3D and review any security prompt.'
    if ($EnableHotReload) {
        Write-Host 'Open a drawing, then type MYTOOLS to list the commands.'
    } else {
        Write-Host 'Open a drawing and type MYRELOAD, then MYTOOLS to list the commands.'
    }
    exit 0
} catch {
    Write-Host "Setup stopped: $($_.Exception.Message)" -ForegroundColor Red
    exit 1
}
