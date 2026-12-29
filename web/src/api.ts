import { invoke } from '@tauri-apps/api/core';
import { listen, type UnlistenFn } from '@tauri-apps/api/event';
import { getCurrentWindow } from '@tauri-apps/api/window';
import { open, save } from '@tauri-apps/plugin-dialog';
import { openUrl } from '@tauri-apps/plugin-opener';
import type {
  BatchProgressEvent,
  BatchSummary,
  CleanFileResult,
  CleanOptions,
  CleanPreset,
  CustomProfile,
  InspectReport,
  RewriteMode,
  RewriteProfile,
  ToolsDiagnostics,
} from './types';

export const isTauri = (): boolean =>
  typeof window !== 'undefined' && '__TAURI_INTERNALS__' in window;

export async function getAppVersion(): Promise<string> {
  if (!isTauri()) return '2.0.1';
  return invoke<string>('get_app_version');
}

export async function getToolsDiagnostics(): Promise<ToolsDiagnostics> {
  if (!isTauri()) {
    return {
      exiftool: { name: 'ExifTool', available: true, path: 'bundled', version: '13.59' },
      ffmpeg: { name: 'FFmpeg', available: true, path: 'bundled', version: '8.1.2' },
      ffprobe: { name: 'FFprobe', available: true, path: 'bundled', version: '8.1.2' },
      qpdf: { name: 'qpdf', available: true, path: 'bundled', version: '12.3.2' },
    };
  }
  return invoke<ToolsDiagnostics>('get_tools_diagnostics');
}

export async function getPresetOptions(preset: CleanPreset): Promise<CleanOptions> {
  if (!isTauri()) {
    return fallbackPreset(preset);
  }
  return invoke<CleanOptions>('get_preset_options', { preset });
}

const PROFILES_STORAGE_KEY = 'wipeit.custom_profiles';

function readStoredProfiles(): CustomProfile[] {
  try {
    const raw = window.localStorage.getItem(PROFILES_STORAGE_KEY);
    return raw ? (JSON.parse(raw) as CustomProfile[]) : [];
  } catch {
    return [];
  }
}

function writeStoredProfiles(profiles: CustomProfile[]): void {
  try {
    window.localStorage.setItem(PROFILES_STORAGE_KEY, JSON.stringify(profiles));
  } catch {
    // Ignore storage quota / private mode errors in web preview
  }
}

export async function listCustomProfiles(): Promise<CustomProfile[]> {
  if (!isTauri()) {
    return readStoredProfiles();
  }
  return invoke<CustomProfile[]>('list_custom_profiles');
}

export async function saveProfile(profile: CustomProfile): Promise<CustomProfile[]> {
  if (!isTauri()) {
    const existing = readStoredProfiles();
    const idx = existing.findIndex(
      (p) => p.name.toLowerCase() === profile.name.toLowerCase()
    );
    const next =
      idx >= 0
        ? existing.map((p, i) => (i === idx ? profile : p))
        : [...existing, profile];
    writeStoredProfiles(next);
    return next;
  }
  return invoke<CustomProfile[]>('save_profile', { profile });
}

export async function removeProfile(name: string): Promise<CustomProfile[]> {
  if (!isTauri()) {
    const next = readStoredProfiles().filter(
      (p) => p.name.toLowerCase() !== name.toLowerCase()
    );
    writeStoredProfiles(next);
    return next;
  }
  return invoke<CustomProfile[]>('remove_profile', { name });
}

export async function getRewriteProfile(
  mode: RewriteMode,
  custom: RewriteProfile | null
): Promise<RewriteProfile> {
  if (!isTauri()) {
    if (mode === 'generic') {
      return {
        make: 'Apple',
        model: 'iPhone 13',
        software: '17.0',
        date_time_exif: '2020:01:01 12:00:00',
        gps_lat: null,
        gps_lon: null,
        artist: null,
        copyright: null,
      };
    }
    if (mode === 'randomize') {
      return {
        make: 'Google',
        model: 'Pixel 8',
        software: '15',
        date_time_exif: '2024:06:14 15:42:10',
        gps_lat: 35.6812,
        gps_lon: 139.7671,
        artist: 'Jordan Lee',
        copyright: null,
      };
    }
    return custom ?? {
      make: null,
      model: null,
      software: null,
      date_time_exif: null,
      gps_lat: null,
      gps_lon: null,
      artist: null,
      copyright: null,
    };
  }
  return invoke<RewriteProfile>('get_rewrite_profile', { mode, custom });
}

export async function expandPaths(paths: string[]): Promise<string[]> {
  if (!isTauri()) return paths;
  return invoke<string[]>('expand_paths', { paths });
}

export async function inspectFiles(paths: string[]): Promise<InspectReport[]> {
  if (!isTauri()) return [];
  return invoke<InspectReport[]>('inspect_files', { paths });
}

export async function inspectSingleFile(path: string): Promise<InspectReport> {
  return invoke<InspectReport>('inspect_single_file', { path });
}

export async function startWipeBatch(
  paths: string[],
  options: CleanOptions
): Promise<BatchSummary> {
  return invoke<BatchSummary>('start_wipe_batch', { paths, options });
}

export async function cancelWipeBatch(): Promise<void> {
  if (!isTauri()) return;
  await invoke('cancel_wipe_batch');
}

export async function exportReport(
  results: CleanFileResult[],
  format: 'json' | 'md'
): Promise<string | null> {
  if (!isTauri()) return null;
  const ext = format === 'md' ? 'md' : 'json';
  const target = await save({
    defaultPath: `wipeit-report.${ext}`,
    filters: [{ name: format.toUpperCase(), extensions: [ext] }],
  });
  if (!target) return null;
  return invoke<string>('export_verification_report', {
    results,
    format,
    outputPath: target,
  });
}

export async function pickFiles(): Promise<string[]> {
  if (!isTauri()) return [];
  const res = await open({ multiple: true, directory: false });
  if (!res) return [];
  return Array.isArray(res) ? res : [res];
}

export async function pickFolder(): Promise<string[]> {
  if (!isTauri()) return [];
  const res = await open({ multiple: false, directory: true });
  if (!res) return [];
  return Array.isArray(res) ? res : [res];
}

export async function openExternal(url: string): Promise<void> {
  if (!isTauri()) {
    window.open(url, '_blank', 'noopener,noreferrer');
    return;
  }
  await openUrl(url);
}

export async function listenWipeProgress(
  handler: (ev: BatchProgressEvent) => void
): Promise<UnlistenFn> {
  if (!isTauri()) return () => {};
  return listen<BatchProgressEvent>('wipe-progress', (e) => handler(e.payload));
}

export async function listenDragDrop(
  onEnter: () => void,
  onLeave: () => void,
  onDrop: (paths: string[]) => void
): Promise<UnlistenFn> {
  if (!isTauri()) return () => {};
  const win = getCurrentWindow();
  return win.onDragDropEvent((event) => {
    if (event.payload.type === 'enter' || event.payload.type === 'over') {
      onEnter();
    } else if (event.payload.type === 'leave') {
      onLeave();
    } else if (event.payload.type === 'drop') {
      onLeave();
      if (event.payload.paths.length > 0) {
        onDrop(event.payload.paths);
      }
    }
  });
}

export const windowControls = {
  minimize: () => (isTauri() ? getCurrentWindow().minimize() : Promise.resolve()),
  toggleMaximize: () => (isTauri() ? getCurrentWindow().toggleMaximize() : Promise.resolve()),
  close: () => (isTauri() ? getCurrentWindow().close() : Promise.resolve()),
};

export function fallbackPreset(preset: CleanPreset): CleanOptions {
  const base: CleanOptions = {
    output: 'copy',
    encode: {
      tier: 'standard',
      zoom_percent: 0,
      crop: null,
      restore_resolution: false,
    },
    profile: null,
    documents: {
      rewrite_pdf: false,
      accept_tracked_changes: false,
      remove_comments: false,
      remove_speaker_notes: false,
      remove_hidden_sheets: false,
    },
    filesystem: {
      clear_zone_identifier: true,
      reset_timestamps: true,
      clear_all_alternate_streams: false,
      neutralize_file_name: false,
    },
    normalize_encoder_fingerprints: false,
    verify: true,
  };
  if (preset === 'fast') {
    base.verify = false;
  } else if (preset === 'thorough') {
    base.encode.tier = 'deep';
    base.encode.zoom_percent = 1;
    base.normalize_encoder_fingerprints = true;
    base.filesystem.clear_all_alternate_streams = true;
    base.documents.rewrite_pdf = true;
  } else if (preset === 'maximum') {
    base.encode.tier = 'maximum';
    base.encode.zoom_percent = 1;
    base.encode.restore_resolution = true;
    base.normalize_encoder_fingerprints = true;
    base.filesystem.clear_all_alternate_streams = true;
    base.documents.rewrite_pdf = true;
  }
  return base;
}
