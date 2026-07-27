$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$compiler = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$zip = Join-Path $root "vendor\exiftool-13.59_64.zip"
$ffmpegZip = Join-Path $root "vendor\ffmpeg-8.1.2-essentials_win64.zip"
$qpdfZip = Join-Path $root "vendor\qpdf-12.3.2-win64.zip"
$icon = Join-Path $root "assets\Evanesco.ico"
$dist = Join-Path $root "dist"
$testExe = Join-Path "D:\fordeletion" ("Evanesco.Tests." + [Guid]::NewGuid().ToString("N") + ".exe")
$expectedHash = "44B512B25AF500724BA579D0A53C8FC5851628B692DD5E5D94AE4A15C2CBA9EC"
$expectedFFmpegHash = "7521B450AF3D54C09E8B05FBCB62466BA4CD574A2B15036EB953CBB1EE1A921A"
$expectedQpdfHash = "DDC4574DAED90CF5D86092D450D18668C07120AAEC0B2E83026737F14A7D7E18"
$env:EVANESCO_RUNTIME_ROOT = "D:\AI\Runtimes\Evanesco\Temp"
$env:EVANESCO_FORDELETION_ROOT = "D:\fordeletion"

if (!(Test-Path -LiteralPath $compiler)) {
    throw "Windows C# compiler missing: $compiler"
}

$actualHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $zip).Hash
if ($actualHash -ne $expectedHash) {
    throw "ExifTool ZIP hash mismatch. Expected $expectedHash, got $actualHash"
}

$actualFFmpegHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $ffmpegZip).Hash
if ($actualFFmpegHash -ne $expectedFFmpegHash) {
    throw "FFmpeg ZIP hash mismatch. Expected $expectedFFmpegHash, got $actualFFmpegHash"
}

$actualQpdfHash = (Get-FileHash -Algorithm SHA256 -LiteralPath $qpdfZip).Hash
if ($actualQpdfHash -ne $expectedQpdfHash) {
    throw "qpdf ZIP hash mismatch. Expected $expectedQpdfHash, got $actualQpdfHash"
}

if (Test-Path -LiteralPath $dist) {
    $oldDist = Join-Path "D:\fordeletion" ("Evanesco-dist-" + (Get-Date -Format "yyyyMMdd-HHmmss-fff"))
    Move-Item -LiteralPath $dist -Destination $oldDist
}
New-Item -ItemType Directory -Force -Path $dist | Out-Null

Push-Location $root
try {
    & $compiler /nologo /target:exe /out:$testExe `
        /reference:System.IO.Compression.dll `
        /reference:System.IO.Compression.FileSystem.dll `
        /reference:System.Xml.dll `
        /reference:System.Xml.Linq.dll `
        (Join-Path $root "tests\Tests.cs") `
        (Join-Path $root "src\Core.cs") `
        (Join-Path $root "src\Rewrite.cs") `
        (Join-Path $root "src\Encode.cs") `
        (Join-Path $root "src\CleanModel.cs") `
        (Join-Path $root "src\OfficePackage.cs") `
        (Join-Path $root "src\OfficeSanitizer.cs") `
        (Join-Path $root "src\OfficeCleaner.cs") `
        (Join-Path $root "src\Verifier.cs") `
        (Join-Path $root "src\FileSystemScrub.cs") `
        (Join-Path $root "src\ToolRuntime.cs") `
        (Join-Path $root "src\ToolRunner.cs") `
        (Join-Path $root "src\Remover.cs")
    if ($LASTEXITCODE -ne 0) { throw "Test compilation failed." }

    & $testExe
    if ($LASTEXITCODE -ne 0) { throw "Tests failed." }

    $appExe = Join-Path $dist "Evanesco.exe"
    & $compiler /nologo /target:winexe /optimize+ /platform:x64 /out:$appExe `
        /win32icon:$icon `
        /reference:System.Windows.Forms.dll `
        /reference:System.Drawing.dll `
        /reference:System.IO.Compression.dll `
        /reference:System.IO.Compression.FileSystem.dll `
        /reference:System.Xml.dll `
        /reference:System.Xml.Linq.dll `
        /resource:"$zip,Evanesco.ExifTool.zip" `
        /resource:"$ffmpegZip,Evanesco.FFmpeg.zip" `
        /resource:"$qpdfZip,Evanesco.Qpdf.zip" `
        /resource:"$icon,Evanesco.Icon.ico" `
        (Join-Path $root "src\AssemblyInfo.cs") `
        (Join-Path $root "src\Program.cs") `
        (Join-Path $root "src\MainForm.cs") `
        (Join-Path $root "src\RewriteForm.cs") `
        (Join-Path $root "src\CropForm.cs") `
        (Join-Path $root "src\SettingsForm.cs") `
        (Join-Path $root "src\Core.cs") `
        (Join-Path $root "src\Rewrite.cs") `
        (Join-Path $root "src\Encode.cs") `
        (Join-Path $root "src\CleanModel.cs") `
        (Join-Path $root "src\OfficePackage.cs") `
        (Join-Path $root "src\OfficeSanitizer.cs") `
        (Join-Path $root "src\OfficeCleaner.cs") `
        (Join-Path $root "src\Verifier.cs") `
        (Join-Path $root "src\FileSystemScrub.cs") `
        (Join-Path $root "src\ToolRuntime.cs") `
        (Join-Path $root "src\ToolRunner.cs") `
        (Join-Path $root "src\Remover.cs")
    if ($LASTEXITCODE -ne 0) { throw "App compilation failed." }
}
finally {
    Pop-Location
}

Write-Host "Built $appExe"
Write-Host "ExifTool SHA-256 $actualHash"
Write-Host "FFmpeg SHA-256 $actualFFmpegHash"
Write-Host "qpdf SHA-256 $actualQpdfHash"
