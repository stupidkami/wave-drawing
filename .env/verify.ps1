$ErrorActionPreference = 'Stop'
. "$PSScriptRoot\activate.ps1"
$cli = Join-Path $env:DOTNET_ROOT 'dotnet.exe'
Push-Location "$PSScriptRoot\check"
try {
    & $cli --version
    & $cli restore Check.csproj --locked-mode --source $env:NUGET_PACKAGES -p:NuGetAudit=false
    if ($LASTEXITCODE) { throw 'Offline restore failed' }
    & $cli build Check.csproj --no-restore -c Release --disable-build-servers
    if ($LASTEXITCODE) { throw 'Build failed' }
    & $cli 'bin\Release\net10.0-windows10.0.19041.0\Check.dll'
    if ($LASTEXITCODE) { throw 'Render check failed' }
} finally {
    Pop-Location
}
