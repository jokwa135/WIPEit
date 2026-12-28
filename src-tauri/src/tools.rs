use std::fs::{self, File};
use std::io::{BufRead, BufReader};
use std::path::{Path, PathBuf};
use std::process::{Command, Stdio};
use std::sync::atomic::{AtomicBool, Ordering};
use std::sync::Arc;

use walkdir::WalkDir;
use zip::ZipArchive;

use crate::models::{SingleToolStatus, ToolsDiagnostics};

#[cfg(windows)]
use std::os::windows::process::CommandExt;

#[cfg(windows)]
const CREATE_NO_WINDOW: u32 = 0x0800_0000;

#[derive(Debug, Clone)]
pub struct ToolPaths {
    pub exiftool: Option<PathBuf>,
    pub ffmpeg: Option<PathBuf>,
    pub ffprobe: Option<PathBuf>,
    pub qpdf: Option<PathBuf>,
}

#[derive(Debug, Clone)]
pub struct ToolOutput {
    pub exit_code: i32,
    pub stdout: String,
    pub stderr: String,
}

impl ToolOutput {
    pub fn combined(&self) -> String {
        match (self.stdout.trim().is_empty(), self.stderr.trim().is_empty()) {
            (false, false) => format!("{}\n{}", self.stdout.trim(), self.stderr.trim()),
            (false, true) => self.stdout.trim().to_string(),
            (true, false) => self.stderr.trim().to_string(),
            (true, true) => String::new(),
        }
    }
}

fn exe_name(base: &str) -> String {
    if cfg!(windows) {
        format!("{base}.exe")
    } else {
        base.to_string()
    }
}

fn find_in_dir(root: &Path, target_name: &str) -> Option<PathBuf> {
    if !root.is_dir() {
        return None;
    }
    for entry in WalkDir::new(root).max_depth(4).into_iter().flatten() {
        if entry.file_type().is_file() {
            if let Some(name) = entry.file_name().to_str() {
                if name.eq_ignore_ascii_case(target_name) {
                    return Some(entry.into_path());
                }
            }
        }
    }
    None
}

fn find_on_path(base: &str) -> Option<PathBuf> {
    let target = exe_name(base);
    let path_var = std::env::var_os("PATH")?;
    for dir in std::env::split_paths(&path_var) {
        let candidate = dir.join(&target);
        if candidate.is_file() {
            return Some(candidate);
        }
    }
    None
}

fn cache_tools_dir() -> PathBuf {
    if let Ok(custom) = std::env::var("WIPEIT_TOOLS_CACHE") {
        if !custom.trim().is_empty() {
            return PathBuf::from(custom);
        }
    }
    directories::ProjectDirs::from("com", "jsxcreatives", "WIPEit")
        .map(|d| d.cache_dir().join("tools-v2"))
        .unwrap_or_else(|| std::env::temp_dir().join("wipeit-tools-v2"))
}

fn extract_zip_safe(zip_path: &Path, dest: &Path) -> Result<(), String> {
    fs::create_dir_all(dest).map_err(|e| e.to_string())?;
    let file = File::open(zip_path).map_err(|e| e.to_string())?;
    let mut archive = ZipArchive::new(file).map_err(|e| e.to_string())?;

    for i in 0..archive.len() {
        let mut entry = archive.by_index(i).map_err(|e| e.to_string())?;
        let Some(rel) = entry.enclosed_name() else {
            return Err("ZIP entry escapes target directory".into());
        };
        let out_path = dest.join(rel);
        if entry.is_dir() {
            fs::create_dir_all(&out_path).map_err(|e| e.to_string())?;
        } else {
            if let Some(parent) = out_path.parent() {
                fs::create_dir_all(parent).map_err(|e| e.to_string())?;
            }
            let mut out = File::create(&out_path).map_err(|e| e.to_string())?;
            std::io::copy(&mut entry, &mut out).map_err(|e| e.to_string())?;
        }
    }
    Ok(())
}

fn candidate_search_roots() -> Vec<PathBuf> {
    let mut roots = Vec::new();
    if let Ok(exe) = std::env::current_exe() {
        if let Some(dir) = exe.parent() {
            roots.push(dir.join("tools"));
            roots.push(dir.join("vendor"));
            // Dev layout: target/debug/wipeit.exe -> ../../vendor
            if let Some(parent) = dir.parent().and_then(Path::parent) {
                roots.push(parent.join("tools"));
                roots.push(parent.join("vendor"));
            }
        }
    }
    if let Ok(cwd) = std::env::current_dir() {
        roots.push(cwd.join("tools"));
        roots.push(cwd.join("vendor"));
        if let Some(parent) = cwd.parent() {
            roots.push(parent.join("vendor"));
        }
    }
    roots
}

fn find_vendor_zip(prefix: &str) -> Option<PathBuf> {
    for root in candidate_search_roots() {
        if !root.is_dir() {
            continue;
        }
        if let Ok(entries) = fs::read_dir(&root) {
            for entry in entries.flatten() {
                let p = entry.path();
                if let Some(name) = p.file_name().and_then(|s| s.to_str()) {
                    if name.to_ascii_lowercase().starts_with(prefix)
                        && name.to_ascii_lowercase().ends_with(".zip")
                    {
                        return Some(p);
                    }
                }
            }
        }
    }
    None
}

fn ensure_extracted_vendor(prefix: &str, subdir: &str, target_exe: &str, rename_from: Option<&str>) -> Option<PathBuf> {
    let cache = cache_tools_dir().join(subdir);
    if let Some(found) = find_in_dir(&cache, target_exe) {
        return Some(found);
    }

    let zip_path = find_vendor_zip(prefix)?;
    let _ = extract_zip_safe(&zip_path, &cache);

    if let Some(old_name) = rename_from {
        if let Some(old_path) = find_in_dir(&cache, old_name) {
            if let Some(parent) = old_path.parent() {
                let renamed = parent.join(target_exe);
                let _ = fs::rename(&old_path, &renamed);
            }
        }
    }

    find_in_dir(&cache, target_exe)
}

impl ToolPaths {
    /// Resolves bundled tools (adjacent `tools/` directory or extracted `vendor/*.zip`),
    /// then falls back to system `PATH`. Never fabricates a missing binary.
    pub fn discover() -> Self {
        let exif_exe = exe_name("exiftool");
        let ffmpeg_exe = exe_name("ffmpeg");
        let ffprobe_exe = exe_name("ffprobe");
        let qpdf_exe = exe_name("qpdf");

        let find_bundled = |target: &str| -> Option<PathBuf> {
            for root in candidate_search_roots() {
                if let Some(found) = find_in_dir(&root, target) {
                    return Some(found);
                }
            }
            None
        };

        let exiftool = find_bundled(&exif_exe)
            .or_else(|| {
                if cfg!(windows) {
                    ensure_extracted_vendor("exiftool-", "exiftool", &exif_exe, Some("exiftool(-k).exe"))
                } else {
                    None
                }
            })
            .or_else(|| find_on_path("exiftool"));

        let ffmpeg = find_bundled(&ffmpeg_exe)
            .or_else(|| {
                if cfg!(windows) {
                    ensure_extracted_vendor("ffmpeg-", "ffmpeg", &ffmpeg_exe, None)
                } else {
                    None
                }
            })
            .or_else(|| find_on_path("ffmpeg"));

        let ffprobe = find_bundled(&ffprobe_exe)
            .or_else(|| {
                if cfg!(windows) {
                    ensure_extracted_vendor("ffmpeg-", "ffmpeg", &ffprobe_exe, None)
                } else {
                    None
                }
            })
            .or_else(|| find_on_path("ffprobe"));

        let qpdf = find_bundled(&qpdf_exe)
            .or_else(|| {
                if cfg!(windows) {
                    ensure_extracted_vendor("qpdf-", "qpdf", &qpdf_exe, None)
                } else {
                    None
                }
            })
            .or_else(|| find_on_path("qpdf"));

        Self {
            exiftool,
            ffmpeg,
            ffprobe,
            qpdf,
        }
    }

    pub fn diagnostics(&self) -> ToolsDiagnostics {
        ToolsDiagnostics {
            exiftool: probe_tool_status("ExifTool", self.exiftool.as_deref(), &["-ver"]),
            ffmpeg: probe_tool_status("FFmpeg", self.ffmpeg.as_deref(), &["-version"]),
            ffprobe: probe_tool_status("FFprobe", self.ffprobe.as_deref(), &["-version"]),
            qpdf: probe_tool_status("qpdf", self.qpdf.as_deref(), &["--version"]),
        }
    }
}

fn probe_tool_status(name: &str, path: Option<&Path>, version_args: &[&str]) -> SingleToolStatus {
    let Some(bin) = path else {
        return SingleToolStatus {
            name: name.to_string(),
            available: false,
            path: None,
            version: None,
        };
    };

    let args: Vec<String> = version_args.iter().map(|s| (*s).to_string()).collect();
    let version = run_tool(bin, &args)
        .ok()
        .filter(|o| o.exit_code == 0)
        .and_then(|o| {
            o.stdout
                .lines()
                .next()
                .map(|l| l.trim().chars().take(48).collect::<String>())
        });

    SingleToolStatus {
        name: name.to_string(),
        available: bin.is_file(),
        path: Some(bin.to_string_lossy().to_string()),
        version,
    }
}

pub fn run_tool(executable: &Path, args: &[String]) -> Result<ToolOutput, String> {
    let mut cmd = Command::new(executable);
    cmd.args(args)
        .stdin(Stdio::null())
        .stdout(Stdio::piped())
        .stderr(Stdio::piped());

    #[cfg(windows)]
    {
        cmd.creation_flags(CREATE_NO_WINDOW);
    }

    let output = cmd
        .output()
        .map_err(|e| format!("Failed to run {}: {e}", executable.display()))?;

    Ok(ToolOutput {
        exit_code: output.status.code().unwrap_or(-1),
        stdout: String::from_utf8_lossy(&output.stdout).to_string(),
        stderr: String::from_utf8_lossy(&output.stderr).to_string(),
    })
}

pub fn run_tool_with_progress<F>(
    executable: &Path,
    args: &[String],
    cancel: &Arc<AtomicBool>,
    mut on_stdout_line: F,
) -> Result<ToolOutput, String>
where
    F: FnMut(&str),
{
    let mut cmd = Command::new(executable);
    cmd.args(args)
        .stdin(Stdio::null())
        .stdout(Stdio::piped())
        .stderr(Stdio::piped());

    #[cfg(windows)]
    {
        cmd.creation_flags(CREATE_NO_WINDOW);
    }

    let mut child = cmd
        .spawn()
        .map_err(|e| format!("Failed to spawn {}: {e}", executable.display()))?;

    let stdout = child.stdout.take();
    let stderr = child.stderr.take();

    let stderr_handle = std::thread::spawn(move || {
        let mut buf = String::new();
        if let Some(err) = stderr {
            let mut reader = BufReader::new(err);
            let mut line = String::new();
            while reader.read_line(&mut line).unwrap_or(0) > 0 {
                buf.push_str(&line);
                line.clear();
            }
        }
        buf
    });

    let mut stdout_buf = String::new();
    if let Some(out) = stdout {
        let mut reader = BufReader::new(out);
        let mut line = String::new();
        while reader.read_line(&mut line).unwrap_or(0) > 0 {
            if cancel.load(Ordering::Relaxed) {
                let _ = child.kill();
                break;
            }
            on_stdout_line(line.trim_end());
            stdout_buf.push_str(&line);
            line.clear();
        }
    }

    if cancel.load(Ordering::Relaxed) {
        let _ = child.kill();
    }

    let status = child.wait().map_err(|e| e.to_string())?;
    let stderr_buf = stderr_handle.join().unwrap_or_default();

    if cancel.load(Ordering::Relaxed) {
        return Ok(ToolOutput {
            exit_code: -1,
            stdout: stdout_buf,
            stderr: "Cancelled.".into(),
        });
    }

    Ok(ToolOutput {
        exit_code: status.code().unwrap_or(-1),
        stdout: stdout_buf,
        stderr: stderr_buf,
    })
}
