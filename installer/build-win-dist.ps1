param(
    [string]$Version = "2.0.1"
)

$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$Exe = Join-Path $Root 'target\release\wipeit.exe'
if (-not (Test-Path $Exe)) {
    throw "Build release first: cargo build --release -p wipeit --features custom-protocol --jobs 4"
}

$Dist = Join-Path $Root 'dist'
$Stage = Join-Path $Dist "WIPEit-$Version-win-x64"
if (Test-Path $Stage) {
    $retired = "D:\fordeletion\WIPEit\stage-" + (Get-Date -Format 'yyyyMMddHHmmss')
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $retired) | Out-Null
    Move-Item $Stage $retired
}
New-Item -ItemType Directory -Force -Path $Stage | Out-Null

Copy-Item -Force $Exe (Join-Path $Stage 'wipeit.exe')
Copy-Item -Force (Join-Path $Root 'README.md') (Join-Path $Stage 'README.md')
Copy-Item -Force (Join-Path $Root 'LICENSE') (Join-Path $Stage 'LICENSE')
Copy-Item -Force (Join-Path $Root 'THIRD_PARTY_NOTICES.md') (Join-Path $Stage 'THIRD_PARTY_NOTICES.md')
Copy-Item -Force (Join-Path $Root 'PRIVACY.md') (Join-Path $Stage 'PRIVACY.md')

# Stage bundled engines from vendor/ into Stage\tools\ so Windows users get zero-config cleaning
$ToolsStage = Join-Path $Stage 'tools'
New-Item -ItemType Directory -Force -Path $ToolsStage | Out-Null
$Vendor = Join-Path $Root 'vendor'

if (Test-Path $Vendor) {
    $exifZip = Get-ChildItem $Vendor -Filter 'exiftool-*.zip' | Select-Object -First 1
    if ($exifZip) {
        $exifDir = Join-Path $ToolsStage 'exiftool'
        Expand-Archive -Path $exifZip.FullName -DestinationPath $exifDir -Force
        $kExe = Get-ChildItem $exifDir -Recurse -Filter 'exiftool(-k).exe' | Select-Object -First 1
        if ($kExe) {
            Rename-Item -Path $kExe.FullName -NewName 'exiftool.exe'
        }
    }

    $ffZip = Get-ChildItem $Vendor -Filter 'ffmpeg-*.zip' | Select-Object -First 1
    if ($ffZip) {
        $ffTmp = Join-Path $ToolsStage '_fftmp'
        $ffDir = Join-Path $ToolsStage 'ffmpeg'
        New-Item -ItemType Directory -Force -Path $ffDir | Out-Null
        Expand-Archive -Path $ffZip.FullName -DestinationPath $ffTmp -Force
        foreach ($bin in @('ffmpeg.exe', 'ffprobe.exe', 'LICENSE')) {
            $found = Get-ChildItem $ffTmp -Recurse -Filter $bin | Select-Object -First 1
            if ($found) { Copy-Item -Force $found.FullName (Join-Path $ffDir $found.Name) }
        }
        $retiredFf = "D:\fordeletion\WIPEit\fftmp-" + (Get-Date -Format 'yyyyMMddHHmmss')
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $retiredFf) | Out-Null
        Move-Item $ffTmp $retiredFf
    }

    $qpdfZip = Get-ChildItem $Vendor -Filter 'qpdf-*.zip' | Select-Object -First 1
    if ($qpdfZip) {
        $qpdfTmp = Join-Path $ToolsStage '_qpdftmp'
        $qpdfDir = Join-Path $ToolsStage 'qpdf'
        New-Item -ItemType Directory -Force -Path $qpdfDir | Out-Null
        Expand-Archive -Path $qpdfZip.FullName -DestinationPath $qpdfTmp -Force
        $qBinDir = (Get-ChildItem $qpdfTmp -Recurse -Filter 'qpdf.exe' | Select-Object -First 1).DirectoryName
        if ($qBinDir) {
            Copy-Item -Force "$qBinDir\*" $qpdfDir
        }
        $qLic = Get-ChildItem $qpdfTmp -Recurse -Filter 'LICENSE*' | Select-Object -First 1
        if ($qLic) { Copy-Item -Force $qLic.FullName (Join-Path $qpdfDir $qLic.Name) }
        $retiredQ = "D:\fordeletion\WIPEit\qpdftmp-" + (Get-Date -Format 'yyyyMMddHHmmss')
        New-Item -ItemType Directory -Force -Path (Split-Path -Parent $retiredQ) | Out-Null
        Move-Item $qpdfTmp $retiredQ
    }
}

$ZipPath = Join-Path $Dist "wipeit-$Version-win-x64.zip"
if (Test-Path $ZipPath) {
    $retiredZip = "D:\fordeletion\WIPEit\old-zip-" + (Get-Date -Format 'yyyyMMddHHmmss') + ".zip"
    New-Item -ItemType Directory -Force -Path (Split-Path -Parent $retiredZip) | Out-Null
    Move-Item $ZipPath $retiredZip
}
Compress-Archive -Path "$Stage\*" -DestinationPath $ZipPath -CompressionLevel Optimal

$HashLines = @()
$ZipHash = (Get-FileHash -Algorithm SHA256 $ZipPath).Hash.ToLower()
$HashLines += "$ZipHash  wipeit-$Version-win-x64.zip"

$IsccPath = 'D:\AI\Tools\InnoSetup6\ISCC.exe'
if (-not (Test-Path $IsccPath)) {
    $cmd = Get-Command iscc -ErrorAction SilentlyContinue
    if ($cmd) { $IsccPath = $cmd.Source }
}
if ($IsccPath -and (Test-Path $IsccPath)) {
    & $IsccPath "-DMyAppVersion=$Version" (Join-Path $Root 'installer\windows\wipeit.iss')
    if ($LASTEXITCODE -ne 0) { throw "ISCC failed with exit code $LASTEXITCODE" }
    $SetupExe = Join-Path $Dist "WIPEit-Setup-$Version-x64.exe"
    if (Test-Path $SetupExe) {
        $ExeHash = (Get-FileHash -Algorithm SHA256 $SetupExe).Hash.ToLower()
        $HashLines += "$ExeHash  WIPEit-Setup-$Version-x64.exe"
    }
}

$HashLines | Set-Content -Encoding utf8 (Join-Path $Dist 'SHA256SUMS.txt')
Write-Output "DIST_READY:"
$HashLines | ForEach-Object { Write-Output $_ }
