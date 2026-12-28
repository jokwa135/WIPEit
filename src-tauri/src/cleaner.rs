use std::fs;
use std::path::{Path, PathBuf};
use std::sync::atomic::{AtomicBool, AtomicUsize, Ordering};
use std::sync::{Arc, Mutex};
use std::thread;

use walkdir::WalkDir;

use crate::fs_scrub;
use crate::inspector::{compute_diff, inspect_file};
use crate::isleit::IsleItClient;
use crate::models::{
    BatchProgressEvent, BatchSummary, CleanFileResult, CleanOptions, CropRegion, EncodeOptions,
    EncodeTier, FindingAction, MediaInfo, OutputMode, RewriteProfile,
};
use crate::office::{clean_office_file, is_office_file};
use crate::pdf::{is_pdf_file, rebuild_pdf};
use crate::rewrite::{
    append_ffmpeg_metadata_args, build_exiftool_rewrite_args, build_ffmpeg_rewrite_remux_args,
};
use crate::tools::{run_tool, run_tool_with_progress, ToolPaths};
use crate::verifier::verify_file;

pub const FFMPEG_EXTENSIONS: &[&str] = &[
    "mp4", "m4v", "mov", "3gp", "3g2", "mkv", "webm", "avi", "wmv", "flv", "mpg", "mpeg", "ts",
    "mts", "m2ts", "mp3", "m4a", "m4b", "aac", "flac", "ogg", "oga", "opus", "wav", "wma", "aiff",
    "aif", "mka",
];

const AUDIO_ONLY_EXTENSIONS: &[&str] = &["mp3", "aac", "flac", "wav", "wma", "aiff", "aif"];
const JPEG_EXTENSIONS: &[&str] = &["jpg", "jpeg", "jpe", "jfif"];
const IMAGE_EXTENSIONS: &[&str] = &[
    "jpg", "jpeg", "jpe", "jfif", "png", "webp", "tif", "tiff", "heic", "heif", "avif", "bmp",
    "gif", "dng", "cr2", "cr3", "nef", "arw", "raf", "orf", "rw2",
];

fn ext_lower(path: &Path) -> Option<String> {
    path.extension()
        .and_then(|e| e.to_str())
        .map(|s| s.to_ascii_lowercase())
}

pub fn is_ffmpeg_file(path: &Path) -> bool {
    ext_lower(path).is_some_and(|e| FFMPEG_EXTENSIONS.contains(&e.as_str()))
}

pub fn needs_codec_probe(path: &Path) -> bool {
    if !is_ffmpeg_file(path) {
        return false;
    }
    !ext_lower(path).is_some_and(|e| AUDIO_ONLY_EXTENSIONS.contains(&e.as_str()))
}

pub fn is_jpeg_file(path: &Path) -> bool {
    ext_lower(path).is_some_and(|e| JPEG_EXTENSIONS.contains(&e.as_str()))
}

pub fn classify_file_kind(path: &Path) -> &'static str {
    if is_office_file(path) {
        return "Document";
    }
    if is_pdf_file(path) {
        return "PDF";
    }
    if let Some(ext) = ext_lower(path) {
        if AUDIO_ONLY_EXTENSIONS.contains(&ext.as_str())
            || matches!(ext.as_str(), "m4a" | "m4b" | "ogg" | "oga" | "opus" | "mka")
        {
            return "Audio";
        }
        if FFMPEG_EXTENSIONS.contains(&ext.as_str()) {
            return "Video";
        }
        if IMAGE_EXTENSIONS.contains(&ext.as_str()) {
            return "Image";
        }
    }
    "File"
}

pub fn make_even(v: u32) -> u32 {
    v - (v % 2)
}

pub fn clamp_crop(crop: Option<CropRegion>, frame_w: u32, frame_h: u32) -> Option<CropRegion> {
    let c = crop?;
    if c.x >= frame_w || c.y >= frame_h {
        return None;
    }
    let x = make_even(c.x);
    let y = make_even(c.y);
    let width = make_even(c.width.min(frame_w.saturating_sub(x)));
    let height = make_even(c.height.min(frame_h.saturating_sub(y)));
    if width < 2 || height < 2 {
        return None;
    }
    Some(CropRegion { width, height, x, y })
}

pub fn build_video_filter(info: &MediaInfo, options: &EncodeOptions) -> String {
    if !info.has_video() || options.tier == EncodeTier::Standard {
        return String::new();
    }

    let mut filters: Vec<String> = Vec::new();
    let mut width = info.width;
    let mut height = info.height;

    let crop = clamp_crop(options.crop, width, height);
    if let Some(c) = crop {
        filters.push(format!("crop={}:{}:{}:{}", c.width, c.height, c.x, c.y));
        width = c.width;
        height = c.height;
    }

    if options.zoom_percent > 0.0 {
        let keep = (100.0 - options.zoom_percent).clamp(50.0, 100.0) / 100.0;
        let zw = make_even((width as f64 * keep).round() as u32);
        let zh = make_even((height as f64 * keep).round() as u32);
        if zw >= 2 && zh >= 2 && (zw != width || zh != height) {
            filters.push(format!("crop={zw}:{zh}"));
            width = zw;
            height = zh;
        }
    }

    if options.tier == EncodeTier::Maximum {
        filters.push("hqdn3d=8:6:12:9".into());
        let target = make_even(height / 2);
        if target >= 240 {
            filters.push(format!("scale=-2:{target}:flags=lanczos"));
            if options.restore_resolution {
                let rw = if crop.is_none() {
                    make_even(info.width)
                } else {
                    width
                };
                let rh = if crop.is_none() {
                    make_even(info.height)
                } else {
                    height
                };
                filters.push(format!("scale={rw}:{rh}:flags=lanczos"));
            }
        }
    }

    filters.join(",")
}

pub fn parse_media_info(output: &str) -> MediaInfo {
    let mut info = MediaInfo::default();
    for line in output.lines() {
        let Some((k, v)) = line.split_once('=') else {
            continue;
        };
        let key = k.trim();
        let val = v.trim();
        if val.is_empty() || val == "N/A" || val == "unknown" {
            continue;
        }
        match key {
            "codec_name" => info.video_codec = Some(val.to_ascii_lowercase()),
            "pix_fmt" => info.pixel_format = Some(val.to_ascii_lowercase()),
            "color_transfer" => info.color_transfer = Some(val.to_ascii_lowercase()),
            "width" => {
                if let Ok(n) = val.parse::<u32>() {
                    info.width = n;
                }
            }
            "height" => {
                if let Ok(n) = val.parse::<u32>() {
                    info.height = n;
                }
            }
            "duration" => {
                if let Ok(d) = val.parse::<f64>() {
                    info.duration_seconds = d;
                }
            }
            _ => {}
        }
    }
    info
}

pub fn probe_media_info(tools: &ToolPaths, path: &Path) -> Option<MediaInfo> {
    let ffprobe = tools.ffprobe.as_ref()?;
    let args = vec![
        "-v".into(),
        "error".into(),
        "-select_streams".into(),
        "v:0".into(),
        "-show_entries".into(),
        "stream=codec_name,pix_fmt,width,height,color_transfer:format=duration".into(),
        "-of".into(),
        "default=noprint_wrappers=1".into(),
        path.to_string_lossy().to_string(),
    ];
    let out = run_tool(ffprobe, &args).ok()?;
    Some(parse_media_info(&out.stdout))
}

pub fn build_exiftool_clean_args(path: &Path) -> Vec<String> {
    vec![
        "-api".into(),
        "LargeFileSupport=1".into(),
        "-all=".into(),
        "-QuickTime:CreateDate=".into(),
        "-QuickTime:ModifyDate=".into(),
        "-TrackCreateDate=".into(),
        "-TrackModifyDate=".into(),
        "-MediaCreateDate=".into(),
        "-MediaModifyDate=".into(),
        "-overwrite_original".into(),
        path.to_string_lossy().to_string(),
    ]
}

pub fn build_ffmpeg_remux_args(input: &Path, output: &Path, video_codec: Option<&str>) -> Vec<String> {
    let mut args = vec![
        "-hide_banner".into(),
        "-nostdin".into(),
        "-loglevel".into(),
        "error".into(),
        "-y".into(),
        "-i".into(),
        input.to_string_lossy().to_string(),
        "-map".into(),
        "0:V?".into(),
        "-map".into(),
        "0:a?".into(),
        "-map".into(),
        "0:s?".into(),
        "-map_metadata".into(),
        "-1".into(),
        "-map_chapters".into(),
        "-1".into(),
        "-c".into(),
        "copy".into(),
    ];
    if video_codec == Some("h264") {
        args.push("-bsf:v".into());
        args.push("filter_units=remove_types=6".into());
    }
    args.extend([
        "-fflags".into(),
        "+bitexact".into(),
        "-flags:v".into(),
        "+bitexact".into(),
        "-flags:a".into(),
        "+bitexact".into(),
        output.to_string_lossy().to_string(),
    ]);
    args
}

pub fn build_ffmpeg_reencode_args(
    input: &Path,
    output: &Path,
    info: &MediaInfo,
    options: &EncodeOptions,
    profile: Option<&RewriteProfile>,
) -> Vec<String> {
    let mut args = vec![
        "-hide_banner".into(),
        "-nostdin".into(),
        "-loglevel".into(),
        "error".into(),
        "-progress".into(),
        "pipe:1".into(),
        "-y".into(),
        "-i".into(),
        input.to_string_lossy().to_string(),
        "-map".into(),
        "0:V:0?".into(),
        "-map".into(),
        "0:a?".into(),
        "-map_metadata".into(),
        "-1".into(),
        "-map_chapters".into(),
        "-1".into(),
    ];

    if let Some(p) = profile {
        append_ffmpeg_metadata_args(&mut args, p);
    }

    let filter = build_video_filter(info, options);
    if !filter.is_empty() {
        args.push("-vf".into());
        args.push(filter);
    }

    let pix_fmt = if info.is_ten_bit() {
        "yuv420p10le"
    } else {
        "yuv420p"
    };
    let crf = if options.tier == EncodeTier::Maximum {
        "20"
    } else {
        "18"
    };

    args.extend([
        "-c:v".into(),
        "libx264".into(),
        "-preset".into(),
        "medium".into(),
        "-crf".into(),
        crf.into(),
        "-pix_fmt".into(),
        pix_fmt.into(),
    ]);
    if pix_fmt == "yuv420p10le" {
        args.extend(["-profile:v".into(), "high10".into()]);
    }
    if info.is_hdr() {
        if let Some(trc) = &info.color_transfer {
            args.extend([
                "-color_trc".into(),
                trc.clone(),
                "-colorspace".into(),
                "bt2020nc".into(),
                "-color_primaries".into(),
                "bt2020".into(),
            ]);
        }
    }

    args.extend([
        "-bsf:v".into(),
        "filter_units=remove_types=6".into(),
        "-c:a".into(),
        "aac".into(),
        "-b:a".into(),
        "192k".into(),
        "-movflags".into(),
        "use_metadata_tags+faststart".into(),
        "-fflags".into(),
        "+bitexact".into(),
        "-flags:v".into(),
        "+bitexact".into(),
        "-flags:a".into(),
        "+bitexact".into(),
        output.to_string_lossy().to_string(),
    ]);
    args
}

pub fn build_jpeg_normalize_args(input: &Path, output: &Path) -> Vec<String> {
    vec![
        "-hide_banner".into(),
        "-nostdin".into(),
        "-loglevel".into(),
        "error".into(),
        "-y".into(),
        "-i".into(),
        input.to_string_lossy().to_string(),
        "-map_metadata".into(),
        "-1".into(),
        "-q:v".into(),
        "2".into(),
        "-fflags".into(),
        "+bitexact".into(),
        "-flags:v".into(),
        "+bitexact".into(),
        output.to_string_lossy().to_string(),
    ]
}

pub fn parse_ffmpeg_progress_seconds(line: &str) -> Option<f64> {
    let rest = line.strip_prefix("out_time_ms=")?;
    let digits: String = rest.chars().take_while(|c| c.is_ascii_digit()).collect();
    let us: f64 = digits.parse().ok()?;
    Some(us / 1_000_000.0)
}

pub fn build_copy_output_path(path: &Path) -> PathBuf {
    let parent = path.parent().unwrap_or_else(|| Path::new("."));
    let stem = path
        .file_stem()
        .and_then(|s| s.to_str())
        .unwrap_or("file");
    let ext = path
        .extension()
        .and_then(|s| s.to_str())
        .map(|e| format!(".{e}"))
        .unwrap_or_default();

    let mut candidate = parent.join(format!("{stem}.cleaned{ext}"));
    let mut counter = 2usize;
    while candidate.exists() {
        candidate = parent.join(format!("{stem}.cleaned-{counter}{ext}"));
        counter += 1;
    }
    candidate
}

fn build_temp_sibling(path: &Path) -> PathBuf {
    let parent = path.parent().unwrap_or_else(|| Path::new("."));
    let stem = path
        .file_stem()
        .and_then(|s| s.to_str())
        .unwrap_or("file");
    let ext = path
        .extension()
        .and_then(|s| s.to_str())
        .map(|e| format!(".{e}"))
        .unwrap_or_default();
    parent.join(format!("{stem}.wipeit-tmp{ext}"))
}

/// Expands a list of file and/or folder paths recursively into concrete file paths.
pub fn expand_input_paths(inputs: &[PathBuf]) -> Vec<PathBuf> {
    let mut files = Vec::new();
    for input in inputs {
        if input.is_file() {
            files.push(input.clone());
        } else if input.is_dir() {
            for entry in WalkDir::new(input).into_iter().flatten() {
                if entry.file_type().is_file() {
                    let p = entry.into_path();
                    if p.to_string_lossy().contains(".wipeit-tmp") {
                        continue;
                    }
                    files.push(p);
                }
            }
        }
    }
    files
}

pub fn clean_single_file<F>(
    tools: &ToolPaths,
    source_path: &Path,
    options: &CleanOptions,
    cancel: &Arc<AtomicBool>,
    mut on_percent: F,
) -> CleanFileResult
where
    F: FnMut(u8),
{
    let mut opts = options.clone();
    opts.apply_safety_interlock();

    let file_name = source_path
        .file_name()
        .and_then(|s| s.to_str())
        .unwrap_or("unknown")
        .to_string();
    let file_kind = classify_file_kind(source_path).to_string();

    if !source_path.is_file() {
        return CleanFileResult {
            source_path: source_path.to_string_lossy().to_string(),
            output_path: source_path.to_string_lossy().to_string(),
            file_name,
            file_kind,
            succeeded: false,
            verified_clean: false,
            message: "File does not exist.".into(),
            tags_removed: 0,
            tags_remaining: 0,
            findings: vec![],
            before: None,
            after: None,
            diff: None,
        };
    }

    // 1. Pre-wipe inspection snapshot for Before -> After diff
    let before = inspect_file(tools, source_path).ok();
    on_percent(10);

    // 2. Copy mode duplicates before touching anything
    let target_path = if opts.output == OutputMode::Copy {
        let copy_dst = build_copy_output_path(source_path);
        if let Err(e) = fs::copy(source_path, &copy_dst) {
            return CleanFileResult {
                source_path: source_path.to_string_lossy().to_string(),
                output_path: copy_dst.to_string_lossy().to_string(),
                file_name,
                file_kind,
                succeeded: false,
                verified_clean: false,
                message: format!("Failed to create safe copy: {e}"),
                tags_removed: 0,
                tags_remaining: 0,
                findings: vec![],
                before,
                after: None,
                diff: None,
            };
        }
        copy_dst
    } else {
        source_path.to_path_buf()
    };

    let mut findings = Vec::new();
    let mut messages = Vec::new();
    let mut succeeded = true;
    let mut probed_info: Option<MediaInfo> = None;

    // 3. Dispatch to format-specific engine
    if is_office_file(&target_path) {
        let rep = clean_office_file(&target_path, &opts.documents);
        succeeded = rep.succeeded;
        messages.push(rep.message);
        findings.extend(rep.findings);
        on_percent(75);
    } else if is_ffmpeg_file(&target_path) {
        let Some(ffmpeg) = &tools.ffmpeg else {
            return CleanFileResult {
                source_path: source_path.to_string_lossy().to_string(),
                output_path: target_path.to_string_lossy().to_string(),
                file_name,
                file_kind,
                succeeded: false,
                verified_clean: false,
                message: "FFmpeg is not available. Install or bundle ffmpeg to clean video/audio."
                    .into(),
                tags_removed: 0,
                tags_remaining: 0,
                findings,
                before,
                after: None,
                diff: None,
            };
        };

        let info = if needs_codec_probe(&target_path) {
            probe_media_info(tools, &target_path).unwrap_or_default()
        } else {
            MediaInfo::default()
        };
        let reencode = opts.encode.tier != EncodeTier::Standard && info.has_video();
        let tmp = build_temp_sibling(&target_path);

        let tool_res = if reencode {
            let args = build_ffmpeg_reencode_args(
                &target_path,
                &tmp,
                &info,
                &opts.encode,
                opts.profile.as_ref(),
            );
            let total_secs = info.duration_seconds;
            run_tool_with_progress(ffmpeg, &args, cancel, |line| {
                if line.trim() == "progress=end" {
                    on_percent(85);
                } else if let Some(sec) = parse_ffmpeg_progress_seconds(line) {
                    if total_secs > 0.0 {
                        let pct = ((sec / total_secs) * 70.0).clamp(0.0, 70.0) as u8;
                        on_percent(15 + pct);
                    }
                }
            })
        } else {
            let args = match &opts.profile {
                Some(profile) => build_ffmpeg_rewrite_remux_args(
                    &target_path.to_string_lossy(),
                    &tmp.to_string_lossy(),
                    profile,
                    info.video_codec.as_deref(),
                ),
                None => build_ffmpeg_remux_args(&target_path, &tmp, info.video_codec.as_deref()),
            };
            run_tool(ffmpeg, &args)
        };

        match tool_res {
            Ok(out)
                if out.exit_code == 0
                    && !cancel.load(Ordering::Relaxed)
                    && tmp.is_file()
                    && fs::metadata(&tmp).map(|m| m.len() > 0).unwrap_or(false) =>
            {
                if let Err(e) = fs::remove_file(&target_path).and_then(|_| fs::rename(&tmp, &target_path)) {
                    let _ = fs::remove_file(&tmp);
                    succeeded = false;
                    messages.push(format!("Failed to finalize media output: {e}"));
                } else {
                    messages.push(if reencode {
                        format!("Re-encoded ({:?}) with bitexact metadata strip", opts.encode.tier)
                    } else if opts.profile.is_some() {
                        "Rewritten with lossless remux".into()
                    } else {
                        "Cleaned with lossless remux".into()
                    });
                }
            }
            Ok(out) => {
                let _ = fs::remove_file(&tmp);
                succeeded = false;
                if cancel.load(Ordering::Relaxed) {
                    messages.push("Cancelled.".into());
                } else {
                    messages.push(format!("FFmpeg failed: {}", out.combined()));
                }
            }
            Err(e) => {
                let _ = fs::remove_file(&tmp);
                succeeded = false;
                messages.push(e);
            }
        }
        probed_info = Some(info);
        on_percent(85);
    } else {
        // Images, PDFs, and other ExifTool-supported formats
        let Some(exiftool) = &tools.exiftool else {
            return CleanFileResult {
                source_path: source_path.to_string_lossy().to_string(),
                output_path: target_path.to_string_lossy().to_string(),
                file_name,
                file_kind,
                succeeded: false,
                verified_clean: false,
                message: "ExifTool is not available. Install or bundle exiftool to clean this file."
                    .into(),
                tags_removed: 0,
                tags_remaining: 0,
                findings,
                before,
                after: None,
                diff: None,
            };
        };

        let args = match &opts.profile {
            Some(p) => build_exiftool_rewrite_args(&target_path.to_string_lossy(), p),
            None => build_exiftool_clean_args(&target_path),
        };
        match run_tool(exiftool, &args) {
            Ok(out) => {
                if out.exit_code != 0 {
                    succeeded = false;
                }
                let combined = out.combined();
                if !combined.is_empty() {
                    messages.push(combined);
                }
            }
            Err(e) => {
                succeeded = false;
                messages.push(e);
            }
        }

        // Optional JPEG quantization normalization
        if succeeded && opts.normalize_encoder_fingerprints && is_jpeg_file(&target_path) {
            if let Some(ffmpeg) = &tools.ffmpeg {
                let tmp = build_temp_sibling(&target_path);
                let args = build_jpeg_normalize_args(&target_path, &tmp);
                if let Ok(out) = run_tool(ffmpeg, &args) {
                    if out.exit_code == 0
                        && tmp.is_file()
                        && fs::metadata(&tmp).map(|m| m.len() > 0).unwrap_or(false)
                        && fs::remove_file(&target_path)
                            .and_then(|_| fs::rename(&tmp, &target_path))
                            .is_ok()
                    {
                        messages.push("JPEG quantization tables normalized".into());
                    } else {
                        let _ = fs::remove_file(&tmp);
                    }
                }
            }
        }

        // Optional qpdf physical PDF rebuild
        if succeeded && opts.documents.rewrite_pdf && is_pdf_file(&target_path) {
            match rebuild_pdf(tools, &target_path) {
                Ok(m) => messages.push(m),
                Err(e) => messages.push(e),
            }
        }
        on_percent(85);
    }

    // 4. Filesystem scrub (ADS + neutral timestamps + optional filename randomization)
    let mut final_path = target_path.clone();
    if succeeded {
        let scrub = fs_scrub::scrub_file(&target_path, &opts.filesystem);
        final_path = scrub.final_path;
        if scrub.renamed {
            messages.push(format!(
                "Renamed to {}",
                final_path
                    .file_name()
                    .and_then(|s| s.to_str())
                    .unwrap_or("")
            ));
        }
    }

    // 5. Verification pass & post-wipe inspection
    let mut verified_clean = false;
    let after = if succeeded {
        inspect_file(tools, &final_path).ok()
    } else {
        None
    };

    if succeeded && opts.verify {
        let v_findings = verify_file(tools, &final_path, probed_info.as_ref(), &opts.encode);
        let failed_count = v_findings
            .iter()
            .filter(|f| f.action == FindingAction::Failed)
            .count();
        verified_clean = failed_count == 0 || opts.profile.is_some();
        findings.extend(v_findings);
    } else if succeeded {
        verified_clean = true;
    }

    let diff = match (&before, &after) {
        (Some(b), Some(a)) => Some(compute_diff(b, a)),
        _ => None,
    };

    let tags_removed = diff.as_ref().map(|d| d.removed_count).unwrap_or(0);
    let tags_remaining = diff.as_ref().map(|d| d.remaining_count).unwrap_or(0);
    on_percent(100);

    CleanFileResult {
        source_path: source_path.to_string_lossy().to_string(),
        output_path: final_path.to_string_lossy().to_string(),
        file_name,
        file_kind,
        succeeded,
        verified_clean,
        message: messages.join("\n"),
        tags_removed,
        tags_remaining,
        findings,
        before,
        after,
        diff,
    }
}

/// Processes a batch of files/folders using a bounded parallel worker pool,
/// emitting live progress events and updating ISLEit when present.
pub fn run_batch<F>(
    tools: &ToolPaths,
    inputs: &[PathBuf],
    options: &CleanOptions,
    cancel: Arc<AtomicBool>,
    isleit: Option<&IsleItClient>,
    on_progress: F,
) -> BatchSummary
where
    F: Fn(BatchProgressEvent) + Send + Sync + 'static,
{
    let files = expand_input_paths(inputs);
    let total = files.len();
    if total == 0 {
        return BatchSummary {
            total_files: 0,
            succeeded: 0,
            failed: 0,
            cancelled: false,
            total_tags_removed: 0,
            results: vec![],
        };
    }

    let workers = thread::available_parallelism()
        .map(|n| n.get().clamp(1, 4))
        .unwrap_or(2)
        .min(total);

    let queue: Arc<Mutex<Vec<(usize, PathBuf)>>> =
        Arc::new(Mutex::new(files.into_iter().enumerate().collect()));
    let results: Arc<Mutex<Vec<(usize, CleanFileResult)>>> =
        Arc::new(Mutex::new(Vec::with_capacity(total)));
    let completed = Arc::new(AtomicUsize::new(0));
    let on_progress = Arc::new(on_progress);
    let isleit_owned = isleit.cloned();

    let mut handles = Vec::with_capacity(workers);
    for _ in 0..workers {
        let q = Arc::clone(&queue);
        let res_vec = Arc::clone(&results);
        let done_counter = Arc::clone(&completed);
        let cancel_flag = Arc::clone(&cancel);
        let cb = Arc::clone(&on_progress);
        let tools_c = tools.clone();
        let opts_c = options.clone();
        let isleit_c = isleit_owned.clone();

        handles.push(thread::spawn(move || loop {
            if cancel_flag.load(Ordering::Relaxed) {
                break;
            }
            let next = {
                let mut guard = q.lock().unwrap();
                if guard.is_empty() {
                    None
                } else {
                    Some(guard.remove(0))
                }
            };
            let Some((idx, path)) = next else {
                break;
            };
            let fname = path
                .file_name()
                .and_then(|s| s.to_str())
                .unwrap_or("file")
                .to_string();

            cb(BatchProgressEvent {
                file_path: path.to_string_lossy().to_string(),
                file_name: fname.clone(),
                index: idx,
                total,
                file_percent: 5,
                status: "cleaning".into(),
            });

            let result = clean_single_file(&tools_c, &path, &opts_c, &cancel_flag, |pct| {
                cb(BatchProgressEvent {
                    file_path: path.to_string_lossy().to_string(),
                    file_name: fname.clone(),
                    index: idx,
                    total,
                    file_percent: pct,
                    status: if pct >= 100 { "done" } else { "cleaning" }.into(),
                });
            });

            let done_now = done_counter.fetch_add(1, Ordering::SeqCst) + 1;
            if let Some(ref client) = isleit_c {
                client.push_progress(done_now, total, &fname);
            }

            res_vec.lock().unwrap().push((idx, result));
        }));
    }

    for h in handles {
        let _ = h.join();
    }

    let mut ordered = Arc::try_unwrap(results).unwrap().into_inner().unwrap();
    ordered.sort_by_key(|(idx, _)| *idx);
    let final_results: Vec<CleanFileResult> = ordered.into_iter().map(|(_, r)| r).collect();

    let succeeded = final_results.iter().filter(|r| r.succeeded).count();
    let failed = final_results.iter().filter(|r| !r.succeeded).count();
    let total_tags_removed: usize = final_results.iter().map(|r| r.tags_removed).sum();
    let was_cancelled = cancel.load(Ordering::Relaxed);

    if let Some(client) = isleit {
        client.clear_widget();
        if !was_cancelled && succeeded > 0 {
            client.send_complete_toast(succeeded, total_tags_removed);
        }
    }

    BatchSummary {
        total_files: total,
        succeeded,
        failed,
        cancelled: was_cancelled,
        total_tags_removed,
        results: final_results,
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use tempfile::tempdir;

    #[test]
    fn video_filter_deep_and_maximum_with_crop_and_restore() {
        let info = MediaInfo {
            video_codec: Some("h264".into()),
            pixel_format: Some("yuv420p10le".into()),
            color_transfer: Some("smpte2084".into()),
            width: 1920,
            height: 1080,
            duration_seconds: 10.0,
        };
        let deep = EncodeOptions {
            tier: EncodeTier::Deep,
            zoom_percent: 1.0,
            crop: None,
            restore_resolution: false,
        };
        assert_eq!(build_video_filter(&info, &deep), "crop=1900:1068");

        let max = EncodeOptions {
            tier: EncodeTier::Maximum,
            zoom_percent: 1.0,
            crop: Some(CropRegion {
                width: 1001,
                height: 601,
                x: 11,
                y: 21,
            }),
            restore_resolution: true,
        };
        let vf = build_video_filter(&info, &max);
        assert!(vf.starts_with("crop=1000:600:10:20,"));
        assert!(vf.contains("hqdn3d=8:6:12:9"));
        assert!(vf.contains("scale=-2:296:flags=lanczos"));
        assert!(vf.ends_with("scale=990:594:flags=lanczos"));

        let args = build_ffmpeg_reencode_args(
            Path::new("in.mp4"),
            Path::new("out.mp4"),
            &info,
            &deep,
            None,
        );
        assert!(args.contains(&"yuv420p10le".to_string()));
        assert!(args.contains(&"high10".to_string()));
        assert!(args.contains(&"smpte2084".to_string()));
        assert!(args.contains(&"filter_units=remove_types=6".to_string()));
    }

    #[test]
    fn live_ffmpeg_and_exiftool_strip_synthetic_media_when_available() {
        let tools = ToolPaths::discover();
        let (Some(ffmpeg), Some(exiftool)) = (&tools.ffmpeg, &tools.exiftool) else {
            return; // Skip only if running on a headless machine with no tools
        };

        let dir = tempdir().unwrap();

        // 1. Generate synthetic MP4 with identifying metadata via ffmpeg
        let video_path = dir.path().join("clip.mp4");
        let gen = run_tool(
            ffmpeg,
            &[
                "-hide_banner".into(),
                "-loglevel".into(),
                "error".into(),
                "-y".into(),
                "-f".into(),
                "lavfi".into(),
                "-i".into(),
                "color=c=black:s=320x240:d=0.5".into(),
                "-c:v".into(),
                "libx264".into(),
                "-metadata".into(),
                "artist=SecretAuthor".into(),
                "-metadata".into(),
                "comment=HiddenNote".into(),
                video_path.to_string_lossy().to_string(),
            ],
        )
        .unwrap();
        assert_eq!(gen.exit_code, 0, "Synthetic MP4 generation failed: {}", gen.combined());

        let cancel = Arc::new(AtomicBool::new(false));
        let opts = CleanOptions::default(); // Standard lossless + Copy + Verify
        let res = clean_single_file(&tools, &video_path, &opts, &cancel, |_| {});
        assert!(res.succeeded, "Video clean failed: {}", res.message);
        assert!(Path::new(&res.output_path).is_file());
        assert_ne!(res.output_path, res.source_path);

        // Verify cleaned MP4 no longer exposes SecretAuthor
        let scan = run_tool(
            exiftool,
            &["-a".into(), "-G1".into(), "-s".into(), res.output_path.clone()],
        )
        .unwrap();
        assert!(!scan.stdout.contains("SecretAuthor"));
        assert!(!scan.stdout.contains("HiddenNote"));

        // 2. Generate synthetic JPEG, stamp GPS + Make via ExifTool, then wipe & verify
        let jpg_path = dir.path().join("photo.jpg");
        let gen_jpg = run_tool(
            ffmpeg,
            &[
                "-hide_banner".into(),
                "-loglevel".into(),
                "error".into(),
                "-y".into(),
                "-f".into(),
                "lavfi".into(),
                "-i".into(),
                "color=c=gray:s=64x64:d=0.1".into(),
                "-frames:v".into(),
                "1".into(),
                jpg_path.to_string_lossy().to_string(),
            ],
        )
        .unwrap();
        assert_eq!(gen_jpg.exit_code, 0);

        let stamp = run_tool(
            exiftool,
            &[
                "-overwrite_original".into(),
                "-Make=Leica".into(),
                "-Artist=CovertUser".into(),
                "-GPSLatitude=40.7128".into(),
                "-GPSLatitudeRef=N".into(),
                "-GPSLongitude=74.0060".into(),
                "-GPSLongitudeRef=W".into(),
                jpg_path.to_string_lossy().to_string(),
            ],
        )
        .unwrap();
        assert_eq!(stamp.exit_code, 0);

        let before = inspect_file(&tools, &jpg_path).unwrap();
        assert!(before.risk_score >= 50, "Expected high pre-wipe risk score, got {}", before.risk_score);

        let jpg_res = clean_single_file(&tools, &jpg_path, &opts, &cancel, |_| {});
        assert!(jpg_res.succeeded, "JPEG clean failed: {}", jpg_res.message);
        assert!(jpg_res.verified_clean);
        assert!(jpg_res.tags_removed >= 3);

        let after_scan = run_tool(
            exiftool,
            &["-a".into(), "-G1".into(), "-s".into(), jpg_res.output_path],
        )
        .unwrap();
        assert!(!after_scan.stdout.contains("CovertUser"));
        assert!(!after_scan.stdout.contains("Leica"));
    }
}
