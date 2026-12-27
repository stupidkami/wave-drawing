$ErrorActionPreference='Stop'
Push-Location "$PSScriptRoot\.."
try {
    $base = New-Item -ItemType Directory -Path ("artifacts\独立 验证 " + (Get-Date -Format 'yyyyMMdd-HHmmss-fff'))
    $single=New-Item -ItemType Directory -Path "$base\单文件"
    Copy-Item -LiteralPath release/WaveSketch.exe -Destination $single
    $src=(Get-Item -LiteralPath 'examples/建立时间 2ns.wsketch').FullName
    function Invoke-ExportCheck([string]$exe,[string]$ext,[string]$name) {
        $dest="$base\$name.$ext"
        $start=[System.Diagnostics.ProcessStartInfo]::new()
        $start.FileName=$exe
        $start.WorkingDirectory=Split-Path -Parent $exe
        $start.UseShellExecute=$false
        $start.Environment['PATH']="$env:WINDIR\System32;$env:WINDIR"
        $start.Environment['DOTNET_ROOT']="$base\NoRuntime"
        $start.Environment['DOTNET_ROOT_X64']="$base\NoRuntime"
        $start.Environment['DOTNET_MULTILEVEL_LOOKUP']='0'
        $start.Environment['DOTNET_BUNDLE_EXTRACT_BASE_DIR']="$base\bundle"
        $start.Arguments="--export ""$src"" ""$dest"""
        $p=[System.Diagnostics.Process]::Start($start)
        if(!$p.WaitForExit(45000) -or $p.ExitCode -ne 0){throw "$name $ext failed"}
        $size=(Get-Item -LiteralPath $dest).Length
        if ($size -lt 500){throw "Empty file $dest"}
        Write-Output "PASS $name $ext $size bytes"
    }
    foreach ($ext in 'png','svg','pdf') {Invoke-ExportCheck "$single\WaveSketch.exe" $ext 'single'}
    Expand-Archive -LiteralPath 'release/WaveSketch-portable-win-x64.zip' -DestinationPath "$base\portable"
    Invoke-ExportCheck "$base\portable\WaveSketch.exe" 'png' 'portable'
    if((Get-FileHash "$base\single.png").Hash -ne (Get-FileHash "$base\portable.png").Hash){throw 'PNG output differs'}
    Write-Output "PASS identical PNG files in $base"
    $src=(Get-Item -LiteralPath 'examples/混合信号.wsketch').FullName
    foreach ($ext in 'png','svg','pdf') { Invoke-ExportCheck "$single\WaveSketch.exe" $ext 'mixed' }
    Invoke-ExportCheck "$base\portable\WaveSketch.exe" 'png' 'mixed-portable'
    if ((Get-FileHash "$base\mixed.png").Hash -ne (Get-FileHash "$base\mixed-portable.png").Hash) {
        throw 'Mixed signal PNG output differs'
    }
    [xml]$svg=Get-Content -Raw -LiteralPath "$base\mixed.svg"
    if ($svg.GetElementsByTagName('path').Count -lt 10 -or $svg.GetElementsByTagName('image').Count -gt 0 -or
        !$svg.DocumentElement.InnerText.Contains('0xBF')) { throw 'Mixed signal SVG content invalid' }
    Write-Output "PASS mixed PNG identical, SVG $($svg.GetElementsByTagName('path').Count) paths"
} finally {Pop-Location}
