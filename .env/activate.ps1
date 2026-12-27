$env:DOTNET_ROOT = Join-Path $PSScriptRoot 'dotnet'
$env:DOTNET_ROOT_X64 = $env:DOTNET_ROOT
$env:DOTNET_CLI_HOME = Join-Path $PSScriptRoot 'dotnet-home'
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_CLI_WORKLOAD_UPDATE_NOTIFY_DISABLE = 'true'
$env:NUGET_PACKAGES = Join-Path $PSScriptRoot 'nuget'
$env:NUGET_HTTP_CACHE_PATH = Join-Path $PSScriptRoot 'cache'
$env:NUGET_PLUGINS_CACHE_PATH = Join-Path $PSScriptRoot 'cache\plugins'
$env:TEMP = Join-Path $PSScriptRoot 'temp'
$env:TMP = $env:TEMP
$env:NUGET_SCRATCH = Join-Path $env:TEMP 'NuGetScratch'
if (($env:Path -split ';')[0] -ne $env:DOTNET_ROOT) {
    $env:Path = "$env:DOTNET_ROOT;$env:Path"
}
