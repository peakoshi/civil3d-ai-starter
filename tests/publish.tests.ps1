$ErrorActionPreference = 'Stop'
. (Join-Path (Split-Path -Parent $PSScriptRoot) 'scripts\bundle.ps1')

function Assert($condition, $message) {
    if (-not $condition) { throw $message }
}

$root = Join-Path ([IO.Path]::GetFullPath($env:TEMP)) ("MyTools' publish-" + [guid]::NewGuid().ToString('N'))
try {
    [IO.Directory]::CreateDirectory($root) | Out-Null
    $project = Join-Path $root 'test.proj'
    $targets = Join-Path (Split-Path -Parent $PSScriptRoot) 'src\MyTools\PublishDebug.targets'
    $fixture = @"
<Project>
  <PropertyGroup>
    <Configuration>Debug</Configuration>
    <RepoRoot>$([Security.SecurityElement]::Escape($root))\</RepoRoot>
    <TargetDir>$([Security.SecurityElement]::Escape($root))\</TargetDir>
    <TargetName>MyTools</TargetName>
    <TargetPath>$([Security.SecurityElement]::Escape((Join-Path $root 'MyTools.dll')))</TargetPath>
  </PropertyGroup>
  <ItemGroup>
    <ReferenceCopyLocalPaths Include="$([Security.SecurityElement]::Escape((Join-Path $root 'More.dll')))" />
  </ItemGroup>
  <Target Name="Build">
    <WriteLinesToFile File="$([Security.SecurityElement]::Escape((Join-Path $root 'MyTools.dll')))" Lines="tool" Overwrite="true" />
  </Target>
  <Import Project="$([Security.SecurityElement]::Escape($targets))" />
</Project>
"@
    [IO.File]::WriteAllText($project, $fixture)
    $dependency = Join-Path $root 'More.dll'
    [IO.File]::WriteAllText($dependency, 'dependency')
    $oldReceipt = Join-Path $root 'build\2025\Debug\current.txt'
    $newReceipt = Join-Path $root 'build\2026\Debug\current.txt'

    & dotnet msbuild $project -nologo -v:quiet -t:Build -p:Civil3DYear=2025
    Assert ($LASTEXITCODE -eq 0) 'Publishing the first snapshot failed.'
    $first = [IO.File]::ReadAllText($oldReceipt)
    $snapshot = Join-Path (Split-Path -LiteralPath $oldReceipt) (($first -split ' ')[0])
    Assert ([IO.File]::ReadAllText((Join-Path $snapshot 'More.dll')) -ceq 'dependency') 'A dependency is missing from the snapshot.'

    & dotnet msbuild $project -nologo -v:quiet -t:Build -p:Civil3DYear=2026
    Assert ($LASTEXITCODE -eq 0) 'Publishing a snapshot for another year failed.'
    Assert (Test-Path -LiteralPath $newReceipt) 'The second year has no receipt.'
    Assert ([IO.File]::ReadAllText($oldReceipt) -ceq $first) 'Publishing another year changed the first receipt.'

    & dotnet msbuild $project -nologo -v:quiet -t:Build -p:Civil3DYear=2025
    Assert ($LASTEXITCODE -eq 0) 'Replacing an existing receipt failed.'
    $second = [IO.File]::ReadAllText($oldReceipt)
    Assert ($second -cne $first) 'The receipt did not advance.'
    Assert (Test-Path -LiteralPath (Join-Path $snapshot 'MyTools.dll')) 'Replacement removed the previous snapshot.'

    [IO.File]::Delete($dependency)
    $failureOutput = & dotnet msbuild $project -nologo -v:quiet -t:Build -p:Civil3DYear=2025
    Assert ($LASTEXITCODE -ne 0 -and "$failureOutput" -match 'More\.dll') 'A missing dependency did not fail publication.'
    $global:LASTEXITCODE = 0
    Assert ([IO.File]::ReadAllText($oldReceipt) -ceq $second) 'A partial snapshot got a current receipt.'

    $tools = Join-Path (Split-Path -Parent $PSScriptRoot) 'src\MyTools\MyTools.csproj'
    foreach ($configuration in 'Debug', 'Release') {
        foreach ($year in 2025, 2026, 2027) {
            $copies = & dotnet msbuild $tools -nologo -getProperty:CopyLocalLockFileAssemblies "-p:Configuration=$configuration" "-p:Civil3DYear=$year"
            Assert ($LASTEXITCODE -eq 0 -and "$copies".Trim() -eq 'true') "The $configuration build for $year leaves out package DLLs."
        }
    }
    foreach ($project in $tools, (Join-Path (Split-Path -Parent $PSScriptRoot) 'src\Loader\Loader.csproj')) {
        $output = & dotnet msbuild $project -nologo -getProperty:OutputPath -p:Civil3DYear=2026
        Assert ($LASTEXITCODE -eq 0 -and $output -and -not [IO.Path]::IsPathRooted("$output".Trim())) "An apostrophe in the workspace path would break $project."
    }
    Write-Host 'Build publication checks passed: year isolation, atomic receipt replacement, missing dependency rejection, package DLLs in every build, and apostrophes in paths.'
} finally {
    if (Test-Path -LiteralPath $root) {
        Assert-MyToolsTree $root
        Remove-Item -LiteralPath $root -Recurse -Force
    }
}
