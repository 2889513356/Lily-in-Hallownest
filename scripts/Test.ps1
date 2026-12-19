[CmdletBinding()]
param([string]$DotNet = 'dotnet')

$ErrorActionPreference = 'Stop'
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
# Keep output deterministic; each project uses its own intermediate directory.
$projects = @(Get-ChildItem -LiteralPath (Join-Path $repository 'tools') -Filter '*Tests.csproj' -File | Sort-Object Name)
$projectPaths = @($projects.FullName) + @(Join-Path $repository 'tests/Architecture/ArchitectureTests.csproj')
$failed = @()
foreach ($projectPath in $projectPaths) {
    $arguments = @('run', '--project', $projectPath, '-c', 'Release')
    if ([IO.Path]::GetFileName($projectPath) -eq 'KnightFrictionTests.csproj') {
        $arguments += @('--', $repository)
    }
    & $DotNet @arguments
    if ($LASTEXITCODE -ne 0) { $failed += $projectPath }
}
if ($failed.Count) { throw ('Tests failed: ' + ($failed -join ', ')) }
