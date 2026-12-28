use std::path::Path;

use crate::models::{
    CleanFileResult, EncodeOptions, EncodeTier, Finding, FindingAction, MediaInfo,
};
use crate::office::{describe_properties, is_odf_file, is_office_file, replacement_for, OfficePackage};
use crate::tools::{run_tool, ToolPaths};

const IDENTIFYING_GROUPS: &[&str] = &[
    "EXIF",
    "GPS",
    "XMP",
    "IPTC",
    "ItemList",
    "UserData",
    "Keys",
    "MakerNotes",
    "Photoshop",
    "PDF",
    "ICC-header",
    "Adobe",
];

const IDENTIFYING_NAMES: &[&str] = &[
    "Make",
    "Model",
    "Software",
    "Artist",
    "Creator",
    "Author",
    "Copyright",
    "Owner",
    "SerialNumber",
    "LensSerialNumber",
    "BodySerialNumber",
    "HostComputer",
    "UserComment",
    "Description",
    "Title",
    "Subject",
    "Keywords",
    "Comment",
    "Producer",
    "Company",
    "Manager",
    "LastModifiedBy",
    "Location",
    "GPSPosition",
];

const IGNORED_GROUPS: &[&str] = &["ExifTool", "System", "File", "Composite"];

pub fn build_exiftool_scan_args(path: &Path) -> Vec<String> {
    vec![
        "-api".into(),
        "LargeFileSupport=1".into(),
        "-a".into(),
        "-G1".into(),
        "-s".into(),
        path.to_string_lossy().to_string(),
    ]
}

/// Parses one `exiftool -a -G1 -s` output line: `[Group] TagName : Value`.
pub fn parse_exif_line(line: &str) -> Option<(String, String, String)> {
    let open = line.find('[')?;
    let close = line[open + 1..].find(']')? + open + 1;
    let colon = line[close + 1..].find(':')? + close + 1;

    let group = line[open + 1..close].trim();
    let tag = line[close + 1..colon].trim();
    let value = line[colon + 1..].trim();

    if group.is_empty() || tag.is_empty() {
        return None;
    }
    Some((group.to_string(), tag.to_string(), value.to_string()))
}

pub fn is_cleared_value(value: &str) -> bool {
    let t = value.trim();
    t.is_empty() || t == "-" || t == "0000:00:00 00:00:00" || t == "0000:00:00"
}

fn group_starts_with(group: &str, set: &[&str]) -> bool {
    let lower = group.to_ascii_lowercase();
    set.iter()
        .any(|prefix| lower.starts_with(&prefix.to_ascii_lowercase()))
}

pub fn interpret_exif_output(output: &str) -> Vec<Finding> {
    let mut findings = Vec::new();
    for line in output.lines() {
        let Some((group, tag, value)) = parse_exif_line(line) else {
            continue;
        };
        if group_starts_with(&group, IGNORED_GROUPS) || is_cleared_value(&value) {
            continue;
        }
        let by_group = group_starts_with(&group, IDENTIFYING_GROUPS);
        let by_name = IDENTIFYING_NAMES
            .iter()
            .any(|&n| n.eq_ignore_ascii_case(&tag));
        if !by_group && !by_name {
            continue;
        }
        let preview = if value.chars().count() > 60 {
            format!("{}...", value.chars().take(60).collect::<String>())
        } else {
            value
        };
        findings.push(Finding::new(
            "metadata",
            format!("{group}:{tag}"),
            FindingAction::Failed,
            format!("still present after cleaning, value: {preview}"),
        ));
    }
    findings
}

pub fn verify_office(path: &Path) -> Vec<Finding> {
    let mut findings = Vec::new();
    let Ok(pkg) = OfficePackage::load(path) else {
        findings.push(Finding::new(
            "document",
            path.to_string_lossy().to_string(),
            FindingAction::Failed,
            "could not reopen package for verification",
        ));
        return findings;
    };
    let odf = is_odf_file(path);
    for name in pkg.names() {
        if replacement_for(&name, odf).is_none() {
            continue;
        }
        if let Some(xml) = pkg.read_text(&name) {
            for (k, v) in describe_properties(&xml) {
                findings.push(Finding::new(
                    "document",
                    name.clone(),
                    FindingAction::Failed,
                    format!("property survived cleaning: {k}={v}"),
                ));
            }
        }
    }
    findings
}

pub fn known_limitations(info: &MediaInfo, encode: &EncodeOptions) -> Vec<Finding> {
    let mut findings = Vec::new();
    if !info.has_video() {
        return findings;
    }
    let reencoded = encode.tier != EncodeTier::Standard;
    if info.video_codec.as_deref() == Some("hevc") && !reencoded {
        findings.push(Finding::new(
            "bitstream",
            "HEVC encoder SEI",
            FindingAction::Reported,
            "stored in hvcC extradata, which stream copy cannot rewrite. Use Deep or Maximum to replace it.",
        ));
    }
    findings.push(Finding::new(
        "content",
        "camera sensor fingerprint (PRNU)",
        FindingAction::Reported,
        if encode.tier == EncodeTier::Maximum {
            "reduced by denoising and downscaling, not erased"
        } else {
            "unchanged; only Maximum reduces it"
        },
    ));
    findings.push(Finding::new(
        "content",
        "visible content and robust watermarks",
        FindingAction::Reported,
        "burned-in text and forensic watermarks survive every level",
    ));
    findings
}

pub fn verify_file(
    tools: &ToolPaths,
    path: &Path,
    media_info: Option<&MediaInfo>,
    encode: &EncodeOptions,
) -> Vec<Finding> {
    let mut findings = Vec::new();
    if let Some(exif) = &tools.exiftool {
        let args = build_exiftool_scan_args(path);
        if let Ok(out) = run_tool(exif, &args) {
            findings.extend(interpret_exif_output(&out.stdout));
        }
    }
    if is_office_file(path) {
        findings.extend(verify_office(path));
    }
    if let Some(info) = media_info {
        findings.extend(known_limitations(info, encode));
    }
    findings
}

pub fn export_report_json(results: &[CleanFileResult]) -> Result<String, String> {
    serde_json::to_string_pretty(results).map_err(|e| e.to_string())
}

pub fn export_report_markdown(results: &[CleanFileResult]) -> String {
    let mut md = String::from("# WIPEit Verification Report\n\n");
    md.push_str("| File | Kind | Status | Removed | Remaining |\n");
    md.push_str("| :--- | :--- | :--- | ---: | ---: |\n");
    for r in results {
        let status = if r.succeeded && r.verified_clean {
            "Verified Clean"
        } else if r.succeeded {
            "Cleaned (Review)"
        } else {
            "Failed"
        };
        md.push_str(&format!(
            "| `{}` | {} | {} | {} | {} |\n",
            r.file_name, r.file_kind, status, r.tags_removed, r.tags_remaining
        ));
    }

    for r in results {
        md.push_str(&format!("\n## `{}`\n\n", r.file_name));
        md.push_str(&format!("- Source: `{}`\n", r.source_path));
        md.push_str(&format!("- Output: `{}`\n", r.output_path));
        md.push_str(&format!("- Tags removed: {}\n", r.tags_removed));
        md.push_str(&format!("- Tags remaining: {}\n", r.tags_remaining));
        if !r.findings.is_empty() {
            md.push_str("\n### Findings\n\n");
            for f in &r.findings {
                md.push_str(&format!("- **[{:?}]** `{}` — {}\n", f.action, f.item, f.detail));
            }
        }
    }
    md
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn parses_exiftool_lines_and_ignores_structural_and_cleared() {
        let sample = "\
[ExifTool]      ExifToolVersion                 : 13.59
[System]        FileName                        : photo.jpg
[EXIF]          Make                            : Apple
[GPS]           GPSPosition                     : 40 deg 42' 46.08\" N
[QuickTime]     CreateDate                      : 0000:00:00 00:00:00
";
        let findings = interpret_exif_output(sample);
        assert_eq!(findings.len(), 2);
        assert_eq!(findings[0].item, "EXIF:Make");
        assert_eq!(findings[1].item, "GPS:GPSPosition");
    }

    #[test]
    fn reports_hevc_sei_limitation_in_standard_only() {
        let info = MediaInfo {
            video_codec: Some("hevc".into()),
            width: 1920,
            height: 1080,
            ..Default::default()
        };
        let std_findings = known_limitations(&info, &EncodeOptions::default());
        assert!(std_findings.iter().any(|f| f.item.contains("HEVC")));

        let deep_opts = EncodeOptions {
            tier: EncodeTier::Deep,
            ..Default::default()
        };
        let deep_findings = known_limitations(&info, &deep_opts);
        assert!(!deep_findings.iter().any(|f| f.item.contains("HEVC")));
    }
}
