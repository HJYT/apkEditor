$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot

Write-Host '>> DEX engine'
Push-Location engine
& .\gradlew.bat fatJar --no-daemon
if ($LASTEXITCODE -ne 0) { Pop-Location; exit $LASTEXITCODE }
Pop-Location

Write-Host '>> desktop app'
dotnet build .\apkEditor.slnx -c Release
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

Write-Host 'done.  run:  dotnet run --project src\ApkEditor.App -c Release'
