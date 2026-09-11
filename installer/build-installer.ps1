# Builds SimpleAudioMixerSetup.msi from scratch: publishes the app as a self-contained
# single-file exe, then packages it with WiX. Run from anywhere; paths are relative to
# this script's own location.
#
# First-time setup (once per machine): dotnet tool install --global wix
#                                       wix extension add WixToolset.UI.wixext/5.0.2
#                                       wix extension add WixToolset.Util.wixext/5.0.2
# (run the "extension add" commands from this installer/ folder so its local .wix cache is used)

$ErrorActionPreference = "Stop"
$installerDir = $PSScriptRoot
$srcDir = Join-Path $installerDir "..\src"

Write-Host "Publishing SimpleAudioMixer.exe (self-contained, single file)..." -ForegroundColor Cyan
dotnet publish (Join-Path $srcDir "SimpleAudioMixer.csproj") -c Release -r win-x64 --self-contained true `
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -o (Join-Path $srcDir "publish")
if ($LASTEXITCODE -ne 0) { throw "dotnet publish failed." }

Write-Host "Building SimpleAudioMixerSetup.msi..." -ForegroundColor Cyan
Push-Location $installerDir
try {
    wix build Package.wxs -ext WixToolset.UI.wixext -ext WixToolset.Util.wixext -arch x64 -o SimpleAudioMixerSetup.msi
    if ($LASTEXITCODE -ne 0) { throw "wix build failed." }
} finally {
    Pop-Location
}

Write-Host "Done: $installerDir\SimpleAudioMixerSetup.msi" -ForegroundColor Green
