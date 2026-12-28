export type OutputMode = 'in_place' | 'copy';
export type EncodeTier = 'standard' | 'deep' | 'maximum';
export type CleanPreset = 'fast' | 'standard' | 'thorough' | 'maximum' | 'custom';
export type RewriteMode = 'generic' | 'randomize' | 'custom';
export type FindingAction = 'removed' | 'removed_opt_in' | 'reported' | 'failed';
export type MetadataCategory =
  | 'gps'
  | 'camera'
  | 'author'
  | 'document'
  | 'streams'
  | 'system'
  | 'other';
export type RiskLevel = 'clean' | 'low' | 'medium' | 'high' | 'critical';

export interface CropRegion {
  width: number;
  height: number;
  x: number;
  y: number;
}

export interface EncodeOptions {
  tier: EncodeTier;
  zoom_percent: number;
  crop: CropRegion | null;
  restore_resolution: boolean;
}

export interface DocumentOptions {
  rewrite_pdf: boolean;
  accept_tracked_changes: boolean;
  remove_comments: boolean;
  remove_speaker_notes: boolean;
  remove_hidden_sheets: boolean;
}

export interface FileSystemOptions {
  clear_zone_identifier: boolean;
  reset_timestamps: boolean;
  clear_all_alternate_streams: boolean;
  neutralize_file_name: boolean;
}

export interface RewriteProfile {
  make: string | null;
  model: string | null;
  software: string | null;
  date_time_exif: string | null;
  gps_lat: number | null;
  gps_lon: number | null;
  artist: string | null;
  copyright: string | null;
}

export interface CleanOptions {
  output: OutputMode;
  encode: EncodeOptions;
  profile: RewriteProfile | null;
  documents: DocumentOptions;
  filesystem: FileSystemOptions;
  normalize_encoder_fingerprints: boolean;
  verify: boolean;
}

export interface CustomProfile {
  name: string;
  options: CleanOptions;
}

export interface Finding {
  layer: string;
  item: string;
  action: FindingAction;
  detail: string;
}

export interface MetadataField {
  category: MetadataCategory;
  group: string;
  name: string;
  value: string;
  sensitive: boolean;
}

export interface InspectReport {
  path: string;
  file_name: string;
  file_kind: string;
  size_bytes: number;
  risk_score: number;
  risk_level: RiskLevel;
  tag_count: number;
  sensitive_count: number;
  fields: MetadataField[];
  warnings: string[];
}

export interface DiffEntry {
  category: MetadataCategory;
  group: string;
  name: string;
  before: string | null;
  after: string | null;
}

export interface BeforeAfterDiff {
  removed: DiffEntry[];
  remaining: DiffEntry[];
  modified: DiffEntry[];
  removed_count: number;
  remaining_count: number;
}

export interface CleanFileResult {
  source_path: string;
  output_path: string;
  file_name: string;
  file_kind: string;
  succeeded: boolean;
  verified_clean: boolean;
  message: string;
  tags_removed: number;
  tags_remaining: number;
  findings: Finding[];
  before: InspectReport | null;
  after: InspectReport | null;
  diff: BeforeAfterDiff | null;
}

export interface BatchProgressEvent {
  file_path: string;
  file_name: string;
  index: number;
  total: number;
  file_percent: number;
  status: string;
}

export interface BatchSummary {
  total_files: number;
  succeeded: number;
  failed: number;
  cancelled: boolean;
  total_tags_removed: number;
  results: CleanFileResult[];
}

export interface SingleToolStatus {
  name: string;
  available: boolean;
  path: string | null;
  version: string | null;
}

export interface ToolsDiagnostics {
  exiftool: SingleToolStatus;
  ffmpeg: SingleToolStatus;
  ffprobe: SingleToolStatus;
  qpdf: SingleToolStatus;
}

export interface QueueItem {
  path: string;
  fileName: string;
  fileKind: string;
  sizeBytes: number;
  status: 'queued' | 'scanning' | 'cleaning' | 'clean' | 'review' | 'failed';
  percent: number;
  before: InspectReport | null;
  result: CleanFileResult | null;
}

export type NavTab = 'wipe' | 'inspect' | 'rewrite' | 'settings' | 'about';
export type ThemeMode = 'dark' | 'light';
