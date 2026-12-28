use std::collections::HashMap;
use std::fs;
use std::path::Path;

use crate::cleaner::{classify_file_kind, is_ffmpeg_file, needs_codec_probe, probe_media_info};
use crate::fs_scrub::{list_alternate_streams, NEUTRAL_TIMESTAMP_SECS};
use crate::models::{
    BeforeAfterDiff, DiffEntry, InspectReport, MetadataCategory, MetadataField, RiskLevel,
};
use crate::office::{inspect_office, is_office_file};
use crate::tools::{run_tool, ToolPaths};
use crate::verifier::{build_exiftool_scan_args, is_cleared_value, parse_exif_line};

const IGNORED_INSPECT_GROUPS: &[&str] = &["ExifTool", "System", "File", "Composite"];

fn categorize_exif(group: &str, tag: &str) -> (MetadataCategory, bool) {
    let g = group.to_ascii_lowercase();
    let t = tag.to_ascii_lowercase();

    if g.contains("gps") || t.contains("gps") || t == "location" {
        return (MetadataCategory::Gps, true);
    }
    if g.starts_with("exif")
        || g.contains("makernotes")
        || g.contains("ifd")
        || matches!(
            t.as_str(),
            "make"
                | "model"
                | "lensmodel"
                | "lensid"
                | "serialnumber"
                | "bodyserialnumber"
                | "lensserialnumber"
                | "software"
                | "hostcomputer"
        )
    {
        let sensitive = !matches!(
            t.as_str(),
            "imagewidth" | "imageheight" | "orientation" | "colorspace" | "xresolution" | "yresolution"
        );
        return (MetadataCategory::Camera, sensitive);
    }
    if matches!(
        t.as_str(),
        "artist"
            | "author"
            | "creator"
            | "copyright"
            | "owner"
            | "company"
            | "manager"
            | "lastmodifiedby"
            | "usercomment"
    ) || g.starts_with("iptc")
        || g.starts_with("xmp")
    {
        return (MetadataCategory::Author, true);
    }
    if g.starts_with("pdf") || g.starts_with("photoshop") || g.starts_with("adobe") {
        return (MetadataCategory::Document, true);
    }
    if g.contains("quicktime")
        || g.contains("matroska")
        || g.contains("track")
        || g.contains("itemlist")
        || g.contains("keys")
        || g.contains("userdata")
        || g.contains("id3")
        || g.contains("vorbis")
    {
        return (MetadataCategory::Streams, true);
    }

    (MetadataCategory::Other, false)
}

pub fn compute_risk_score(fields: &[MetadataField]) -> (u8, RiskLevel) {
    let mut score: u32 = 0;
    let mut has_gps = false;
    let mut has_author = false;
    let mut has_camera = false;
    let mut has_doc_leak = false;

    for f in fields {
        if !f.sensitive {
            continue;
        }
        match f.category {
            MetadataCategory::Gps => {
                if !has_gps {
                    score += 40;
                    has_gps = true;
                } else {
                    score += 4;
                }
            }
            MetadataCategory::Author => {
                if !has_author {
                    score += 24;
                    has_author = true;
                } else {
                    score += 4;
                }
            }
            MetadataCategory::Camera => {
                if !has_camera {
                    score += 18;
                    has_camera = true;
                } else {
                    score += 2;
                }
            }
            MetadataCategory::Document => {
                if !has_doc_leak {
                    score += 18;
                    has_doc_leak = true;
                } else {
                    score += 4;
                }
            }
            MetadataCategory::Streams => score += 6,
            MetadataCategory::System => score += 5,
            MetadataCategory::Other => score += 2,
        }
    }

    let capped = score.min(100) as u8;
    let level = match capped {
        0 => RiskLevel::Clean,
        1..=20 => RiskLevel::Low,
        21..=45 => RiskLevel::Medium,
        46..=75 => RiskLevel::High,
        _ => RiskLevel::Critical,
    };
    (capped, level)
}

pub fn inspect_file(tools: &ToolPaths, path: &Path) -> Result<InspectReport, String> {
    if !path.is_file() {
        return Err(format!("File not found: {}", path.display()));
    }

    let meta = fs::metadata(path).map_err(|e| e.to_string())?;
    let size_bytes = meta.len();
    let file_name = path
        .file_name()
        .and_then(|s| s.to_str())
        .unwrap_or("unknown")
        .to_string();
    let file_kind = classify_file_kind(path).to_string();

    let mut fields = Vec::new();
    let mut warnings = Vec::new();

    // 1. Office / OpenDocument XML inspection (pure Rust, zero external tool needed)
    if is_office_file(path) {
        let (office_fields, office_warnings) = inspect_office(path);
        fields.extend(office_fields);
        warnings.extend(office_warnings);
    }

    // 2. ExifTool inspection (for images, PDFs, media container tags)
    if !is_office_file(path) {
        if let Some(exif) = &tools.exiftool {
            let args = build_exiftool_scan_args(path);
            if let Ok(out) = run_tool(exif, &args) {
                for line in out.stdout.lines() {
                    let Some((group, tag, value)) = parse_exif_line(line) else {
                        continue;
                    };
                    if IGNORED_INSPECT_GROUPS
                        .iter()
                        .any(|&ig| group.eq_ignore_ascii_case(ig))
                    {
                        continue;
                    }
                    if is_cleared_value(&value) {
                        continue;
                    }
                    let (category, sensitive) = categorize_exif(&group, &tag);
                    if !sensitive && matches!(category, MetadataCategory::Other) {
                        continue;
                    }
                    fields.push(MetadataField {
                        category,
                        group,
                        name: tag,
                        value,
                        sensitive,
                    });
                }
            }
        } else {
            warnings.push("ExifTool unavailable".into());
        }
    }

    // 3. FFprobe stream inspection for video/audio
    if is_ffmpeg_file(path) && needs_codec_probe(path) {
        if let Some(info) = probe_media_info(tools, path) {
            if let Some(codec) = info.video_codec {
                let is_hevc = codec == "hevc";
                fields.push(MetadataField {
                    category: MetadataCategory::Streams,
                    group: "VideoStream".into(),
                    name: "Codec".into(),
                    value: format!("{codec} ({}x{})", info.width, info.height),
                    sensitive: is_hevc,
                });
                if is_hevc {
                    warnings.push("HEVC SEI requires Deep or Maximum level".into());
                }
            }
        }
    }

    // 4. Filesystem ADS & timestamp inspection
    for stream in list_alternate_streams(path) {
        fields.push(MetadataField {
            category: MetadataCategory::System,
            group: "NTFS".into(),
            name: stream,
            value: "Alternate data stream".into(),
            sensitive: true,
        });
    }

    if let Ok(modified) = meta.modified() {
        if let Ok(dur) = modified.duration_since(std::time::UNIX_EPOCH) {
            let mtime = dur.as_secs() as i64;
            if mtime != NEUTRAL_TIMESTAMP_SECS {
                let dt = chrono::DateTime::from_timestamp(mtime, 0)
                    .map(|d| d.format("%Y-%m-%d %H:%M:%S UTC").to_string())
                    .unwrap_or_else(|| mtime.to_string());
                fields.push(MetadataField {
                    category: MetadataCategory::System,
                    group: "Filesystem".into(),
                    name: "ModifiedTime".into(),
                    value: dt,
                    sensitive: true,
                });
            }
        }
    }

    let (risk_score, risk_level) = compute_risk_score(&fields);
    let sensitive_count = fields.iter().filter(|f| f.sensitive).count();
    let tag_count = fields.len();

    Ok(InspectReport {
        path: path.to_string_lossy().to_string(),
        file_name,
        file_kind,
        size_bytes,
        risk_score,
        risk_level,
        tag_count,
        sensitive_count,
        fields,
        warnings,
    })
}

pub fn compute_diff(before: &InspectReport, after: &InspectReport) -> BeforeAfterDiff {
    let mut after_map: HashMap<String, &MetadataField> = HashMap::new();
    for f in &after.fields {
        after_map.insert(format!("{}:{}", f.group, f.name), f);
    }

    let mut removed = Vec::new();
    let mut remaining = Vec::new();
    let mut modified = Vec::new();
    let mut seen = HashMap::new();

    for bf in &before.fields {
        let key = format!("{}:{}", bf.group, bf.name);
        seen.insert(key.clone(), true);
        match after_map.get(&key) {
            None => removed.push(DiffEntry {
                category: bf.category.clone(),
                group: bf.group.clone(),
                name: bf.name.clone(),
                before: Some(bf.value.clone()),
                after: None,
            }),
            Some(af) if af.value == bf.value => remaining.push(DiffEntry {
                category: af.category.clone(),
                group: af.group.clone(),
                name: af.name.clone(),
                before: Some(bf.value.clone()),
                after: Some(af.value.clone()),
            }),
            Some(af) => modified.push(DiffEntry {
                category: af.category.clone(),
                group: af.group.clone(),
                name: af.name.clone(),
                before: Some(bf.value.clone()),
                after: Some(af.value.clone()),
            }),
        }
    }

    for af in &after.fields {
        let key = format!("{}:{}", af.group, af.name);
        if !seen.contains_key(&key) {
            modified.push(DiffEntry {
                category: af.category.clone(),
                group: af.group.clone(),
                name: af.name.clone(),
                before: None,
                after: Some(af.value.clone()),
            });
        }
    }

    let removed_count = removed.len();
    let remaining_count = remaining.len();
    BeforeAfterDiff {
        removed,
        remaining,
        modified,
        removed_count,
        remaining_count,
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn risk_scoring_weighs_gps_and_author_heavily() {
        let clean = compute_risk_score(&[]);
        assert_eq!(clean, (0, RiskLevel::Clean));

        let fields = vec![
            MetadataField {
                category: MetadataCategory::Gps,
                group: "GPS".into(),
                name: "GPSPosition".into(),
                value: "40.7128, -74.0060".into(),
                sensitive: true,
            },
            MetadataField {
                category: MetadataCategory::Author,
                group: "XMP".into(),
                name: "Creator".into(),
                value: "Jane Doe".into(),
                sensitive: true,
            },
            MetadataField {
                category: MetadataCategory::Camera,
                group: "EXIF".into(),
                name: "Model".into(),
                value: "iPhone 15 Pro".into(),
                sensitive: true,
            },
        ];
        let (score, level) = compute_risk_score(&fields);
        assert!(score >= 76);
        assert_eq!(level, RiskLevel::Critical);
    }

    #[test]
    fn diff_identifies_removed_and_modified_fields() {
        let before = InspectReport {
            path: "a.jpg".into(),
            file_name: "a.jpg".into(),
            file_kind: "Image".into(),
            size_bytes: 100,
            risk_score: 64,
            risk_level: RiskLevel::High,
            tag_count: 2,
            sensitive_count: 2,
            fields: vec![
                MetadataField {
                    category: MetadataCategory::Gps,
                    group: "GPS".into(),
                    name: "GPSLatitude".into(),
                    value: "40.71".into(),
                    sensitive: true,
                },
                MetadataField {
                    category: MetadataCategory::Camera,
                    group: "EXIF".into(),
                    name: "Make".into(),
                    value: "Sony".into(),
                    sensitive: true,
                },
            ],
            warnings: vec![],
        };
        let after = InspectReport {
            fields: vec![MetadataField {
                category: MetadataCategory::Camera,
                group: "EXIF".into(),
                name: "Make".into(),
                value: "Apple".into(),
                sensitive: true,
            }],
            risk_score: 18,
            risk_level: RiskLevel::Low,
            tag_count: 1,
            sensitive_count: 1,
            ..before.clone()
        };

        let diff = compute_diff(&before, &after);
        assert_eq!(diff.removed_count, 1);
        assert_eq!(diff.removed[0].name, "GPSLatitude");
        assert_eq!(diff.modified.len(), 1);
        assert_eq!(diff.modified[0].after.as_deref(), Some("Apple"));
    }
}
