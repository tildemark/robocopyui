<#
.SYNOPSIS
    Builds BOTH release artifacts for RoboCopyUI:
      1. Standalone portable win-x64 executable: publish\win-x64\RoboCopyUI.exe (for Direct Download)
      2. Microsoft Store MSIX package:           publish\msix\RoboCopyUI_<version>_x64.msix
#>
[CmdletBinding()]
param(
    [string]$Version = "1.0.0.0"
)

$ErrorActionPreference = "Stop"
$repoRoot = Split-Path -Parent $PSScriptRoot
$exeOut = Join-Path $repoRoot "publish\win-x64"
$msixStage = Join-Path $repoRoot "publish\msix-stage"
$msixOutDir = Join-Path $repoRoot "publish\msix"
$msixFile = Join-Path $msixOutDir "RoboCopyUI_${Version}_x64.msix"

Write-Host "=== 1/3 Publishing standalone win-x64 RoboCopyUI.exe ===" -ForegroundColor Cyan
if (Test-Path $exeOut) { Remove-Item $exeOut -Recurse -Force }
dotnet publish (Join-Path $repoRoot "RoboCopyUI.csproj") `
    -c Release `
    -r win-x64 `
    --self-contained true `
    -p:PublishSingleFile=true `
    -p:IncludeNativeLibrariesForSelfExtract=true `
    -p:EnableCompressionInSingleFile=true `
    -p:DebugType=none `
    -p:DebugSymbols=false `
    -o $exeOut

$exePath = Join-Path $exeOut "RoboCopyUI.exe"
$exeHash = (Get-FileHash $exePath -Algorithm SHA256).Hash
Write-Host "Standalone EXE ready: $exePath" -ForegroundColor Green
Write-Host "SHA-256: $exeHash" -ForegroundColor Yellow

Write-Host "`n=== 2/3 Staging Microsoft Store MSIX layout ===" -ForegroundColor Cyan
if (Test-Path $msixStage) { Remove-Item $msixStage -Recurse -Force }
New-Item -ItemType Directory -Force -Path $msixStage, $msixOutDir | Out-Null

Copy-Item $exePath (Join-Path $msixStage "RoboCopyUI.exe")
Copy-Item (Join-Path $repoRoot "Package\AppxManifest.xml") (Join-Path $msixStage "AppxManifest.xml")
Copy-Item (Join-Path $repoRoot "Package\Assets") (Join-Path $msixStage "Assets") -Recurse

Write-Host "`n=== 3/3 Packing MSIX with Windows SDK makeappx.exe ===" -ForegroundColor Cyan
$makeAppx = Get-ChildItem "C:\Program Files (x86)\Windows Kits\10\bin" -Recurse -Filter "makeappx.exe" -ErrorAction SilentlyContinue |
    Where-Object { $_.FullName -like "*\x64\makeappx.exe" } |
    Sort-Object FullName -Descending |
    Select-Object -First 1 -ExpandProperty FullName

if (-not $makeAppx) {
    throw "makeappx.exe not found. Install the Windows 10/11 SDK to pack MSIX."
}

if (Test-Path $msixFile) { Remove-Item $msixFile -Force }
& $makeAppx pack /d $msixStage /p $msixFile /o

if ($LASTEXITCODE -ne 0) {
    throw "makeappx pack failed with exit code $LASTEXITCODE"
}

Write-Host "`n=== Release Build Complete ===" -ForegroundColor Green
Write-Host "Direct Download EXE : $exePath ($('{0:N2} MB' -f ((Get-Item $exePath).Length / 1MB)))"
Write-Host "Direct Download SHA : $exeHash"
Write-Host "Microsoft Store MSIX: $msixFile ($('{0:N2} MB' -f ((Get-Item $msixFile).Length / 1MB)))"
