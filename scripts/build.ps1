param([switch]$Online)
$ErrorActionPreference='Stop'
Push-Location "$PSScriptRoot\.."
try {
    . .\.env\activate.ps1
    $source = if ($Online) { 'https://api.nuget.org/v3/index.json' } else { $env:NUGET_PACKAGES }
    dotnet build WaveSketch.sln -c Release --source $source "-p:NuGetAudit=$($Online.IsPresent)" -p:RuntimeIdentifiers=win-x64
    if ($LASTEXITCODE) { throw 'Build failed' }
    dotnet tests/CoreTests/bin/Release/net10.0/CoreTests.dll
    if ($LASTEXITCODE) { throw 'CoreTests failed' }
    dotnet tests/DesktopTests/bin/Release/net10.0-windows10.0.19041.0/win-x64/DesktopTests.dll
    if ($LASTEXITCODE) { throw 'DesktopTests failed' }
} finally { Pop-Location }
