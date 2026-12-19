#Requires -Version 7.2
$ErrorActionPreference = 'Stop'
$repo = Split-Path -Parent $PSScriptRoot
$root = Join-Path ([IO.Path]::GetFullPath($env:TEMP)) ('MyTools-confirm-' + [guid]::NewGuid().ToString('N'))
$scripts = Join-Path $root 'scripts'

function Test-Answer([string]$Reply, [bool]$Proceed, [switch]$Closed, [switch]$Yes) {
    $info = [Diagnostics.ProcessStartInfo]::new()
    $info.FileName = $engine
    $info.Arguments = '-NoProfile -File scripts\setup.ps1 -EnableHotReload'
    if ($Yes) { $info.Arguments += ' -Yes' }
    $info.WorkingDirectory = $root
    $info.EnvironmentVariables['APPDATA'] = $root
    $info.UseShellExecute = $false
    $info.CreateNoWindow = $true
    $info.RedirectStandardInput = $true
    # A UTF-8 preamble on the pipe would turn the first "y" into a different answer.
    $info.StandardInputEncoding = [Text.Encoding]::ASCII
    $info.RedirectStandardOutput = $true
    $child = [Diagnostics.Process]::Start($info)
    try {
        if (-not $Closed) { $child.StandardInput.WriteLine($Reply) }
        $child.StandardInput.Close()
        $output = $child.StandardOutput.ReadToEnd()
        $child.WaitForExit()
        if ($output -notmatch 'Install the loader' -or $child.ExitCode -ne 0) { throw "Setup failed before confirmation. $output" }
        if (($output -match 'BUILD REQUESTED') -ne $Proceed) { throw "Unexpected confirmation result. $output" }
    } finally {
        $child.Dispose()
    }
}

try {
    [IO.Directory]::CreateDirectory($scripts) | Out-Null
    Copy-Item -LiteralPath (Join-Path $repo 'scripts\setup.ps1') -Destination $scripts
    Copy-Item -LiteralPath (Join-Path $repo 'Directory.Build.props') -Destination $root
    # Stop at the first attempt to create the build directory. Never build or install.
    @"
function Get-MyToolsDirectory([string]`$Path, [switch]`$Create, [switch]`$AllowMissing) {
    if (`$Create) { Write-Host 'BUILD REQUESTED'; exit 0 }
}
"@ | Set-Content -LiteralPath (Join-Path $scripts 'bundle.ps1') -Encoding ascii
    foreach ($engine in 'powershell.exe', 'pwsh.exe') {
        Test-Answer '' $false -Closed
        Test-Answer '' $false
        Test-Answer 'n' $false
        Test-Answer 'y' $true
        Test-Answer 'YES' $true
        Test-Answer '' $true -Closed -Yes
        Write-Host "Setup confirmation checks passed in $engine."
    }
} finally {
    if (Test-Path -LiteralPath $root) {
        . (Join-Path $repo 'scripts\bundle.ps1')
        Assert-MyToolsTree $root
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
