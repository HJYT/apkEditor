$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

$version = '1.0.0'
$outDir = Join-Path $PSScriptRoot "dist\apkEditor-$version"
$zipPath = Join-Path $PSScriptRoot "dist\apkEditor-$version-win-x64.zip"

Write-Host '>> stop running app'
Get-Process apkEditor -ErrorAction SilentlyContinue | Stop-Process -Force
Start-Sleep -Milliseconds 400

Write-Host '>> DEX engine fatJar'
Push-Location engine
& .\gradlew.bat fatJar --no-daemon
if ($LASTEXITCODE -ne 0) { Pop-Location; exit $LASTEXITCODE }
Pop-Location

if (Test-Path $outDir) { Remove-Item $outDir -Recurse -Force }
New-Item -ItemType Directory -Path $outDir | Out-Null

Write-Host '>> publish win-x64 self-contained'
dotnet publish .\src\ApkEditor.App\ApkEditor.App.csproj `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishReadyToRun=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $outDir
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Get-ChildItem $outDir -Recurse -Include *.pdb, ui-preview*.png | Remove-Item -Force -ErrorAction SilentlyContinue

$jarSrc = Join-Path $PSScriptRoot 'engine\build\libs\apk-engine.jar'
$jarDstDir = Join-Path $outDir 'engine'
if (-not (Test-Path (Join-Path $outDir 'engine\apk-engine.jar')) -and -not (Test-Path (Join-Path $outDir 'apk-engine.jar'))) {
    New-Item -ItemType Directory -Path $jarDstDir -Force | Out-Null
    Copy-Item $jarSrc (Join-Path $jarDstDir 'apk-engine.jar')
}

@"
apkEditor $version

Windows APK 工具箱。解压后运行 apkEditor.exe。

需要：
- Windows 10 1607 或更高（64 位）
- JDK 17 或更高（PATH 或 JAVA_HOME，设置里也可指定 java.exe）

本包已自带 .NET 运行时，不必再装 .NET 10。
"@ | Set-Content -Path (Join-Path $outDir '使用说明.txt') -Encoding UTF8

if (Test-Path $zipPath) { Remove-Item $zipPath -Force }
Write-Host ">> zip $zipPath"
Compress-Archive -Path (Join-Path $outDir '*') -DestinationPath $zipPath -CompressionLevel Optimal

Write-Host ''
Write-Host "folder  $outDir"
Write-Host "zip     $zipPath"
Get-ChildItem $outDir | Select-Object Name, Length | Format-Table -AutoSize
Get-Item $zipPath | Select-Object FullName, Length | Format-List
