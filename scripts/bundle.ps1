function Get-MyToolsDirectory {
    param([string]$Path, [switch]$Create, [switch]$AllowMissing)

    if ($Path -notmatch '^[A-Za-z]:\\[^:]*$') { throw 'A local drive path is required.' }
    $full = [IO.Path]::GetFullPath($Path)
    if ($full.TrimEnd('\') -ne $Path.TrimEnd('\')) { throw 'Use a normalized local path.' }
    $root = [IO.Path]::GetPathRoot($full)
    if ([IO.DriveInfo]::new($root).DriveType -ne [IO.DriveType]::Fixed) { throw 'A fixed local drive is required.' }

    $current = $root
    foreach ($part in $full.Substring($root.Length).Split('\', [StringSplitOptions]::RemoveEmptyEntries)) {
        $current = Join-Path $current $part
        $item = Get-Item -LiteralPath $current -Force -ErrorAction SilentlyContinue
        if (-not $item) {
            if ($Create) {
                [IO.Directory]::CreateDirectory($current) | Out-Null
                $item = Get-Item -LiteralPath $current -Force
            } elseif ($AllowMissing) {
                return
            } else {
                throw "Directory missing: $current"
            }
        }
        if (-not $item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
            throw "Expected a directory without links: $current"
        }
    }

    return $full
}

function Assert-MyToolsFile([string]$Path) {
    Get-MyToolsDirectory (Split-Path -LiteralPath $Path) | Out-Null
    $item = Get-Item -LiteralPath $Path -Force
    if ($item.PSIsContainer -or ($item.Attributes -band [IO.FileAttributes]::ReparsePoint)) {
        throw "Expected a file without links: $Path"
    }
}

function Assert-MyToolsTree([string]$Path) {
    Get-MyToolsDirectory $Path | Out-Null
    foreach ($child in Get-ChildItem -LiteralPath $Path -Force) {
        if ($child.Attributes -band [IO.FileAttributes]::ReparsePoint) {
            throw "Linked item in plug-in bundle: $($child.FullName)"
        }
        if ($child.PSIsContainer) { Assert-MyToolsTree $child.FullName }
    }
}

function Open-MyToolsBundleLock([string]$Parent) {
    $lock = Join-Path $Parent '.mytools-setup.lock'
    if (Test-Path -LiteralPath $lock) { Assert-MyToolsFile $lock }
    return [IO.File]::Open($lock, [IO.FileMode]::OpenOrCreate, [IO.FileAccess]::Write, [IO.FileShare]::None)
}

function Restore-MyToolsBundle([string]$Destination, [string]$Backup) {
    if (-not (Get-MyToolsDirectory $Backup -AllowMissing)) { return }

    Assert-MyToolsTree $Backup
    if (Get-MyToolsDirectory $Destination -AllowMissing) {
        Assert-MyToolsTree $Destination
        Remove-Item -LiteralPath $Backup -Recurse -Force
    } else {
        [IO.Directory]::Move($Backup, $Destination)
    }
}

function Move-MyToolsBundle([string]$Source, [string]$Destination) {
    [IO.Directory]::Move($Source, $Destination)
}

function Install-MyToolsBundle {
    param([string]$Source, [string]$Destination, [string]$Repo, [string]$Series, [switch]$EnableHotReload)

    $repoPath = Get-MyToolsDirectory $Repo
    $manifest = Join-Path $Source 'PackageContents.xml'
    $loader = Join-Path $Source 'Contents\MyTools.Loader.dll'
    Assert-MyToolsFile $manifest
    Assert-MyToolsFile $loader
    if ((Get-Item -LiteralPath $loader).Length -eq 0) { throw 'The loader DLL is empty.' }

    $xml = [xml]::new()
    $reader = [Xml.XmlReader]::Create($manifest, [Xml.XmlReaderSettings]::new())
    try { $xml.Load($reader) } finally { $reader.Dispose() }
    $components = $xml.SelectNodes('/ApplicationPackage/Components/ComponentEntry')
    if ($components.Count -ne 1 -or $components[0].ModuleName -cne './Contents/MyTools.Loader.dll' -or
        $components[0].RuntimeRequirements.Platform -cne 'Civil3D' -or
        $components[0].RuntimeRequirements.SeriesMin -cne $Series -or
        $components[0].RuntimeRequirements.SeriesMax -cne $Series) {
        throw 'The plug-in manifest does not match the selected Civil 3D version.'
    }

    $parent = Get-MyToolsDirectory (Split-Path -LiteralPath $Destination) -Create
    $lock = Open-MyToolsBundleLock $parent
    try {
        $backup = "$Destination.previous"
        Restore-MyToolsBundle $Destination $backup
        $existing = Get-MyToolsDirectory $Destination -AllowMissing
        if ($existing) { Assert-MyToolsTree $Destination }

        $stage = Join-Path $parent ('.mytools-stage-' + [guid]::NewGuid().ToString('N'))
        try {
            $contents = Get-MyToolsDirectory (Join-Path $stage 'Contents') -Create
            Copy-Item -LiteralPath $manifest -Destination $stage
            Copy-Item -LiteralPath $loader -Destination $contents
            [IO.File]::WriteAllText((Join-Path $contents 'repo-path.txt'), $repoPath)
            if ($EnableHotReload) {
                [IO.File]::WriteAllText((Join-Path $contents 'hot-reload.enabled'), '')
            }

            if ($existing) { Move-MyToolsBundle $Destination $backup }
            try {
                Move-MyToolsBundle $stage $Destination
            } catch {
                if ($existing) {
                    try { Move-MyToolsBundle $backup $Destination }
                    catch { throw "Bundle recovery failed. The previous bundle is at $backup. Run setup again when Civil 3D is closed." }
                }
                throw
            }
        } finally {
            if (Get-MyToolsDirectory $stage -AllowMissing) {
                Assert-MyToolsTree $stage
                Remove-Item -LiteralPath $stage -Recurse -Force
            }
        }

        if ($existing) {
            try { Remove-Item -LiteralPath $backup -Recurse -Force }
            catch { Write-Warning "Bundle installed. Setup will retry removing the previous copy at $backup next time." }
        }
    } finally {
        $lock.Dispose()
    }
}

function Remove-MyToolsBundle([string]$Destination) {
    $parent = Get-MyToolsDirectory (Split-Path -LiteralPath $Destination) -AllowMissing
    if (-not $parent) { return }

    $lock = Open-MyToolsBundleLock $parent
    try {
        $backup = "$Destination.previous"
        Restore-MyToolsBundle $Destination $backup
        if (Get-MyToolsDirectory $Destination -AllowMissing) {
            Assert-MyToolsTree $Destination
            Move-MyToolsBundle $Destination $backup
            try { Remove-Item -LiteralPath $backup -Recurse -Force }
            catch { Write-Warning "Bundle disabled. To finish removal, run setup with -Remove again when Civil 3D is closed." }
        }
    } finally {
        $lock.Dispose()
    }
}
