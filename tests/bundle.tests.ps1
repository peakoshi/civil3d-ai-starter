$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent $PSScriptRoot) 'scripts\bundle.ps1')

function Assert($condition, $message) {
    if (-not $condition) { throw $message }
}

function Expect-Failure([scriptblock]$Action, [string]$Message) {
    try { & $Action }
    catch {
        Assert ($_.Exception.Message -like $Message) "Unexpected failure: $_"
        return
    }
    throw "Expected failure: $Message"
}

$root = Join-Path ([IO.Path]::GetFullPath($env:TEMP)) ('MyTools-' + [guid]::NewGuid().ToString('N'))
$repo = Join-Path $root 'repo [checked]'
$source = Join-Path $root 'source [checked]'
$parent = Join-Path $root 'plugins [checked]'
$bundle = Join-Path $parent 'MyTools.bundle'
$previous = "$bundle.previous"
$dll = 'Contents\MyTools.Loader.dll'
$config = 'Contents\repo-path.txt'
$manifestName = 'PackageContents.xml'

try {
    [IO.Directory]::CreateDirectory($repo) | Out-Null
    [IO.Directory]::CreateDirectory((Join-Path $source 'Contents')) | Out-Null
    $manifest = [IO.File]::ReadAllText((Join-Path (Split-Path -Parent $PSScriptRoot) 'src\Loader\PackageContents.template.xml'))
    $first = $manifest.Replace('@SERIES@', 'R25.0')
    $second = $manifest.Replace('@SERIES@', 'R25.1')
    [IO.File]::WriteAllText((Join-Path $source $manifestName), $first)
    [IO.File]::WriteAllText((Join-Path $source $dll), 'old loader')
    Install-MyToolsBundle $source $bundle $repo 'R25.0' -EnableHotReload
    Assert (Test-Path -LiteralPath (Join-Path $bundle 'Contents\hot-reload.enabled')) 'Opt-in marker missing.'

    [IO.File]::WriteAllText((Join-Path $source $manifestName), $second)
    [IO.File]::WriteAllText((Join-Path $source $dll), 'new loader')

    Expect-Failure { Install-MyToolsBundle $source $bundle $repo 'R25.0' } '*manifest does not match*'
    Assert ([IO.File]::ReadAllText((Join-Path $bundle $manifestName)) -ceq $first) 'Manifest preflight modified the installed bundle.'

    & {
        function Move-MyToolsBundle($From, $To) {
            if ((Split-Path -Leaf $From) -like '.mytools-stage-*') { throw 'Injected final rename failure.' }
            [IO.Directory]::Move($From, $To)
        }
        Expect-Failure { Install-MyToolsBundle $source $bundle $root 'R25.1' } '*Injected final rename failure*'
    }

    Assert ([IO.File]::ReadAllText((Join-Path $bundle $dll)) -ceq 'old loader') 'Rollback lost the previous loader.'
    Assert ([IO.File]::ReadAllText((Join-Path $bundle $config)) -ceq $repo) 'Rollback published a new config.'
    Assert ([IO.File]::ReadAllText((Join-Path $bundle $manifestName)) -ceq $first) 'Rollback published a new manifest.'
    Assert (-not (Test-Path -LiteralPath $previous)) 'Rollback left the backup parked.'
    Assert (@(Get-ChildItem -LiteralPath $parent -Force -Filter '.mytools-stage-*').Count -eq 0) 'Rollback leaked staging files.'

    [IO.Directory]::Move($bundle, $previous)
    & {
        function Move-MyToolsBundle($From, $To) {
            if ($From -eq $bundle) { throw 'Injected old bundle lock.' }
            [IO.Directory]::Move($From, $To)
        }
        Expect-Failure { Install-MyToolsBundle $source $bundle $root 'R25.1' } '*Injected old bundle lock*'
    }
    Assert ([IO.File]::ReadAllText((Join-Path $bundle $dll)) -ceq 'old loader') 'Recovery lost the parked bundle.'

    $handle = Open-MyToolsBundleLock $parent
    try {
        Expect-Failure { Install-MyToolsBundle $source $bundle $root 'R25.1' } '*used by another process*'
        Assert ([IO.File]::ReadAllText((Join-Path $bundle $dll)) -ceq 'old loader') 'A competing setup modified the bundle.'
    } finally { $handle.Dispose() }

    Install-MyToolsBundle $source $bundle $root 'R25.1'
    Assert ([IO.File]::ReadAllText((Join-Path $bundle $dll)) -ceq 'new loader') 'Update did not replace the loader.'
    Assert ([IO.File]::ReadAllText((Join-Path $bundle $manifestName)) -ceq $second) 'Update did not replace the manifest.'
    Assert (-not (Test-Path -LiteralPath (Join-Path $bundle 'Contents\hot-reload.enabled'))) 'Default setup kept automatic reload enabled.'

    $target = Join-Path $root 'junction-target'
    [IO.Directory]::CreateDirectory($target) | Out-Null
    $link = Join-Path $bundle 'linked'
    New-Item -ItemType Junction -Path $link -Value $target | Out-Null
    try {
        Expect-Failure { Remove-MyToolsBundle $bundle } '*Linked item in plug-in bundle*'
        Assert (Test-Path -LiteralPath $target) 'Removal touched the junction target.'
    } finally { [IO.Directory]::Delete($link) }

    Remove-MyToolsBundle $bundle
    Assert (-not (Test-Path -LiteralPath $bundle)) 'Removal left the bundle installed.'
    Assert (Test-Path -LiteralPath $repo) 'Removal modified the workspace.'
    Write-Host 'Bundle tests passed: install, manifest rejection, rename rollback, interrupted swap recovery, lock, manual mode, junction rejection, removal.'
} finally {
    if (Test-Path -LiteralPath $root) {
        Assert-MyToolsTree $root
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
