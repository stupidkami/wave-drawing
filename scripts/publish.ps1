param([switch]$Online)
$ErrorActionPreference='Stop'
Push-Location "$PSScriptRoot\.."
try {
    . .\.env\activate.ps1
    $source = if ($Online) { 'https://api.nuget.org/v3/index.json' } else { $env:NUGET_PACKAGES }
    $out = Join-Path 'artifacts' (Get-Date -Format 'yyyyMMdd-HHmmss-fff')
    foreach($package in 'single','portable'){
        $single=($package -eq 'single')
        dotnet publish src/WaveSketch/WaveSketch.csproj -c Release -r win-x64 --self-contained true --source $source -o "$out/$package" `
            "-p:PublishSingleFile=$single" "-p:IncludeNativeLibrariesForSelfExtract=$single" -p:PublishTrimmed=false -p:DebugType=None "-p:NuGetAudit=$($Online.IsPresent)"
        if ($LASTEXITCODE) { throw "Publish failed $package" }
    }
    New-Item -ItemType Directory -Path release -Force | Out-Null
    Copy-Item -LiteralPath "$out/single/WaveSketch.exe" -Destination 'release/WaveSketch.exe' -Force
    & "$PSScriptRoot/portable.ps1" -Folder "$out/portable"
    Get-ChildItem release -File | Select-Object Name,Length
} finally { Pop-Location }
