# Construit les paquets Windows de ZeLynk : installeur et version portable.
#   pwsh scripts/package-windows.ps1 -Version 0.1.0 -Ffmpeg <dossier contenant ffmpeg.exe> [-Vigem <installeur ViGEmBus>]
# Sorties dans artifacts/ : ZeLynk-Windows-x64-Setup.exe et ZeLynk-Windows-x64-Portable.zip.
param(
    [Parameter(Mandatory)] [string] $Version,
    [Parameter(Mandatory)] [string] $Ffmpeg,
    [string] $Vigem = "",
    [string] $Iscc = ""
)
$ErrorActionPreference = "Stop"
$root = Split-Path $PSScriptRoot -Parent
$art = Join-Path $root "artifacts"
$pub = Join-Path $art "publish"
if (Test-Path $art) { Remove-Item $art -Recurse -Force }
New-Item -ItemType Directory -Force $pub | Out-Null

# Application autonome : le runtime .NET est inclus, rien à installer à côté.
dotnet publish (Join-Path $root "apps/windows/ZeLynk/ZeLynk.csproj") -c Release -r win-x64 --self-contained true `
    -p:Version=$Version -p:DebugType=none -p:GenerateDocumentationFile=false -o $pub -nologo
if ($LASTEXITCODE -ne 0) { throw "dotnet publish a échoué" }

# FFmpeg (build LGPL) dans son propre dossier, avec sa licence.
$ff = Join-Path $pub "ffmpeg"
New-Item -ItemType Directory -Force $ff | Out-Null
Copy-Item (Join-Path $Ffmpeg "ffmpeg.exe") $ff
foreach ($lic in @("LICENSE.txt", "LICENSE", "COPYING.LGPLv2.1", "COPYING.LGPLv3")) {
    $p = Get-ChildItem -Path (Split-Path $Ffmpeg -Parent), $Ffmpeg -Filter $lic -File -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($p) { Copy-Item $p.FullName (Join-Path $ff $lic) }
}
Copy-Item (Join-Path $root "LICENSE") $pub
Copy-Item (Join-Path $root "THIRD_PARTY_NOTICES.md") $pub

# Installeur.
if (-not $Iscc) {
    $Iscc = @(Get-Command ISCC.exe -ErrorAction SilentlyContinue | ForEach-Object Source) +
        @("${env:ProgramFiles(x86)}", "$env:ProgramFiles", "$env:LOCALAPPDATA\Programs" | ForEach-Object {
            Get-ChildItem -Path $_ -Filter "Inno Setup *" -Directory -ErrorAction SilentlyContinue |
                Sort-Object Name -Descending | ForEach-Object { Join-Path $_.FullName "ISCC.exe" } }) |
        Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}
if (-not $Iscc) { throw "Inno Setup (ISCC.exe) introuvable" }
$isArgs = @("/Q", "/DAppVersion=$Version", "/DFileVersion=$($Version.Split('-')[0])", "/DSourceDir=$pub", "/DOutputDir=$art")
if ($Vigem) { $isArgs += "/DVigemSetup=$((Resolve-Path $Vigem).Path)" }
& $Iscc @isArgs (Join-Path $root "packaging/windows/ZeLynk.iss")
if ($LASTEXITCODE -ne 0) { throw "Inno Setup a échoué" }

# Version portable : mêmes fichiers + marqueur « zelynk.portable » (données dans le dossier « data »).
$port = Join-Path $art "portable/ZeLynk"
New-Item -ItemType Directory -Force $port | Out-Null
Copy-Item (Join-Path $pub "*") $port -Recurse
Set-Content -Path (Join-Path $port "zelynk.portable") -Value "Les données de ZeLynk sont rangées dans le dossier data." -Encoding utf8
Compress-Archive -Path $port -DestinationPath (Join-Path $art "ZeLynk-Windows-x64-Portable.zip") -CompressionLevel Optimal

Get-ChildItem $art -File | ForEach-Object { "{0}  {1:N1} Mo" -f $_.Name, ($_.Length / 1MB) }
