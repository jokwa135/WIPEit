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
    if ($resourceNames -notcontains "Evanesco.FFmpeg.zip") {
        throw "Embedded resource Evanesco.FFmpeg.zip missing from dist\Evanesco.exe."
    }

    $exifStream = $assembly.GetManifestResourceStream("Evanesco.ExifTool.zip")
    if ($null -eq $exifStream) { throw "Embedded ExifTool resource stream unavailable." }
    $ffmpegStream = $assembly.GetManifestResourceStream("Evanesco.FFmpeg.zip")
    if ($null -eq $ffmpegStream) { throw "Embedded FFmpeg resource stream unavailable." }

    $runtimeType = $assembly.GetType("Evanesco.ToolRuntime", $true)
    $runtime = [Activator]::CreateInstance(
        $runtimeType,
        [Reflection.BindingFlags]"Instance,Public,NonPublic",
        $null,
        @($exifStream, $ffmpegStream),
        $null)
    $tool = [string]$runtimeType.GetProperty("ExifToolPath").GetValue($runtime, $null)
    $ffmpeg = [string]$runtimeType.GetProperty("FFmpegPath").GetValue($runtime, $null)

    $runnerType = $assembly.GetType("Evanesco.ToolRunner", $true)
    $runMethod = $runnerType.GetMethod(
        "RunAsync",
        [Reflection.BindingFlags]"Static,Public,NonPublic")

    $removerType = $assembly.GetType("Evanesco.Remover", $true)
    $removeMethod = $removerType.GetMethod(
        "RemoveAsync",
        [Reflection.BindingFlags]"Static,Public,NonPublic")
    $rewriteMethod = $removerType.GetMethod(
        "RewriteAsync",
        [Reflection.BindingFlags]"Static,Public,NonPublic")

    function Invoke-ExifTool([string]$arguments) {
        $task = $runMethod.Invoke($null, @($tool, $arguments))
        $task.GetAwaiter().GetResult()
    }

    function Invoke-Remover([string]$path) {
        $task = $removeMethod.Invoke($null, @($tool, $ffmpeg, $path))
        $task.GetAwaiter().GetResult()
    }

    function Invoke-Rewrite([string]$path, $profile) {
        $unwrapped = [Evanesco.RewriteProfile]($profile.PSObject.BaseObject)
        $task = $rewriteMethod.Invoke($null, @($tool, $ffmpeg, $path, $unwrapped))
        $task.GetAwaiter().GetResult()
    }

    $sample = Join-Path $testRoot "sample.jpg"
    [Convert]::FromBase64String("/9j/4AAQSkZJRgABAQAAAQABAAD/2wBDAP//////////////////////////////////////////////////////////////////////////////////////2wBDAf//////////////////////////////////////////////////////////////////////////////////////wAARCAABAAEDASIAAhEBAxEB/8QAFQABAQAAAAAAAAAAAAAAAAAAAAf/xAAUEAEAAAAAAAAAAAAAAAAAAAAA/9oADAMBAAIQAxAAAAF//8QAFBABAAAAAAAAAAAAAAAAAAAAAP/aAAgBAQABBQJ//8QAFBEBAAAAAAAAAAAAAAAAAAAAAP/aAAgBAwEBPwF//8QAFBEBAAAAAAAAAAAAAAAAAAAAAP/aAAgBAgEBPwF//8QAFBABAAAAAAAAAAAAAAAAAAAAAP/aAAgBAQAGPwJ//8QAFBABAAAAAAAAAAAAAAAAAAAAAP/aAAgBAQABPyF//9oADAMBAAIAAwAAABD/xAAUEQEAAAAAAAAAAAAAAAAAAAAA/9oACAEDAQE/EH//xAAUEQEAAAAAAAAAAAAAAAAAAAAA/9oACAECAQE/EH//xAAUEAEAAAAAAAAAAAAAAAAAAAAA/9oACAEBAAE/EH//2Q==") |
        Set-Content -LiteralPath $sample -Encoding Byte

    $quotedSample = [Evanesco.Core]::QuoteWindowsArgument($sample)
    [void](Invoke-ExifTool "-Comment=`"Evanesco integration`" -overwrite_original $quotedSample")
    $before = (Invoke-ExifTool "-s -s -s -Comment $quotedSample").Output.Trim()
    if ($before -ne "Evanesco integration") { throw "Failed to seed metadata." }

    $fileResult = Invoke-Remover $sample
    if ($fileResult.ExitCode -ne 0) { throw "Single-file removal failed: $($fileResult.Output)" }
    $after = (Invoke-ExifTool "-s -s -s -Comment $quotedSample").Output.Trim()
    if ($after) { throw "Metadata remains: $after" }

    Write-Host "PASS embedded runtime single-file metadata removal"

    $video = Join-Path $testRoot "video.mp4"
    & $ffmpeg -hide_banner -loglevel error -f lavfi -i color=size=16x16:rate=1:color=black -t 1 -c:v libx264 -pix_fmt yuv420p $video
    if ($LASTEXITCODE -ne 0) { throw "Failed to create MP4 fixture." }

    $quotedVideo = [Evanesco.Core]::QuoteWindowsArgument($video)
    [void](Invoke-ExifTool "-QuickTime:CreateDate=`"2020:01:02 03:04:05`" -QuickTime:ModifyDate=`"2020:01:02 03:04:05`" -TrackCreateDate=`"2020:01:02 03:04:05`" -TrackModifyDate=`"2020:01:02 03:04:05`" -MediaCreateDate=`"2020:01:02 03:04:05`" -MediaModifyDate=`"2020:01:02 03:04:05`" -Title=`"Evanesco video`" -overwrite_original $quotedVideo")
    $videoBefore = (Invoke-ExifTool "-s -s -s -QuickTime:CreateDate $quotedVideo").Output.Trim()
    if ($videoBefore -ne "2020:01:02 03:04:05") { throw "Failed to seed MP4 date metadata: $videoBefore" }

    $videoResult = Invoke-Remover $video
    if ($videoResult.ExitCode -ne 0) { throw "Video removal failed: $($videoResult.Output)" }
    $videoAfter = (Invoke-ExifTool "-s -s -s -QuickTime:CreateDate -QuickTime:ModifyDate -TrackCreateDate -TrackModifyDate -MediaCreateDate -MediaModifyDate -Title -Encoder $quotedVideo").Output.Trim()
    if ($videoAfter -match "2020:01:02|Evanesco video|Lavf") { throw "Video metadata remains: $videoAfter" }
    $videoWidth = (Invoke-ExifTool "-s -s -s -ImageWidth $quotedVideo").Output.Trim()
    if ($videoWidth -ne "16") { throw "Video stream damaged after remux: width=$videoWidth" }

    Write-Host "PASS ffmpeg MP4 metadata removal with stream intact"

    $audio = Join-Path $testRoot "audio.mp3"
    # ExifTool cannot write MP3/ID3, so the fixture metadata is baked in by ffmpeg.
    & $ffmpeg -hide_banner -loglevel error -f lavfi -i sine=frequency=440:duration=1 -c:a libmp3lame -q:a 9 -metadata title="Evanesco audio" -metadata artist="Evanesco artist" $audio
    if ($LASTEXITCODE -ne 0) { throw "Failed to create MP3 fixture." }

    $quotedAudio = [Evanesco.Core]::QuoteWindowsArgument($audio)
    $audioBefore = (Invoke-ExifTool "-s -s -s -Title $quotedAudio").Output.Trim()
    if ($audioBefore -ne "Evanesco audio") { throw "Failed to seed MP3 metadata: $audioBefore" }

    $audioResult = Invoke-Remover $audio
    if ($audioResult.ExitCode -ne 0) { throw "Audio removal failed: $($audioResult.Output)" }
    $audioAfter = (Invoke-ExifTool "-s -s -s -Title -Artist $quotedAudio").Output.Trim()
    if ($audioAfter -match "Evanesco") { throw "Audio metadata remains: $audioAfter" }
    $audioDuration = (Invoke-ExifTool "-s -s -s -Duration# $quotedAudio").Output.Trim()
    if (-not $audioDuration -or [double]$audioDuration -lt 0.9) { throw "Audio stream damaged after remux: duration=$audioDuration" }

    Write-Host "PASS ffmpeg MP3 metadata removal with stream intact"

    $nested = Join-Path $testRoot "folder\inside"
    New-Item -ItemType Directory -Force -Path $nested | Out-Null
    $first = Join-Path $testRoot "folder\first.jpg"
    $second = Join-Path $nested "second.jpg"
    $nestedVideo = Join-Path $nested "clip.mp4"
    Copy-Item -LiteralPath $sample -Destination $first
    Copy-Item -LiteralPath $sample -Destination $second
    & $ffmpeg -hide_banner -loglevel error -f lavfi -i color=size=16x16:rate=1:color=black -t 1 -c:v libx264 -pix_fmt yuv420p $nestedVideo
    if ($LASTEXITCODE -ne 0) { throw "Failed to create nested MP4 fixture." }
    [void](Invoke-ExifTool "-Comment=nested-one -overwrite_original $([Evanesco.Core]::QuoteWindowsArgument($first))")
    [void](Invoke-ExifTool "-Comment=nested-two -overwrite_original $([Evanesco.Core]::QuoteWindowsArgument($second))")
    [void](Invoke-ExifTool "-Title=nested-video -overwrite_original $([Evanesco.Core]::QuoteWindowsArgument($nestedVideo))")

    $folderResult = Invoke-Remover (Join-Path $testRoot "folder")
    if ($folderResult.ExitCode -ne 0) { throw "Recursive removal failed: $($folderResult.Output)" }
    $firstAfter = Invoke-ExifTool "-s -s -s -Comment $([Evanesco.Core]::QuoteWindowsArgument($first))"
    $secondAfter = Invoke-ExifTool "-s -s -s -Comment $([Evanesco.Core]::QuoteWindowsArgument($second))"
    $nestedAfter = $firstAfter.Output + $secondAfter.Output
    if ($nestedAfter.Trim()) { throw "Nested metadata remains: $nestedAfter" }
    $nestedVideoAfter = (Invoke-ExifTool "-s -s -s -Title $([Evanesco.Core]::QuoteWindowsArgument($nestedVideo))").Output.Trim()
    if ($nestedVideoAfter) { throw "Nested video metadata remains: $nestedVideoAfter" }
    if ($folderResult.Output -notmatch "1 video/audio file\(s\) remuxed") {
        throw "Folder summary missing ffmpeg count: $($folderResult.Output)"
    }

    Write-Host "PASS mixed-folder recursive removal (exiftool + ffmpeg)"

    # --- Filesystem-level scrub: Zone.Identifier + timestamps ---
    $zoned = Join-Path $testRoot "downloaded.jpg"
    Copy-Item -LiteralPath $sample -Destination $zoned
    Set-Content -LiteralPath $zoned -Stream "Zone.Identifier" -Value "[ZoneTransfer]`r`nZoneId=3`r`nReferrerUrl=https://example.com/`r`nHostUrl=https://example.com/downloaded.jpg`r`n"
    $zoneBefore = Get-Item -LiteralPath $zoned -Stream "Zone.Identifier" -ErrorAction SilentlyContinue
    if ($null -eq $zoneBefore) { throw "Failed to seed Zone.Identifier stream." }

    [void](Invoke-Remover $zoned)

    $zoneAfter = Get-Item -LiteralPath $zoned -Stream "Zone.Identifier" -ErrorAction SilentlyContinue
    if ($null -ne $zoneAfter) { throw "Zone.Identifier stream remains after removal." }
    $neutral = [DateTime]::SpecifyKind([DateTime]"2000-01-01T00:00:00", [DateTimeKind]::Utc)
    if ((Get-Item -LiteralPath $zoned).LastWriteTimeUtc -ne $neutral) {
        throw "Timestamp not neutralized: $((Get-Item -LiteralPath $zoned).LastWriteTimeUtc.ToString('o'))"
    }

    Write-Host "PASS Zone.Identifier removal and timestamp neutralization"

    # --- Rewrite: stamp a custom identity onto an image ---
    $rewriteImg = Join-Path $testRoot "rewrite.jpg"
    Copy-Item -LiteralPath $sample -Destination $rewriteImg
    $quotedRewriteImg = [Evanesco.Core]::QuoteWindowsArgument($rewriteImg)
    $profile = New-Object Evanesco.RewriteProfile
    $profile.Make = "Contoso"
    $profile.Model = "Cam X1"
    $profile.Software = "9.9"
    $profile.DateTimeExif = "2019:05:06 07:08:09"
    $profile.GpsLat = [double]37.7749
    $profile.GpsLon = [double]-122.4194
    $profile.Artist = "A Person"

    $rewriteResult = Invoke-Rewrite $rewriteImg $profile
    if ($rewriteResult.ExitCode -ne 0) { throw "Image rewrite failed: $($rewriteResult.Output)" }
    $rwMake = (Invoke-ExifTool "-s -s -s -Make $quotedRewriteImg").Output.Trim()
    $rwModel = (Invoke-ExifTool "-s -s -s -Model $quotedRewriteImg").Output.Trim()
    $rwDate = (Invoke-ExifTool "-s -s -s -DateTimeOriginal $quotedRewriteImg").Output.Trim()
    $rwLat = (Invoke-ExifTool "-s -s -s -GPSLatitude -n $quotedRewriteImg").Output.Trim()
    $rwLatRef = (Invoke-ExifTool "-s -s -s -GPSLatitudeRef $quotedRewriteImg").Output.Trim()
    $rwArtist = (Invoke-ExifTool "-s -s -s -Artist $quotedRewriteImg").Output.Trim()
    if ($rwMake -ne "Contoso") { throw "Rewrite Make wrong: $rwMake" }
    if ($rwModel -ne "Cam X1") { throw "Rewrite Model wrong: $rwModel" }
    if ($rwDate -ne "2019:05:06 07:08:09") { throw "Rewrite date wrong: $rwDate" }
    if ([Math]::Round([double]$rwLat, 3) -ne 37.775) { throw "Rewrite GPS latitude wrong: $rwLat" }
    if ($rwLatRef -notmatch "North") { throw "Rewrite GPS latitude ref wrong: $rwLatRef" }
    if ($rwArtist -ne "A Person") { throw "Rewrite Artist wrong: $rwArtist" }

    Write-Host "PASS image rewrite stamps make/model/date/GPS/artist"

    # --- Rewrite: stamp identity onto a video ---
    $rewriteVid = Join-Path $testRoot "rewrite.mp4"
    & $ffmpeg -hide_banner -loglevel error -f lavfi -i color=size=16x16:rate=1:color=black -t 1 -c:v libx264 -pix_fmt yuv420p $rewriteVid
    if ($LASTEXITCODE -ne 0) { throw "Failed to create rewrite MP4 fixture." }
    $quotedRewriteVid = [Evanesco.Core]::QuoteWindowsArgument($rewriteVid)

    $vidResult = Invoke-Rewrite $rewriteVid $profile
    if ($vidResult.ExitCode -ne 0) { throw "Video rewrite failed: $($vidResult.Output)" }
    # MP4's muxer accepts standard atoms (date, artist, copyright, GPS) but not
    # arbitrary make/model (those stick on MKV instead) - so assert the ones MP4 keeps.
    $vidCreate = (Invoke-ExifTool "-s -s -s -CreateDate $quotedRewriteVid").Output.Trim()
    $vidArtist = (Invoke-ExifTool "-s -s -s -Artist $quotedRewriteVid").Output.Trim()
    $vidGps = (Invoke-ExifTool "-s -s -s -GPSLatitude -n $quotedRewriteVid").Output.Trim()
    $vidEncoder = (Invoke-ExifTool "-s -s -s -Encoder $quotedRewriteVid").Output.Trim()
    if ($vidCreate -ne "2019:05:06 07:08:09") { throw "Video rewrite CreateDate wrong: $vidCreate" }
    if ($vidArtist -ne "A Person") { throw "Video rewrite Artist wrong: $vidArtist" }
    if ([Math]::Round([double]$vidGps, 3) -ne 37.775) { throw "Video rewrite GPS wrong: $vidGps" }
    if ($vidEncoder) { throw "Video rewrite leaked encoder tag: $vidEncoder" }
    $vidWidth = (Invoke-ExifTool "-s -s -s -ImageWidth $quotedRewriteVid").Output.Trim()
    if ($vidWidth -ne "16") { throw "Video stream damaged after rewrite: width=$vidWidth" }

    Write-Host "PASS video rewrite stamps date/artist/GPS, no encoder leak, stream intact"
}
finally {
    if ($null -ne $runtime) { $runtime.Dispose() }
    if ($null -ne $exifStream) { $exifStream.Dispose() }
    if ($null -ne $ffmpegStream) { $ffmpegStream.Dispose() }
    Write-Host "Test artifacts retained for inspection: $testRoot"
}
