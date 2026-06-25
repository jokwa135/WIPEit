$ErrorActionPreference = "Stop"

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$app = Join-Path $root "dist\Evanesco.exe"
$testRoot = Join-Path "D:\fordeletion" ("Evanesco.Integration." + [Guid]::NewGuid().ToString("N"))
$env:LC_ALL = $null
$env:LC_CTYPE = $null
$env:LANG = $null
$env:EVANESCO_RUNTIME_ROOT = "D:\AI\Runtimes\Evanesco\Temp"
$env:EVANESCO_FORDELETION_ROOT = "D:\fordeletion"

New-Item -ItemType Directory -Force -Path $testRoot | Out-Null
try {
    $assembly = [Reflection.Assembly]::LoadFrom($app)
    $resourceNames = @($assembly.GetManifestResourceNames())
    if ($resourceNames -notcontains "Evanesco.ExifTool.zip") {
        throw "Embedded resource Evanesco.ExifTool.zip missing from dist\Evanesco.exe."
    }

    $stream = $assembly.GetManifestResourceStream("Evanesco.ExifTool.zip")
    if ($null -eq $stream) { throw "Embedded ExifTool resource stream unavailable." }

    $runtimeType = $assembly.GetType("Evanesco.ExifToolRuntime", $true)
    $runtime = [Activator]::CreateInstance(
        $runtimeType,
        [Reflection.BindingFlags]"Instance,Public,NonPublic",
        $null,
        @($stream),
        $null)
    $tool = [string]$runtimeType.GetProperty("ExecutablePath").GetValue($runtime, $null)

    $runnerType = $assembly.GetType("Evanesco.ExifToolRunner", $true)
    $runMethod = $runnerType.GetMethod(
        "RunAsync",
        [Reflection.BindingFlags]"Static,Public,NonPublic")

    function Invoke-ExifTool([string]$arguments) {
        $task = $runMethod.Invoke($null, @($tool, $arguments))
        $task.GetAwaiter().GetResult()
    }

    $sample = Join-Path $testRoot "sample.jpg"
    [Convert]::FromBase64String("/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAP//////////////////////////////////////////////////////////////////////////////////////2wBDAf//////////////////////////////////////////////////////////////////////////////////////wAARCAABAAEDASIAAhEBAxEB/8QAFQABAQAAAAAAAAAAAAAAAAAAAAf/xAAUEAEAAAAAAAAAAAAAAAAAAAAA/9oADAMBAAIQAxAAAAF//8QAFBABAAAAAAAAAAAAAAAAAAAAAP/aAAgBAQABBQJ//8QAFBEBAAAAAAAAAAAAAAAAAAAAAP/aAAgBAwEBPwF//8QAFBEBAAAAAAAAAAAAAAAAAAAAAP/aAAgBAgEBPwF//8QAFBABAAAAAAAAAAAAAAAAAAAAAP/aAAgBAQAGPwJ//8QAFBABAAAAAAAAAAAAAAAAAAAAAP/aAAgBAQABPyF//9oADAMBAAIAAwAAABD/xAAUEQEAAAAAAAAAAAAAAAAAAAAA/9oACAEDAQE/EH//xAAUEQEAAAAAAAAAAAAAAAAAAAAA/9oACAECAQE/EH//xAAUEAEAAAAAAAAAAAAAAAAAAAAA/9oACAEBAAE/EH//2Q==") |
        Set-Content -LiteralPath $sample -Encoding Byte

    $quotedSample = [Evanesco.Core]::QuoteWindowsArgument($sample)
    [void](Invoke-ExifTool "-Comment=`"Evanesco integration`" -overwrite_original $quotedSample")
    $before = (Invoke-ExifTool "-s -s -s -Comment $quotedSample").Output.Trim()
    if ($before -ne "Evanesco integration") { throw "Failed to seed metadata." }

    $removeFile = [Evanesco.Core]::BuildExifToolArguments($sample)
    $fileResult = Invoke-ExifTool $removeFile
    if ($fileResult.ExitCode -ne 0) { throw "Single-file removal failed: $($fileResult.Output)" }
    $after = (Invoke-ExifTool "-s -s -s -Comment $quotedSample").Output.Trim()
    if ($after) { throw "Metadata remains: $after" }

    Write-Host "PASS embedded runtime single-file metadata removal"

    $nested = Join-Path $testRoot "folder\inside"
    New-Item -ItemType Directory -Force -Path $nested | Out-Null
    $first = Join-Path $testRoot "folder\first.jpg"
    $second = Join-Path $nested "second.jpg"
    Copy-Item -LiteralPath $sample -Destination $first
    Copy-Item -LiteralPath $sample -Destination $second
    [void](Invoke-ExifTool "-Comment=nested-one -overwrite_original $([Evanesco.Core]::QuoteWindowsArgument($first))")
    [void](Invoke-ExifTool "-Comment=nested-two -overwrite_original $([Evanesco.Core]::QuoteWindowsArgument($second))")

    $removeFolder = [Evanesco.Core]::BuildExifToolArguments((Join-Path $testRoot "folder"))
    $folderResult = Invoke-ExifTool $removeFolder
    if ($folderResult.ExitCode -ne 0) { throw "Recursive removal failed: $($folderResult.Output)" }
    $firstAfter = Invoke-ExifTool "-s -s -s -Comment $([Evanesco.Core]::QuoteWindowsArgument($first))"
    $secondAfter = Invoke-ExifTool "-s -s -s -Comment $([Evanesco.Core]::QuoteWindowsArgument($second))"
    $nestedAfter = $firstAfter.Output + $secondAfter.Output
    if ($nestedAfter.Trim()) { throw "Nested metadata remains: $nestedAfter" }

    Write-Host "PASS embedded runtime recursive nested-folder metadata removal"

    $ffmpeg = Get-Command ffmpeg.exe -ErrorAction Stop
    $video = Join-Path $testRoot "video.mp4"
    & $ffmpeg.Source -hide_banner -loglevel error -f lavfi -i color=size=16x16:rate=1:color=black -t 1 -c:v libx264 -pix_fmt yuv420p $video
    if ($LASTEXITCODE -ne 0) { throw "Failed to create MP4 fixture." }

    $quotedVideo = [Evanesco.Core]::QuoteWindowsArgument($video)
    [void](Invoke-ExifTool "-QuickTime:CreateDate=`"2020:01:02 03:04:05`" -QuickTime:ModifyDate=`"2020:01:02 03:04:05`" -TrackCreateDate=`"2020:01:02 03:04:05`" -TrackModifyDate=`"2020:01:02 03:04:05`" -MediaCreateDate=`"2020:01:02 03:04:05`" -MediaModifyDate=`"2020:01:02 03:04:05`" -Title=`"Evanesco video`" -overwrite_original $quotedVideo")
    $videoBefore = (Invoke-ExifTool "-s -s -s -QuickTime:CreateDate $quotedVideo").Output.Trim()
    if ($videoBefore -ne "2020:01:02 03:04:05") { throw "Failed to seed MP4 date metadata: $videoBefore" }

    $videoRemove = [Evanesco.Core]::BuildExifToolArguments($video)
    $videoResult = Invoke-ExifTool $videoRemove
    if ($videoResult.ExitCode -ne 0) { throw "Video removal failed: $($videoResult.Output)" }
    $videoAfter = (Invoke-ExifTool "-s -s -s -QuickTime:CreateDate -QuickTime:ModifyDate -TrackCreateDate -TrackModifyDate -MediaCreateDate -MediaModifyDate -Title $quotedVideo").Output.Trim()
    if ($videoAfter -match "2020:01:02|Evanesco video") { throw "Video metadata remains: $videoAfter" }

    Write-Host "PASS embedded runtime MP4 QuickTime metadata removal"
}
finally {
    if ($null -ne $runtime) { $runtime.Dispose() }
    if ($null -ne $stream) { $stream.Dispose() }
    Write-Host "Test artifacts retained for inspection: $testRoot"
}
