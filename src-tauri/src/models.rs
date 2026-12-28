use serde::{Deserialize, Serialize};

#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "snake_case")]
pub enum OutputMode {
    InPlace,
    #[default]
    Copy,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "snake_case")]
pub enum EncodeTier {
    #[default]
    Standard,
    Deep,
    Maximum,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "snake_case")]
pub enum CleanPreset {
    Fast,
    #[default]
    Standard,
    Thorough,
    Maximum,
    Custom,
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Serialize, Deserialize)]
#[serde(rename_all = "snake_case")]
pub enum FindingAction {
    Removed,
    RemovedOptIn,
    Reported,
    Failed,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq)]
pub struct Finding {
    pub layer: String,
    pub item: String,
    pub action: FindingAction,
    pub detail: String,
}

impl Finding {
    pub fn new(
        layer: impl Into<String>,
        item: impl Into<String>,
        action: FindingAction,
        detail: impl Into<String>,
    ) -> Self {
        Self {
            layer: layer.into(),
            item: item.into(),
            action,
            detail: detail.into(),
        }
    }
}

#[derive(Debug, Clone, Copy, Serialize, Deserialize, PartialEq, Eq)]
pub struct CropRegion {
    pub width: u32,
    pub height: u32,
    pub x: u32,
    pub y: u32,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
pub struct EncodeOptions {
    pub tier: EncodeTier,
    pub zoom_percent: f64,
    pub crop: Option<CropRegion>,
    pub restore_resolution: bool,
}

impl Default for EncodeOptions {
    fn default() -> Self {
        Self {
            tier: EncodeTier::Standard,
            zoom_percent: 1.0,
            crop: None,
            restore_resolution: false,
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq, Default)]
pub struct DocumentOptions {
    pub rewrite_pdf: bool,
    pub accept_tracked_changes: bool,
    pub remove_comments: bool,
    pub remove_speaker_notes: bool,
    pub remove_hidden_sheets: bool,
}

impl DocumentOptions {
    pub fn any_destructive(&self) -> bool {
        self.remove_hidden_sheets
    }
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq)]
pub struct FileSystemOptions {
    pub clear_zone_identifier: bool,
    pub reset_timestamps: bool,
    pub clear_all_alternate_streams: bool,
    pub neutralize_file_name: bool,
}

impl Default for FileSystemOptions {
    fn default() -> Self {
        Self {
            clear_zone_identifier: true,
            reset_timestamps: true,
            clear_all_alternate_streams: false,
            neutralize_file_name: false,
        }
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq, Default, Serialize, Deserialize)]
#[serde(rename_all = "snake_case")]
pub enum RewriteMode {
    #[default]
    Generic,
    Randomize,
    Custom,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Default)]
pub struct RewriteProfile {
    pub make: Option<String>,
    pub model: Option<String>,
    pub software: Option<String>,
    pub date_time_exif: Option<String>,
    pub gps_lat: Option<f64>,
    pub gps_lon: Option<f64>,
    pub artist: Option<String>,
    pub copyright: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
pub struct CleanOptions {
    pub output: OutputMode,
    pub encode: EncodeOptions,
    pub profile: Option<RewriteProfile>,
    pub documents: DocumentOptions,
    pub filesystem: FileSystemOptions,
    pub normalize_encoder_fingerprints: bool,
    pub verify: bool,
}

impl Default for CleanOptions {
    fn default() -> Self {
        Self {
            output: OutputMode::Copy,
            encode: EncodeOptions::default(),
            profile: None,
            documents: DocumentOptions::default(),
            filesystem: FileSystemOptions::default(),
            normalize_encoder_fingerprints: false,
            verify: true,
        }
    }
}

impl CleanOptions {
    /// Destructive document operations always force Copy mode so the original
    /// workbook can never be lost if hidden-sheet removal breaks formulas.
    pub fn apply_safety_interlock(&mut self) {
        if self.documents.any_destructive() {
            self.output = OutputMode::Copy;
        }
    }
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
pub struct CustomProfile {
    pub name: String,
    pub options: CleanOptions,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq)]
#[serde(rename_all = "snake_case")]
pub enum MetadataCategory {
    Gps,
    Camera,
    Author,
    Document,
    Streams,
    System,
    Other,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq)]
#[serde(rename_all = "snake_case")]
pub enum RiskLevel {
    Clean,
    Low,
    Medium,
    High,
    Critical,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq)]
pub struct MetadataField {
    pub category: MetadataCategory,
    pub group: String,
    pub name: String,
    pub value: String,
    pub sensitive: bool,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq)]
pub struct InspectReport {
    pub path: String,
    pub file_name: String,
    pub file_kind: String,
    pub size_bytes: u64,
    pub risk_score: u8,
    pub risk_level: RiskLevel,
    pub tag_count: usize,
    pub sensitive_count: usize,
    pub fields: Vec<MetadataField>,
    pub warnings: Vec<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq)]
pub struct DiffEntry {
    pub category: MetadataCategory,
    pub group: String,
    pub name: String,
    pub before: Option<String>,
    pub after: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq)]
pub struct BeforeAfterDiff {
    pub removed: Vec<DiffEntry>,
    pub remaining: Vec<DiffEntry>,
    pub modified: Vec<DiffEntry>,
    pub removed_count: usize,
    pub remaining_count: usize,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
pub struct CleanFileResult {
    pub source_path: String,
    pub output_path: String,
    pub file_name: String,
    pub file_kind: String,
    pub succeeded: bool,
    pub verified_clean: bool,
    pub message: String,
    pub tags_removed: usize,
    pub tags_remaining: usize,
    pub findings: Vec<Finding>,
    pub before: Option<InspectReport>,
    pub after: Option<InspectReport>,
    pub diff: Option<BeforeAfterDiff>,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
pub struct BatchProgressEvent {
    pub file_path: String,
    pub file_name: String,
    pub index: usize,
    pub total: usize,
    pub file_percent: u8,
    pub status: String,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq)]
pub struct BatchSummary {
    pub total_files: usize,
    pub succeeded: usize,
    pub failed: usize,
    pub cancelled: bool,
    pub total_tags_removed: usize,
    pub results: Vec<CleanFileResult>,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq)]
pub struct SingleToolStatus {
    pub name: String,
    pub available: bool,
    pub path: Option<String>,
    pub version: Option<String>,
}

#[derive(Debug, Clone, Serialize, Deserialize, PartialEq, Eq)]
pub struct ToolsDiagnostics {
    pub exiftool: SingleToolStatus,
    pub ffmpeg: SingleToolStatus,
    pub ffprobe: SingleToolStatus,
    pub qpdf: SingleToolStatus,
}

#[derive(Debug, Clone, Serialize, Deserialize, Default, PartialEq)]
pub struct MediaInfo {
    pub video_codec: Option<String>,
    pub pixel_format: Option<String>,
    pub color_transfer: Option<String>,
    pub width: u32,
    pub height: u32,
    pub duration_seconds: f64,
}

impl MediaInfo {
    pub fn has_video(&self) -> bool {
        self.video_codec.as_deref().is_some_and(|c| !c.is_empty())
            && self.width > 0
            && self.height > 0
    }

    pub fn is_hdr(&self) -> bool {
        matches!(
            self.color_transfer.as_deref(),
            Some("smpte2084") | Some("arib-std-b67")
        )
    }

    pub fn is_ten_bit(&self) -> bool {
        self.pixel_format
            .as_deref()
            .is_some_and(|p| p.contains("10"))
    }
}
