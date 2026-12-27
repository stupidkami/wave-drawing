param([Parameter(Mandatory)][string]$Folder)
$ErrorActionPreference='Stop'
$parts=Get-ChildItem -LiteralPath $Folder | Where-Object Extension -ne '.pdb'
Compress-Archive -LiteralPath $parts.FullName -DestinationPath "$PSScriptRoot/../release/WaveSketch-portable-win-x64.zip" -Force
