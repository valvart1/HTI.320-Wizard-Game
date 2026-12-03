# Packs what Unity generated in the WandArena project into one archive for Tools/pull-arena.sh:
#   Assets/Arena and Assets/Quest: *.meta, the scene, materials, meshes, settings and post profiles (*.unity, *.mat, *.asset,
#                 *.lighting, *.prefab), the generated textures (Textures/Generated) and the repacked *_mask_* maps
#   ProjectSettings/ (all of it), Packages/manifest.json and packages-lock.json
# Code, shaders and downloaded assets are not packed: the Mac mirror is their source of truth.
# Usage: arena-pack.ps1 [-Project C:\Users\Magnus\Desktop\wizard_game\kinect\unity\WandArena] [-Out C:\kinect\tmp\arena\arena-pull.tgz]
param([string]$Project = 'C:\Users\Magnus\Desktop\wizard_game\kinect\unity\WandArena', [string]$Out = 'C:\kinect\tmp\arena\arena-pull.tgz')
$ErrorActionPreference = 'Stop'
Set-Location $Project
$extensions = '.meta', '.unity', '.mat', '.asset', '.lighting', '.prefab'
$files = @(Get-ChildItem Assets\Arena -Recurse -File | Where-Object {
    $extensions -contains $_.Extension -or $_.FullName -like '*\Textures\Generated\*' -or $_.Name -like '*_mask_*.png'
})
# The quest's downloaded textures are JPGs; every PNG under Assets\Quest is generated (masks, cookies, HUD icons).
if (Test-Path Assets\Quest) {
    $files += @(Get-ChildItem Assets\Quest -Recurse -File | Where-Object { $extensions -contains $_.Extension -or $_.Extension -eq '.png' })
}
$files += @(Get-ChildItem ProjectSettings -Recurse -File)
foreach ($extra in 'Assets\Arena.meta', 'Assets\Quest.meta', 'Packages\manifest.json', 'Packages\packages-lock.json') {
    if (Test-Path $extra) { $files += Get-Item $extra }
}
$root = (Get-Location).Path.TrimEnd('\') + '\'
$list = $files | ForEach-Object { $_.FullName.Substring($root.Length).Replace('\', '/') }
$listFile = [IO.Path]::ChangeExtension($Out, '.txt')
[IO.File]::WriteAllLines($listFile, [string[]]$list, (New-Object Text.UTF8Encoding($false)))   # no BOM: tar reads it
if (Test-Path $Out) { Remove-Item $Out -Force }
& tar -czf $Out -T $listFile
if ($LASTEXITCODE -ne 0) { "tar failed with exit code $LASTEXITCODE"; exit 1 }
"packed {0} files, {1:0.0} MB" -f $list.Count, ((Get-Item $Out).Length / 1MB)
