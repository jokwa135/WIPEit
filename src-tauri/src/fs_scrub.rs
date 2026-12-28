use std::fs::{self, FileTimes, OpenOptions};
use std::path::{Path, PathBuf};
use std::time::{Duration, SystemTime, UNIX_EPOCH};

use filetime::FileTime;
use rand::Rng;

use crate::models::FileSystemOptions;

/// 2000-01-01T00:00:00Z in Unix seconds.
pub const NEUTRAL_TIMESTAMP_SECS: i64 = 946_684_800;

pub fn neutral_file_time() -> FileTime {
    FileTime::from_unix_time(NEUTRAL_TIMESTAMP_SECS, 0)
}

pub fn neutral_system_time() -> SystemTime {
    UNIX_EPOCH + Duration::from_secs(NEUTRAL_TIMESTAMP_SECS as u64)
}

pub fn reset_timestamps(path: &Path) -> bool {
    let neutral = neutral_system_time();
    let times = FileTimes::new().set_accessed(neutral).set_modified(neutral);
    let ok = OpenOptions::new()
        .write(true)
        .open(path)
        .and_then(|f| f.set_times(times))
        .is_ok();
    #[cfg(windows)]
    {
        let _ = set_creation_time_windows(path, NEUTRAL_TIMESTAMP_SECS);
    }
    ok
}

/// Parses a raw NTFS stream name (`:Zone.Identifier:$DATA` -> `Some("Zone.Identifier")`).
/// Skips the unnamed default data stream `::$DATA`.
pub fn parse_stream_name(raw: &str) -> Option<String> {
    let rest = raw.strip_prefix(':')?;
    let name = match rest.find(':') {
        Some(end) => &rest[..end],
        None => rest,
    };
    if name.is_empty() {
        None
    } else {
        Some(name.to_string())
    }
}

#[cfg(windows)]
fn to_wide_null(s: &str) -> Vec<u16> {
    use std::os::windows::ffi::OsStrExt;
    std::ffi::OsStr::new(s)
        .encode_wide()
        .chain(std::iter::once(0))
        .collect()
}

#[cfg(windows)]
fn set_creation_time_windows(path: &Path, unix_secs: i64) -> bool {
    use std::ptr;
    use windows_sys::Win32::Foundation::{CloseHandle, FILETIME, INVALID_HANDLE_VALUE};
    use windows_sys::Win32::Storage::FileSystem::{
        CreateFileW, SetFileTime, FILE_ATTRIBUTE_NORMAL, FILE_SHARE_READ, FILE_SHARE_WRITE,
        FILE_WRITE_ATTRIBUTES, OPEN_EXISTING,
    };

    // Windows FILETIME epoch is 1601-01-01; offset from Unix epoch is 11644473600s.
    let intervals = (unix_secs + 11_644_473_600) as u64 * 10_000_000;
    let ft = FILETIME {
        dwLowDateTime: (intervals & 0xFFFF_FFFF) as u32,
        dwHighDateTime: (intervals >> 32) as u32,
    };

    let wide = to_wide_null(&path.to_string_lossy());
    unsafe {
        let handle = CreateFileW(
            wide.as_ptr(),
            FILE_WRITE_ATTRIBUTES,
            FILE_SHARE_READ | FILE_SHARE_WRITE,
            ptr::null(),
            OPEN_EXISTING,
            FILE_ATTRIBUTE_NORMAL,
            ptr::null_mut(),
        );
        if handle == INVALID_HANDLE_VALUE {
            return false;
        }
        let ok = SetFileTime(handle, &ft, &ft, &ft) != 0;
        CloseHandle(handle);
        ok
    }
}

#[cfg(windows)]
pub fn list_alternate_streams(path: &Path) -> Vec<String> {
    use windows_sys::Win32::Foundation::INVALID_HANDLE_VALUE;
    use windows_sys::Win32::Storage::FileSystem::{
        FindClose, FindFirstStreamW, FindNextStreamW, FindStreamInfoStandard, WIN32_FIND_STREAM_DATA,
    };

    let mut streams = Vec::new();
    let wide = to_wide_null(&path.to_string_lossy());
    let mut data: WIN32_FIND_STREAM_DATA = unsafe { std::mem::zeroed() };
    let handle = unsafe {
        FindFirstStreamW(
            wide.as_ptr(),
            FindStreamInfoStandard,
            (&mut data as *mut WIN32_FIND_STREAM_DATA).cast(),
            0,
        )
    };
    if handle == INVALID_HANDLE_VALUE {
        return streams;
    }

    loop {
        let len = data
            .cStreamName
            .iter()
            .position(|&c| c == 0)
            .unwrap_or(data.cStreamName.len());
        let raw = String::from_utf16_lossy(&data.cStreamName[..len]);
        if let Some(name) = parse_stream_name(&raw) {
            streams.push(name);
        }
        let next = unsafe {
            FindNextStreamW(
                handle,
                (&mut data as *mut WIN32_FIND_STREAM_DATA).cast(),
            )
        };
        if next == 0 {
            break;
        }
    }

    unsafe {
        FindClose(handle);
    }
    streams
}

#[cfg(not(windows))]
pub fn list_alternate_streams(_path: &Path) -> Vec<String> {
    Vec::new()
}

#[cfg(windows)]
pub fn remove_zone_identifier(path: &Path) -> bool {
    use windows_sys::Win32::Storage::FileSystem::DeleteFileW;
    let ads = format!("{}:Zone.Identifier", path.to_string_lossy());
    let wide = to_wide_null(&ads);
    unsafe { DeleteFileW(wide.as_ptr()) != 0 }
}

#[cfg(not(windows))]
pub fn remove_zone_identifier(_path: &Path) -> bool {
    false
}

#[cfg(windows)]
pub fn remove_all_alternate_streams(path: &Path) -> usize {
    use windows_sys::Win32::Storage::FileSystem::DeleteFileW;
    let mut removed = 0;
    for stream in list_alternate_streams(path) {
        let ads = format!("{}:{}", path.to_string_lossy(), stream);
        let wide = to_wide_null(&ads);
        if unsafe { DeleteFileW(wide.as_ptr()) != 0 } {
            removed += 1;
        }
    }
    removed
}

#[cfg(not(windows))]
pub fn remove_all_alternate_streams(_path: &Path) -> usize {
    0
}

pub fn build_neutral_name<F>(path: &Path, mut token_gen: F) -> PathBuf
where
    F: FnMut() -> String,
{
    let parent = path.parent().unwrap_or_else(|| Path::new("."));
    let ext = path
        .extension()
        .map(|e| format!(".{}", e.to_string_lossy()))
        .unwrap_or_default();

    loop {
        let candidate = parent.join(format!("{}{}", token_gen(), ext));
        if !candidate.exists() {
            return candidate;
        }
    }
}

pub fn neutralize_file_name(path: &Path) -> PathBuf {
    let mut rng = rand::thread_rng();
    let dest = build_neutral_name(path, || {
        let val: u64 = rng.gen();
        format!("{val:012x}")[..12].to_string()
    });
    if fs::rename(path, &dest).is_ok() {
        dest
    } else {
        path.to_path_buf()
    }
}

pub struct FsScrubSummary {
    pub final_path: PathBuf,
    pub streams_removed: usize,
    pub timestamps_reset: bool,
    pub renamed: bool,
}

pub fn scrub_file(path: &Path, opts: &FileSystemOptions) -> FsScrubSummary {
    let streams_removed = if opts.clear_all_alternate_streams {
        remove_all_alternate_streams(path)
    } else if opts.clear_zone_identifier {
        usize::from(remove_zone_identifier(path))
    } else {
        0
    };

    let timestamps_reset = if opts.reset_timestamps {
        reset_timestamps(path)
    } else {
        false
    };

    let final_path = if opts.neutralize_file_name {
        neutralize_file_name(path)
    } else {
        path.to_path_buf()
    };

    let renamed = final_path != path;
    FsScrubSummary {
        final_path,
        streams_removed,
        timestamps_reset,
        renamed,
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use tempfile::tempdir;

    #[test]
    fn parse_ntfs_stream_names() {
        assert_eq!(parse_stream_name("::$DATA"), None);
        assert_eq!(
            parse_stream_name(":Zone.Identifier:$DATA"),
            Some("Zone.Identifier".to_string())
        );
        assert_eq!(
            parse_stream_name(":custom_tag:$DATA"),
            Some("custom_tag".to_string())
        );
        assert_eq!(parse_stream_name("invalid"), None);
    }

    #[test]
    fn timestamps_neutralized_to_2000_01_01() {
        let dir = tempdir().unwrap();
        let file = dir.path().join("sample.txt");
        fs::write(&file, b"hello").unwrap();

        assert!(reset_timestamps(&file));
        let meta = fs::metadata(&file).unwrap();
        let mtime = meta
            .modified()
            .unwrap()
            .duration_since(UNIX_EPOCH)
            .unwrap()
            .as_secs() as i64;
        assert_eq!(mtime, NEUTRAL_TIMESTAMP_SECS);
    }

    #[test]
    fn neutral_name_avoids_collision_and_preserves_extension() {
        let dir = tempdir().unwrap();
        let src = dir.path().join("IMG_4021.jpg");
        let existing = dir.path().join("aaaaaaaaaaaa.jpg");
        fs::write(&src, b"1").unwrap();
        fs::write(&existing, b"2").unwrap();

        let mut tokens = ["aaaaaaaaaaaa", "bbbbbbbbbbbb"].into_iter();
        let out = build_neutral_name(&src, || tokens.next().unwrap().to_string());
        assert_eq!(out.file_name().unwrap(), "bbbbbbbbbbbb.jpg");
    }

    #[cfg(windows)]
    #[test]
    fn removes_ntfs_zone_identifier_ads() {
        let dir = tempdir().unwrap();
        let file = dir.path().join("downloaded.bin");
        fs::write(&file, b"payload").unwrap();

        let ads_path = format!("{}:Zone.Identifier", file.to_string_lossy());
        if fs::write(&ads_path, b"[ZoneTransfer]\r\nZoneId=3\r\n").is_ok() {
            let before = list_alternate_streams(&file);
            assert!(before.iter().any(|s| s.eq_ignore_ascii_case("Zone.Identifier")));
            assert!(remove_zone_identifier(&file));
            let after = list_alternate_streams(&file);
            assert!(!after.iter().any(|s| s.eq_ignore_ascii_case("Zone.Identifier")));
        }
    }
}
