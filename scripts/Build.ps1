[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)][string]$GamePath,
    [string]$DotNet = 'dotnet',
    [string]$StagePath = '',
    [ValidateSet('Debug', 'Release')][string]$Configuration = 'Release'
)

$ErrorActionPreference = 'Stop'
$repository = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$game = (Resolve-Path -LiteralPath $GamePath).Path
if (!(Test-Path -LiteralPath (Join-Path $game 'hollow_knight_Data/Managed/Assembly-CSharp.dll'))) {
    throw 'GamePath must contain the supported game assemblies.'
}
$buildArguments = @(
    'build', (Join-Path $repository 'src/LilyMod/LilyMod.csproj'),
    '-c', $Configuration, '--nologo', '-v:minimal',
    ('-p:GameDir=' + $game), '-p:StagePlugin=false'
)
if ($StagePath) {
    $stage = [IO.Path]::GetFullPath($StagePath)
    if ($stage.StartsWith($game, [StringComparison]::OrdinalIgnoreCase)) {
        throw 'StagePath must be outside the game directory.'
    }
    $buildArguments = $buildArguments[0..($buildArguments.Length - 2)] + @(
        '-p:StagePlugin=true', ('-p:PluginOut=' + $stage)
    )
}
& $DotNet @buildArguments
if ($LASTEXITCODE -ne 0) { throw 'LilyMod build failed.' }
Write-Output ('Built DLL: ' + (Join-Path $repository ('src/LilyMod/bin/' + $Configuration + '/LilyMod.dll')))
