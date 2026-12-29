import React, { useEffect, useMemo, useState } from 'react';
import {
  Check,
  Coffee,
  Download,
  Eraser,
  FilePlus2,
  FolderPlus,
  Info,
  Minus,
  Moon,
  PenLine,
  ScanSearch,
  Settings,
  Shuffle,
  Square,
  Star,
  Sun,
  Upload,
  X,
} from 'lucide-react';
import {
  cancelWipeBatch,
  expandPaths,
  exportReport,
  fallbackPreset,
  getAppVersion,
  getPresetOptions,
  getRewriteProfile,
  getToolsDiagnostics,
  inspectFiles,
  listCustomProfiles,
  listenDragDrop,
  listenWipeProgress,
  openExternal,
  pickFiles,
  pickFolder,
  removeProfile,
  saveProfile,
  startWipeBatch,
  windowControls,
} from './api';
import type {
  CleanFileResult,
  CleanOptions,
  CleanPreset,
  CustomProfile,
  DiffEntry,
  EncodeTier,
  FindingAction,
  MetadataCategory,
  NavTab,
  OutputMode,
  QueueItem,
  RewriteMode,
  RewriteProfile,
  RiskLevel,
  ThemeMode,
  ToolsDiagnostics,
} from './types';

const CATEGORY_LABELS: Record<MetadataCategory, string> = {
  gps: 'Location',
  camera: 'Camera',
  author: 'Author',
  document: 'Document',
  streams: 'Media',
  system: 'System',
  other: 'Other',
};

const RISK_LABELS: Record<RiskLevel, string> = {
  clean: 'Clean',
  low: 'Low',
  medium: 'Medium',
  high: 'High',
  critical: 'Critical',
};

function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(1)} MB`;
}

function fileNameFromPath(p: string): string {
  const parts = p.split(/[\\/]/);
  return parts[parts.length - 1] || p;
}

export const App: React.FC = () => {
  const [tab, setTab] = useState<NavTab>('wipe');
  const [theme, setTheme] = useState<ThemeMode>('dark');
  const [version, setVersion] = useState('2.0.1');
  const [tools, setTools] = useState<ToolsDiagnostics | null>(null);

  const [preset, setPreset] = useState<CleanPreset>('standard');
  const [options, setOptions] = useState<CleanOptions>(() => fallbackPreset('standard'));
  const [customProfiles, setCustomProfiles] = useState<CustomProfile[]>([]);
  const [activeProfileName, setActiveProfileName] = useState<string | null>(null);

  const [queue, setQueue] = useState<QueueItem[]>([]);
  const [selectedPath, setSelectedPath] = useState<string | null>(null);
  const [dragging, setDragging] = useState(false);
  const [running, setRunning] = useState(false);

  const [rewriteMode, setRewriteMode] = useState<RewriteMode>('generic');
  const [rewriteProfile, setRewriteProfile] = useState<RewriteProfile>({
    make: 'Apple',
    model: 'iPhone 13',
    software: '17.0',
    date_time_exif: '2020:01:01 12:00:00',
    gps_lat: null,
    gps_lon: null,
    artist: null,
    copyright: null,
  });

  // Sync theme token to root element
  useEffect(() => {
    document.documentElement.dataset.theme = theme;
  }, [theme]);

  // Initial load: version, tool status, optional URL preview seed for visual verification
  useEffect(() => {
    void getAppVersion().then(setVersion);
    void getToolsDiagnostics().then(setTools);
    void getPresetOptions('standard').then(setOptions);

    const params = new URLSearchParams(window.location.search);
    const initialTab = params.get('tab') as NavTab | null;
    if (initialTab && ['wipe', 'inspect', 'rewrite', 'settings', 'about'].includes(initialTab)) {
      setTab(initialTab);
    }
    const initialTheme = params.get('theme') as ThemeMode | null;
    if (initialTheme === 'light' || initialTheme === 'dark') {
      setTheme(initialTheme);
    }
    if (params.get('preview') === '1') {
      const sampleItems = buildPreviewQueue();
      setQueue(sampleItems);
      setSelectedPath(sampleItems[0].path);
      setCustomProfiles(buildPreviewProfiles());
    } else {
      void listCustomProfiles().then(setCustomProfiles);
    }
  }, []);

  // Tauri live progress & drag-drop listeners
  useEffect(() => {
    let unlistenProgress: (() => void) | undefined;
    let unlistenDrop: (() => void) | undefined;

    void listenWipeProgress((ev) => {
      setQueue((prev) =>
        prev.map((item) =>
          item.path === ev.file_path
            ? {
                ...item,
                status: ev.status === 'done' ? 'clean' : 'cleaning',
                percent: ev.file_percent,
              }
            : item
        )
      );
    }).then((fn) => {
      unlistenProgress = fn;
    });

    void listenDragDrop(
      () => setDragging(true),
      () => setDragging(false),
      (paths) => {
        void enqueuePaths(paths);
      }
    ).then((fn) => {
      unlistenDrop = fn;
    });

    return () => {
      unlistenProgress?.();
      unlistenDrop?.();
    };
  }, []);

  async function enqueuePaths(rawPaths: string[]) {
    if (rawPaths.length === 0) return;
    const expanded = await expandPaths(rawPaths);
    if (expanded.length === 0) return;

    const newPaths: string[] = [];
    setQueue((prev) => {
      const existing = new Set(prev.map((i) => i.path));
      const added: QueueItem[] = [];
      for (const p of expanded) {
        if (!existing.has(p)) {
          existing.add(p);
          newPaths.push(p);
          added.push({
            path: p,
            fileName: fileNameFromPath(p),
            fileKind: 'File',
            sizeBytes: 0,
            status: 'scanning',
            percent: 0,
            before: null,
            result: null,
          });
        }
      }
      return [...prev, ...added];
    });

    if (newPaths.length > 0) {
      setSelectedPath((curr) => curr ?? newPaths[0]);
      const reports = await inspectFiles(newPaths);
      const map = new Map(reports.map((r) => [r.path, r]));
      setQueue((prev) =>
        prev.map((item) => {
          const rep = map.get(item.path);
          if (!rep) return item;
          return {
            ...item,
            fileName: rep.file_name,
            fileKind: rep.file_kind,
            sizeBytes: rep.size_bytes,
            status: 'queued',
            before: rep,
          };
        })
      );
    }
  }

  async function handleSelectPreset(next: CleanPreset) {
    setPreset(next);
    setActiveProfileName(null);
    const built = await getPresetOptions(next);
    setOptions((prev) => ({
      ...built,
      output: built.documents.remove_hidden_sheets ? 'copy' : prev.output,
    }));
  }

  function updateOptions(mutator: (prev: CleanOptions) => CleanOptions) {
    setPreset('custom');
    setActiveProfileName(null);
    setOptions((prev) => {
      const next = mutator(prev);
      if (next.documents.remove_hidden_sheets) {
        next.output = 'copy';
      }
      return next;
    });
  }

  async function handleSaveCustomProfile(rawName: string) {
    const name = rawName.trim();
    if (!name) return;
    const saved = await saveProfile({ name, options });
    setCustomProfiles(saved);
    setActiveProfileName(name);
  }

  function handleLoadCustomProfile(profile: CustomProfile) {
    setPreset('custom');
    setActiveProfileName(profile.name);
    setOptions({
      ...profile.options,
      output: profile.options.documents.remove_hidden_sheets ? 'copy' : profile.options.output,
    });
  }

  async function handleRemoveCustomProfile(name: string) {
    const next = await removeProfile(name);
    setCustomProfiles(next);
    setActiveProfileName((curr) =>
      curr && curr.toLowerCase() === name.toLowerCase() ? null : curr
    );
  }

  async function handleRunWipe(overrideProfile?: RewriteProfile | null) {
    if (queue.length === 0 || running) return;
    setRunning(true);
    const targetPaths = queue.map((q) => q.path);

    setQueue((prev) =>
      prev.map((item) => ({
        ...item,
        status: 'cleaning',
        percent: 5,
      }))
    );

    const runOptions: CleanOptions = {
      ...options,
      profile: overrideProfile !== undefined ? overrideProfile : null,
    };

    try {
      const summary = await startWipeBatch(targetPaths, runOptions);
      const resMap = new Map<string, CleanFileResult>(
        summary.results.map((r) => [r.source_path, r])
      );
      setQueue((prev) =>
        prev.map((item) => {
          const r = resMap.get(item.path);
          if (!r) return { ...item, status: 'queued', percent: 0 };
          return {
            ...item,
            status: !r.succeeded ? 'failed' : r.verified_clean ? 'clean' : 'review',
            percent: 100,
            before: r.before ?? item.before,
            result: r,
          };
        })
      );
    } finally {
      setRunning(false);
    }
  }

  async function handleRewriteModeChange(mode: RewriteMode) {
    setRewriteMode(mode);
    const profile = await getRewriteProfile(mode, mode === 'custom' ? rewriteProfile : null);
    setRewriteProfile(profile);
  }

  const activeItem = useMemo(() => {
    if (queue.length === 0) return null;
    return queue.find((q) => q.path === selectedPath) ?? queue[0];
  }, [queue, selectedPath]);

  const completedResults = useMemo(
    () => queue.map((q) => q.result).filter((r): r is CleanFileResult => r !== null),
    [queue]
  );

  const toolsAllReady = tools
    ? tools.exiftool.available && tools.ffmpeg.available && tools.ffprobe.available
    : true;

  const viewTitle: Record<NavTab, string> = {
    wipe: 'Wipe',
    inspect: 'Inspect',
    rewrite: 'Rewrite',
    settings: 'Settings',
    about: 'About',
  };

  return (
    <div className="app-shell">
      {/* Slim Left Rail */}
      <aside className="rail">
        <div className="rail-brand" data-tauri-drag-region>
          <img src="/wipeit-256.png" alt="WIPEit" className="rail-brand-icon" />
          <span className="rail-brand-title">WIPEit</span>
        </div>

        <nav className="rail-nav" aria-label="Primary">
          <button
            type="button"
            className={`rail-item ${tab === 'wipe' ? 'active' : ''}`}
            onClick={() => setTab('wipe')}
          >
            <Eraser size={16} strokeWidth={1.8} />
            <span>Wipe</span>
            {queue.length > 0 && <span className="rail-badge">{queue.length}</span>}
          </button>

          <button
            type="button"
            className={`rail-item ${tab === 'inspect' ? 'active' : ''}`}
            onClick={() => setTab('inspect')}
          >
            <ScanSearch size={16} strokeWidth={1.8} />
            <span>Inspect</span>
          </button>

          <button
            type="button"
            className={`rail-item ${tab === 'rewrite' ? 'active' : ''}`}
            onClick={() => setTab('rewrite')}
          >
            <PenLine size={16} strokeWidth={1.8} />
            <span>Rewrite</span>
          </button>

          <button
            type="button"
            className={`rail-item ${tab === 'settings' ? 'active' : ''}`}
            onClick={() => setTab('settings')}
          >
            <Settings size={16} strokeWidth={1.8} />
            <span>Settings</span>
          </button>

          <button
            type="button"
            className={`rail-item ${tab === 'about' ? 'active' : ''}`}
            onClick={() => setTab('about')}
          >
            <Info size={16} strokeWidth={1.8} />
            <span>About</span>
          </button>
        </nav>

        <div className="rail-footer">
          <button
            type="button"
            className="rail-pill-btn"
            onClick={() => setTheme((t) => (t === 'dark' ? 'light' : 'dark'))}
          >
            {theme === 'dark' ? <Sun size={14} /> : <Moon size={14} />}
            <span>{theme === 'dark' ? 'Light' : 'Dark'}</span>
          </button>

          <button
            type="button"
            className="rail-pill-btn"
            onClick={() => setTab('settings')}
          >
            <span className={`status-dot ${toolsAllReady ? 'ok' : 'warn'}`} />
            <span>{toolsAllReady ? 'Ready' : 'Tools'}</span>
          </button>
        </div>
      </aside>

      {/* Main Column */}
      <div className="main-col">
        <header className="titlebar" data-tauri-drag-region>
          <h1 className="view-heading" data-tauri-drag-region>
            {viewTitle[tab]}
          </h1>
          <div className="titlebar-actions">
            <button
              type="button"
              className="win-btn"
              aria-label="Minimize"
              onClick={() => void windowControls.minimize()}
            >
              <Minus size={15} />
            </button>
            <button
              type="button"
              className="win-btn"
              aria-label="Maximize"
              onClick={() => void windowControls.toggleMaximize()}
            >
              <Square size={12} />
            </button>
            <button
              type="button"
              className="win-btn close"
              aria-label="Close"
              onClick={() => void windowControls.close()}
            >
              <X size={15} />
            </button>
          </div>
        </header>

        <main className="content-area">
          {tab === 'wipe' && (
            <>
              <div className="toolbar">
                <div className="toolbar-group">
                  <div className="segmented" role="group" aria-label="Preset">
                    {(['fast', 'standard', 'thorough', 'maximum'] as CleanPreset[]).map((p) => (
                      <button
                        key={p}
                        type="button"
                        className={`seg-btn ${preset === p ? 'active' : ''}`}
                        aria-pressed={preset === p}
                        onClick={() => void handleSelectPreset(p)}
                      >
                        {p.charAt(0).toUpperCase() + p.slice(1)}
                      </button>
                    ))}
                  </div>

                  <div className="segmented" role="group" aria-label="Output">
                    <button
                      type="button"
                      className={`seg-btn ${options.output === 'copy' ? 'active' : ''}`}
                      aria-pressed={options.output === 'copy'}
                      onClick={() =>
                        setOptions((prev) => ({ ...prev, output: 'copy' }))
                      }
                    >
                      Copy
                    </button>
                    <button
                      type="button"
                      className={`seg-btn danger ${options.output === 'in_place' ? 'active' : ''}`}
                      aria-pressed={options.output === 'in_place'}
                      disabled={options.documents.remove_hidden_sheets}
                      onClick={() =>
                        setOptions((prev) => ({ ...prev, output: 'in_place' }))
                      }
                    >
                      In-Place
                    </button>
                  </div>
                </div>

                <div className="toolbar-group">
                  {queue.length > 0 && !running && (
                    <button
                      type="button"
                      className="btn btn-ghost"
                      onClick={() => {
                        setQueue([]);
                        setSelectedPath(null);
                      }}
                    >
                      Clear
                    </button>
                  )}

                  {running ? (
                    <button
                      type="button"
                      className="btn"
                      onClick={() => void cancelWipeBatch()}
                    >
                      <X size={15} />
                      <span>Cancel</span>
                    </button>
                  ) : (
                    <button
                      type="button"
                      className="btn btn-primary"
                      disabled={queue.length === 0}
                      onClick={() => void handleRunWipe(null)}
                    >
                      <Eraser size={15} />
                      <span>Wipe</span>
                    </button>
                  )}
                </div>
              </div>

              <section
                className={`dropzone ${queue.length > 0 ? 'compact' : ''} ${dragging ? 'dragging' : ''}`}
              >
                <div className="dropzone-lead">
                  <div className="dropzone-icon">
                    <Upload size={queue.length > 0 ? 16 : 20} strokeWidth={1.9} />
                  </div>
                  <span className="dropzone-title">Drop files or folders</span>
                </div>

                <div className="dropzone-actions">
                  <button
                    type="button"
                    className="btn"
                    onClick={() => void pickFiles().then(enqueuePaths)}
                  >
                    <FilePlus2 size={15} />
                    <span>Files</span>
                  </button>
                  <button
                    type="button"
                    className="btn"
                    onClick={() => void pickFolder().then(enqueuePaths)}
                  >
                    <FolderPlus size={15} />
                    <span>Folder</span>
                  </button>
                </div>
              </section>

              {queue.length > 0 && (
                <div className="table-wrap">
                  <table className="data-table">
                    <thead>
                      <tr>
                        <th className="col-file">File</th>
                        <th className="col-kind">Type</th>
                        <th className="col-risk">Risk</th>
                        <th className="col-tags">Tags</th>
                        <th className="col-status">Status</th>
                        <th className="col-act" aria-label="Remove" />
                      </tr>
                    </thead>
                    <tbody>
                      {queue.map((item) => {
                        const risk = item.before?.risk_level ?? 'clean';
                        const beforeTags = item.before?.tag_count ?? 0;
                        const afterTags = item.result?.after?.tag_count;
                        return (
                          <tr
                            key={item.path}
                            className="clickable"
                            onClick={() => {
                              setSelectedPath(item.path);
                              setTab('inspect');
                            }}
                          >
                            <td className="col-file">
                              <div className="file-cell">
                                <span className="file-name">{item.fileName}</span>
                              </div>
                            </td>
                            <td className="col-kind">
                              <span className="pill pill-neutral">{item.fileKind}</span>
                            </td>
                            <td className="col-risk">
                              {item.status === 'clean' ? (
                                <span className="pill pill-clean">Clean</span>
                              ) : item.before ? (
                                <span className={`pill pill-${risk}`}>
                                  {RISK_LABELS[risk]} · {item.before.risk_score}
                                </span>
                              ) : (
                                <span className="pill pill-neutral">...</span>
                              )}
                            </td>
                            <td className="col-tags">
                              {afterTags !== undefined ? (
                                <span>
                                  {beforeTags} → {afterTags}
                                </span>
                              ) : (
                                <span>{beforeTags}</span>
                              )}
                            </td>
                            <td className="col-status">
                              {item.status === 'cleaning' ? (
                                <div className="progress-track">
                                  <div
                                    className="progress-fill"
                                    style={{ width: `${item.percent}%` }}
                                  />
                                </div>
                              ) : item.status === 'clean' ? (
                                <span className="pill pill-clean">
                                  <Check size={12} /> Verified
                                </span>
                              ) : item.status === 'review' ? (
                                <span className="pill pill-medium">Review</span>
                              ) : item.status === 'failed' ? (
                                <span className="pill pill-critical">Failed</span>
                              ) : (
                                <span className="pill pill-neutral">Queued</span>
                              )}
                            </td>
                            <td className="col-act">
                              <button
                                type="button"
                                className="row-remove"
                                aria-label={`Remove ${item.fileName}`}
                                onClick={(e) => {
                                  e.stopPropagation();
                                  setQueue((prev) => prev.filter((q) => q.path !== item.path));
                                }}
                              >
                                <X size={14} />
                              </button>
                            </td>
                          </tr>
                        );
                      })}
                    </tbody>
                  </table>
                </div>
              )}
            </>
          )}

          {tab === 'inspect' && (
            <>
              {!activeItem ? (
                <div className="empty-panel">
                  <ScanSearch size={28} />
                  <button
                    type="button"
                    className="btn"
                    onClick={() => void pickFiles().then(enqueuePaths)}
                  >
                    <FilePlus2 size={15} />
                    <span>Open File</span>
                  </button>
                </div>
              ) : (
                <InspectView
                  queue={queue}
                  activeItem={activeItem}
                  onSelect={setSelectedPath}
                  onExport={(fmt) => {
                    const payload =
                      completedResults.length > 0
                        ? completedResults
                        : activeItem.result
                          ? [activeItem.result]
                          : [];
                    if (payload.length > 0) {
                      void exportReport(payload, fmt);
                    }
                  }}
                  canExport={completedResults.length > 0}
                />
              )}
            </>
          )}

          {tab === 'rewrite' && (
            <>
              <div className="toolbar">
                <div className="segmented" role="group" aria-label="Rewrite mode">
                  {(['generic', 'randomize', 'custom'] as RewriteMode[]).map((m) => (
                    <button
                      key={m}
                      type="button"
                      className={`seg-btn ${rewriteMode === m ? 'active' : ''}`}
                      aria-pressed={rewriteMode === m}
                      onClick={() => void handleRewriteModeChange(m)}
                    >
                      {m === 'randomize' ? 'Random' : m.charAt(0).toUpperCase() + m.slice(1)}
                    </button>
                  ))}
                </div>

                <div className="toolbar-group">
                  {rewriteMode !== 'generic' && (
                    <button
                      type="button"
                      className="btn"
                      onClick={() => void handleRewriteModeChange('randomize')}
                    >
                      <Shuffle size={15} />
                      <span>Randomize</span>
                    </button>
                  )}

                  <button
                    type="button"
                    className="btn btn-primary"
                    disabled={queue.length === 0 || running}
                    onClick={() => {
                      setTab('wipe');
                      void handleRunWipe(rewriteProfile);
                    }}
                  >
                    <PenLine size={15} />
                    <span>Apply</span>
                  </button>
                </div>
              </div>

              <div className="form-grid">
                <label className="field">
                  <span className="field-label">Make</span>
                  <input
                    className="text-input"
                    value={rewriteProfile.make ?? ''}
                    disabled={rewriteMode === 'generic'}
                    onChange={(e) => {
                      setRewriteMode('custom');
                      setRewriteProfile((p) => ({ ...p, make: e.target.value || null }));
                    }}
                  />
                </label>

                <label className="field">
                  <span className="field-label">Model</span>
                  <input
                    className="text-input"
                    value={rewriteProfile.model ?? ''}
                    disabled={rewriteMode === 'generic'}
                    onChange={(e) => {
                      setRewriteMode('custom');
                      setRewriteProfile((p) => ({ ...p, model: e.target.value || null }));
                    }}
                  />
                </label>

                <label className="field">
                  <span className="field-label">Software</span>
                  <input
                    className="text-input"
                    value={rewriteProfile.software ?? ''}
                    disabled={rewriteMode === 'generic'}
                    onChange={(e) => {
                      setRewriteMode('custom');
                      setRewriteProfile((p) => ({ ...p, software: e.target.value || null }));
                    }}
                  />
                </label>

                <label className="field">
                  <span className="field-label">Capture Date</span>
                  <input
                    className="text-input"
                    value={rewriteProfile.date_time_exif ?? ''}
                    placeholder="2024:01:01 12:00:00"
                    disabled={rewriteMode === 'generic'}
                    onChange={(e) => {
                      setRewriteMode('custom');
                      setRewriteProfile((p) => ({
                        ...p,
                        date_time_exif: e.target.value || null,
                      }));
                    }}
                  />
                </label>

                <label className="field">
                  <span className="field-label">Latitude</span>
                  <input
                    className="text-input"
                    type="number"
                    step="0.0001"
                    value={rewriteProfile.gps_lat ?? ''}
                    disabled={rewriteMode === 'generic'}
                    onChange={(e) => {
                      setRewriteMode('custom');
                      const val = e.target.value === '' ? null : Number(e.target.value);
                      setRewriteProfile((p) => ({ ...p, gps_lat: val }));
                    }}
                  />
                </label>

                <label className="field">
                  <span className="field-label">Longitude</span>
                  <input
                    className="text-input"
                    type="number"
                    step="0.0001"
                    value={rewriteProfile.gps_lon ?? ''}
                    disabled={rewriteMode === 'generic'}
                    onChange={(e) => {
                      setRewriteMode('custom');
                      const val = e.target.value === '' ? null : Number(e.target.value);
                      setRewriteProfile((p) => ({ ...p, gps_lon: val }));
                    }}
                  />
                </label>

                <label className="field">
                  <span className="field-label">Artist</span>
                  <input
                    className="text-input"
                    value={rewriteProfile.artist ?? ''}
                    disabled={rewriteMode === 'generic'}
                    onChange={(e) => {
                      setRewriteMode('custom');
                      setRewriteProfile((p) => ({ ...p, artist: e.target.value || null }));
                    }}
                  />
                </label>

                <label className="field">
                  <span className="field-label">Copyright</span>
                  <input
                    className="text-input"
                    value={rewriteProfile.copyright ?? ''}
                    disabled={rewriteMode === 'generic'}
                    onChange={(e) => {
                      setRewriteMode('custom');
                      setRewriteProfile((p) => ({ ...p, copyright: e.target.value || null }));
                    }}
                  />
                </label>
              </div>
            </>
          )}

          {tab === 'settings' && (
            <SettingsView
              options={options}
              theme={theme}
              tools={tools}
              profiles={customProfiles}
              activeProfileName={activeProfileName}
              onTheme={setTheme}
              onUpdate={updateOptions}
              onSaveProfile={handleSaveCustomProfile}
              onLoadProfile={handleLoadCustomProfile}
              onRemoveProfile={handleRemoveCustomProfile}
            />
          )}

          {tab === 'about' && (
            <div className="about-wrap">
              <div className="about-hero">
                <img src="/wipeit-256.png" alt="WIPEit" className="about-hero-icon" />
                <div>
                  <div className="about-hero-name">WIPEit</div>
                  <div className="about-hero-ver">v{version}</div>
                </div>
              </div>

              <div className="about-rows">
                <div className="about-row">
                  <span className="about-row-label">Version</span>
                  <span className="about-row-value">v{version}</span>
                </div>
                <div className="about-row">
                  <span className="about-row-label">Author</span>
                  <span className="about-row-value">jokwa135</span>
                </div>
                <div className="about-row">
                  <span className="about-row-label">License</span>
                  <span className="about-row-value">MIT</span>
                </div>
                <div className="about-row">
                  <span className="about-row-label">Source</span>
                  <span className="about-row-value">github.com/jokwa135/WIPEit</span>
                </div>
              </div>

              <div className="about-actions">
                <button
                  type="button"
                  className="about-pill"
                  onClick={() => void openExternal('https://github.com/jokwa135/WIPEit')}
                >
                  <Star size={16} color="#e5484d" fill="#e5484d" />
                  <span>Star on GitHub</span>
                </button>
                <button
                  type="button"
                  className="about-pill"
                  onClick={() => void openExternal('https://buymeacoffee.com/jokwa135')}
                >
                  <Coffee size={16} color="#f59e0b" />
                  <span>Buy Me a Coffee</span>
                </button>
              </div>
            </div>
          )}
        </main>
      </div>
    </div>
  );
};

interface InspectViewProps {
  queue: QueueItem[];
  activeItem: QueueItem;
  onSelect: (path: string) => void;
  onExport: (format: 'json' | 'md') => void;
  canExport: boolean;
}

interface InspectRow {
  category: MetadataCategory;
  group: string;
  name: string;
  value: string;
  sensitive: boolean;
  removed: boolean;
  modified: DiffEntry | null;
}

const FINDING_BADGE: Record<FindingAction, { label: string; cls: string }> = {
  failed: { label: 'Failed', cls: 'pill-critical' },
  reported: { label: 'Notice', cls: 'pill-medium' },
  removed: { label: 'Removed', cls: 'pill-clean' },
  removed_opt_in: { label: 'Removed', cls: 'pill-clean' },
};

const InspectView: React.FC<InspectViewProps> = ({
  queue,
  activeItem,
  onSelect,
  onExport,
  canExport,
}) => {
  const report = activeItem.before;
  const diff = activeItem.result?.diff ?? null;
  const after = activeItem.result?.after ?? null;
  const warnings = report?.warnings ?? [];
  const findings = activeItem.result?.findings ?? [];

  const grouped = useMemo(() => {
    const removedKeys = new Set<string>();
    for (const d of diff?.removed ?? []) {
      removedKeys.add(`${d.group}:${d.name}`);
    }
    const modifiedMap = new Map<string, DiffEntry>();
    for (const d of diff?.modified ?? []) {
      modifiedMap.set(`${d.group}:${d.name}`, d);
    }

    const groups = new Map<MetadataCategory, InspectRow[]>();
    const seen = new Set<string>();

    for (const f of report?.fields ?? []) {
      const key = `${f.group}:${f.name}`;
      seen.add(key);
      const list = groups.get(f.category) ?? [];
      list.push({
        category: f.category,
        group: f.group,
        name: f.name,
        value: f.value,
        sensitive: f.sensitive,
        removed: removedKeys.has(key),
        modified: modifiedMap.get(key) ?? null,
      });
      groups.set(f.category, list);
    }

    for (const d of diff?.modified ?? []) {
      const key = `${d.group}:${d.name}`;
      if (seen.has(key)) continue;
      const list = groups.get(d.category) ?? [];
      list.push({
        category: d.category,
        group: d.group,
        name: d.name,
        value: d.after ?? '',
        sensitive: false,
        removed: false,
        modified: d,
      });
      groups.set(d.category, list);
    }

    return Array.from(groups.entries());
  }, [report, diff]);

  const hasContent = grouped.length > 0 || warnings.length > 0 || findings.length > 0;

  return (
    <>
      <div className="toolbar">
        <div className="file-tabs">
          {queue.map((q) => (
            <button
              key={q.path}
              type="button"
              className={`file-tab ${q.path === activeItem.path ? 'active' : ''}`}
              onClick={() => onSelect(q.path)}
            >
              {q.fileName}
            </button>
          ))}
        </div>

        <div className="toolbar-group">
          <button
            type="button"
            className="btn"
            disabled={!canExport}
            onClick={() => onExport('json')}
          >
            <Download size={14} />
            <span>JSON</span>
          </button>
          <button
            type="button"
            className="btn"
            disabled={!canExport}
            onClick={() => onExport('md')}
          >
            <Download size={14} />
            <span>Markdown</span>
          </button>
        </div>
      </div>

      <div className="metrics-strip">
        <div className="metric-cell">
          <span className="metric-label">Risk</span>
          <span
            className={`metric-value ${
              (after?.risk_score ?? report?.risk_score ?? 0) === 0 ? 'ok' : 'accent'
            }`}
          >
            {after ? `${report?.risk_score ?? 0} → ${after.risk_score}` : (report?.risk_score ?? 0)}
          </span>
        </div>
        <div className="metric-cell">
          <span className="metric-label">Tags</span>
          <span className="metric-value">{report?.tag_count ?? 0}</span>
        </div>
        <div className="metric-cell">
          <span className="metric-label">Removed</span>
          <span className="metric-value ok">{diff?.removed_count ?? 0}</span>
        </div>
        <div className="metric-cell">
          <span className="metric-label">Size</span>
          <span className="metric-value">{formatBytes(activeItem.sizeBytes)}</span>
        </div>
      </div>

      {!hasContent ? (
        <div className="empty-panel">
          <Check size={28} color="var(--ok)" />
          <span>Clean</span>
        </div>
      ) : (
        <>
          {grouped.map(([cat, rows]) => (
            <div key={cat}>
              <h2 className="section-heading">{CATEGORY_LABELS[cat]}</h2>
              <div className="kv-list">
                {rows.map((row, idx) => (
                  <div className="kv-row" key={`${row.group}-${row.name}-${idx}`}>
                    <span className="kv-key">{row.name}</span>
                    {row.modified ? (
                      <span className="kv-val-diff">
                        {row.modified.before !== null && (
                          <>
                            <span className="kv-val struck">{row.modified.before}</span>
                            <span className="kv-arrow" aria-hidden="true">→</span>
                          </>
                        )}
                        <span className="kv-val kv-val-after">{row.modified.after ?? ''}</span>
                      </span>
                    ) : (
                      <span className={`kv-val ${row.removed ? 'struck' : ''}`}>{row.value}</span>
                    )}
                    <span
                      className={`pill ${
                        row.modified
                          ? 'pill-rewritten'
                          : row.removed
                            ? 'pill-clean'
                            : row.sensitive
                              ? 'pill-high'
                              : 'pill-neutral'
                      }`}
                    >
                      {row.modified ? 'Rewritten' : row.removed ? 'Removed' : row.group}
                    </span>
                  </div>
                ))}
              </div>
            </div>
          ))}

          {warnings.length > 0 && (
            <div>
              <h2 className="section-heading">Warnings</h2>
              <div className="kv-list">
                {warnings.map((w, idx) => {
                  const sep = w.indexOf(':');
                  const hasPair = sep > 0 && sep < 36;
                  return (
                    <div
                      className={hasPair ? 'kv-row' : 'kv-row kv-row-single'}
                      key={`warn-${idx}`}
                    >
                      {hasPair ? (
                        <>
                          <span className="kv-key">{w.slice(0, sep).trim()}</span>
                          <span className="kv-val" title={w}>
                            {w.slice(sep + 1).trim()}
                          </span>
                        </>
                      ) : (
                        <span className="kv-val" title={w}>
                          {w}
                        </span>
                      )}
                      <span className="pill pill-medium">Warning</span>
                    </div>
                  );
                })}
              </div>
            </div>
          )}

          {findings.length > 0 && (
            <div>
              <h2 className="section-heading">Findings</h2>
              <div className="kv-list">
                {findings.map((f, idx) => {
                  const badge = FINDING_BADGE[f.action];
                  return (
                    <div className="kv-row" key={`finding-${f.layer}-${f.item}-${idx}`}>
                      <span className="kv-key" title={f.item}>
                        {f.item}
                      </span>
                      <span className="kv-val" title={f.detail}>
                        {f.detail}
                      </span>
                      <span className={`pill ${badge.cls}`}>{badge.label}</span>
                    </div>
                  );
                })}
              </div>
            </div>
          )}
        </>
      )}
    </>
  );
};

interface SettingsViewProps {
  options: CleanOptions;
  theme: ThemeMode;
  tools: ToolsDiagnostics | null;
  profiles: CustomProfile[];
  activeProfileName: string | null;
  onTheme: (t: ThemeMode) => void;
  onUpdate: (mutator: (prev: CleanOptions) => CleanOptions) => void;
  onSaveProfile: (name: string) => Promise<void>;
  onLoadProfile: (profile: CustomProfile) => void;
  onRemoveProfile: (name: string) => Promise<void>;
}

const Switch: React.FC<{ checked: boolean; onChange: (v: boolean) => void; label: string }> = ({
  checked,
  onChange,
  label,
}) => (
  <label className="switch">
    <input
      type="checkbox"
      role="switch"
      aria-label={label}
      checked={checked}
      onChange={(e) => onChange(e.target.checked)}
    />
    <span className="switch-track" />
  </label>
);

const SettingsView: React.FC<SettingsViewProps> = ({
  options,
  theme,
  tools,
  profiles,
  activeProfileName,
  onTheme,
  onUpdate,
  onSaveProfile,
  onLoadProfile,
  onRemoveProfile,
}) => {
  const [profileName, setProfileName] = useState('');
  const crop = options.encode.crop ?? { width: 0, height: 0, x: 0, y: 0 };

  const setCropField = (key: 'width' | 'height' | 'x' | 'y', val: number) => {
    onUpdate((prev) => {
      const nextCrop = { ...(prev.encode.crop ?? { width: 0, height: 0, x: 0, y: 0 }), [key]: val };
      const active = nextCrop.width > 0 && nextCrop.height > 0 ? nextCrop : null;
      return { ...prev, encode: { ...prev.encode, crop: active } };
    });
  };

  const handleSubmitProfile = (e: React.FormEvent) => {
    e.preventDefault();
    const trimmed = profileName.trim();
    if (!trimmed) return;
    setProfileName('');
    void onSaveProfile(trimmed);
  };

  const punchInPct = `${(options.encode.zoom_percent / 5) * 100}%`;

  return (
    <>
      <div className="settings-group">
        <h2 className="section-heading">Profiles</h2>
        <div className="setting-row">
          <span className="setting-label">Save Profile</span>
          <form className="profile-save-wrap" onSubmit={handleSubmitProfile}>
            <input
              className="text-input profile-input"
              type="text"
              placeholder="Profile name"
              aria-label="Profile Name"
              value={profileName}
              onChange={(e) => setProfileName(e.target.value)}
            />
            <button
              type="submit"
              className="btn btn-compact"
              disabled={!profileName.trim()}
            >
              Save
            </button>
          </form>
        </div>
        {profiles.length > 0 && (
          <div className="setting-row">
            <span className="setting-label">Saved</span>
            <div className="profile-chips">
              {profiles.map((p) => {
                const isActive =
                  activeProfileName !== null &&
                  activeProfileName.toLowerCase() === p.name.toLowerCase();
                return (
                  <div
                    key={p.name}
                    className={`profile-chip ${isActive ? 'active' : ''}`}
                  >
                    <button
                      type="button"
                      className="profile-chip-load"
                      onClick={() => onLoadProfile(p)}
                    >
                      {p.name}
                    </button>
                    <button
                      type="button"
                      className="profile-chip-del"
                      aria-label={`Delete ${p.name}`}
                      onClick={() => void onRemoveProfile(p.name)}
                    >
                      <X size={12} />
                    </button>
                  </div>
                );
              })}
            </div>
          </div>
        )}
      </div>

      <div className="settings-group">
        <h2 className="section-heading">Output</h2>
        <div className="setting-row">
          <span className="setting-label">Output Mode</span>
          <div className="segmented">
            {(['copy', 'in_place'] as OutputMode[]).map((m) => (
              <button
                key={m}
                type="button"
                className={`seg-btn ${options.output === m ? 'active' : ''}`}
                disabled={m === 'in_place' && options.documents.remove_hidden_sheets}
                onClick={() => onUpdate((p) => ({ ...p, output: m }))}
              >
                {m === 'copy' ? 'Copy' : 'In-Place'}
              </button>
            ))}
          </div>
        </div>
        <div className="setting-row">
          <span className="setting-label">Rename Files</span>
          <Switch
            label="Rename Files"
            checked={options.filesystem.neutralize_file_name}
            onChange={(v) =>
              onUpdate((p) => ({ ...p, filesystem: { ...p.filesystem, neutralize_file_name: v } }))
            }
          />
        </div>
      </div>

      <div className="settings-group">
        <h2 className="section-heading">Video</h2>
        <div className="setting-row">
          <span className="setting-label">Video Level</span>
          <div className="segmented">
            {(['standard', 'deep', 'maximum'] as EncodeTier[]).map((t) => (
              <button
                key={t}
                type="button"
                className={`seg-btn ${options.encode.tier === t ? 'active' : ''}`}
                onClick={() => onUpdate((p) => ({ ...p, encode: { ...p.encode, tier: t } }))}
              >
                {t.charAt(0).toUpperCase() + t.slice(1)}
              </button>
            ))}
          </div>
        </div>
        <div className="setting-row">
          <span className="setting-label">Punch-In</span>
          <div className="range-wrap">
            <input
              type="range"
              aria-label="Punch-In"
              aria-valuetext={`${options.encode.zoom_percent}%`}
              min={0}
              max={5}
              step={0.5}
              value={options.encode.zoom_percent}
              style={{ '--slider-progress': punchInPct } as React.CSSProperties}
              onChange={(e) =>
                onUpdate((p) => ({
                  ...p,
                  encode: { ...p.encode, zoom_percent: Number(e.target.value) },
                }))
              }
            />
            <span className="range-val">{options.encode.zoom_percent}%</span>
          </div>
        </div>
        <div className="setting-row">
          <span className="setting-label">Restore Size</span>
          <Switch
            label="Restore Size"
            checked={options.encode.restore_resolution}
            onChange={(v) =>
              onUpdate((p) => ({ ...p, encode: { ...p.encode, restore_resolution: v } }))
            }
          />
        </div>
        <div className="setting-row">
          <span className="setting-label">Crop</span>
          <div className="crop-grid">
            <input
              className="crop-input"
              type="number"
              min={0}
              placeholder="W"
              aria-label="Crop Width"
              value={crop.width || ''}
              onChange={(e) => setCropField('width', Number(e.target.value) || 0)}
            />
            <input
              className="crop-input"
              type="number"
              min={0}
              placeholder="H"
              aria-label="Crop Height"
              value={crop.height || ''}
              onChange={(e) => setCropField('height', Number(e.target.value) || 0)}
            />
            <input
              className="crop-input"
              type="number"
              min={0}
              placeholder="X"
              aria-label="Crop X"
              value={crop.x || ''}
              onChange={(e) => setCropField('x', Number(e.target.value) || 0)}
            />
            <input
              className="crop-input"
              type="number"
              min={0}
              placeholder="Y"
              aria-label="Crop Y"
              value={crop.y || ''}
              onChange={(e) => setCropField('y', Number(e.target.value) || 0)}
            />
          </div>
        </div>
      </div>

      <div className="settings-group">
        <h2 className="section-heading">Documents</h2>
        <div className="setting-row">
          <span className="setting-label">Comments</span>
          <Switch
            label="Comments"
            checked={options.documents.remove_comments}
            onChange={(v) =>
              onUpdate((p) => ({ ...p, documents: { ...p.documents, remove_comments: v } }))
            }
          />
        </div>
        <div className="setting-row">
          <span className="setting-label">Speaker Notes</span>
          <Switch
            label="Speaker Notes"
            checked={options.documents.remove_speaker_notes}
            onChange={(v) =>
              onUpdate((p) => ({ ...p, documents: { ...p.documents, remove_speaker_notes: v } }))
            }
          />
        </div>
        <div className="setting-row">
          <span className="setting-label">Tracked Changes</span>
          <Switch
            label="Tracked Changes"
            checked={options.documents.accept_tracked_changes}
            onChange={(v) =>
              onUpdate((p) => ({
                ...p,
                documents: { ...p.documents, accept_tracked_changes: v },
              }))
            }
          />
        </div>
        <div className="setting-row">
          <span className="setting-label">Rebuild PDF</span>
          <Switch
            label="Rebuild PDF"
            checked={options.documents.rewrite_pdf}
            onChange={(v) =>
              onUpdate((p) => ({ ...p, documents: { ...p.documents, rewrite_pdf: v } }))
            }
          />
        </div>
        <div className="setting-row">
          <span className="setting-label">Hidden Sheets</span>
          <Switch
            label="Hidden Sheets"
            checked={options.documents.remove_hidden_sheets}
            onChange={(v) =>
              onUpdate((p) => ({
                ...p,
                documents: { ...p.documents, remove_hidden_sheets: v },
              }))
            }
          />
        </div>
      </div>

      <div className="settings-group">
        <h2 className="section-heading">Images &amp; System</h2>
        <div className="setting-row">
          <span className="setting-label">Re-encode JPEG</span>
          <Switch
            label="Re-encode JPEG"
            checked={options.normalize_encoder_fingerprints}
            onChange={(v) => onUpdate((p) => ({ ...p, normalize_encoder_fingerprints: v }))}
          />
        </div>
        <div className="setting-row">
          <span className="setting-label">Clear Streams</span>
          <Switch
            label="Clear Streams"
            checked={options.filesystem.clear_all_alternate_streams}
            onChange={(v) =>
              onUpdate((p) => ({
                ...p,
                filesystem: { ...p.filesystem, clear_all_alternate_streams: v },
              }))
            }
          />
        </div>
        <div className="setting-row">
          <span className="setting-label">Reset Dates</span>
          <Switch
            label="Reset Dates"
            checked={options.filesystem.reset_timestamps}
            onChange={(v) =>
              onUpdate((p) => ({ ...p, filesystem: { ...p.filesystem, reset_timestamps: v } }))
            }
          />
        </div>
        <div className="setting-row">
          <span className="setting-label">Verify Pass</span>
          <Switch
            label="Verify Pass"
            checked={options.verify}
            onChange={(v) => onUpdate((p) => ({ ...p, verify: v }))}
          />
        </div>
      </div>

      <div className="settings-group">
        <h2 className="section-heading">Appearance</h2>
        <div className="setting-row">
          <span className="setting-label">Theme</span>
          <div className="segmented">
            <button
              type="button"
              className={`seg-btn ${theme === 'dark' ? 'active' : ''}`}
              onClick={() => onTheme('dark')}
            >
              Dark
            </button>
            <button
              type="button"
              className={`seg-btn ${theme === 'light' ? 'active' : ''}`}
              onClick={() => onTheme('light')}
            >
              Light
            </button>
          </div>
        </div>
      </div>

      {tools && (
        <div className="settings-group">
          <h2 className="section-heading">Engines</h2>
          {[tools.exiftool, tools.ffmpeg, tools.ffprobe, tools.qpdf].map((t) => (
            <div className="setting-row" key={t.name}>
              <span className="setting-label">{t.name}</span>
              <span className={`pill ${t.available ? 'pill-clean' : 'pill-critical'}`}>
                {t.available ? (t.version ? t.version.split(' ').slice(0, 3).join(' ') : 'Ready') : 'Missing'}
              </span>
            </div>
          ))}
        </div>
      )}
    </>
  );
};

function buildPreviewProfiles(): CustomProfile[] {
  return [
    { name: 'Social Export', options: fallbackPreset('thorough') },
    { name: 'Press Kit', options: fallbackPreset('standard') },
  ];
}

function buildPreviewQueue(): QueueItem[] {
  const imgFields = [
    { category: 'gps' as MetadataCategory, group: 'GPS', name: 'GPSLatitude', value: '37 deg 46\' 29.64" N', sensitive: true },
    { category: 'gps' as MetadataCategory, group: 'GPS', name: 'GPSLongitude', value: '122 deg 25\' 9.84" W', sensitive: true },
    { category: 'camera' as MetadataCategory, group: 'EXIF', name: 'Make', value: 'Apple', sensitive: true },
    { category: 'camera' as MetadataCategory, group: 'EXIF', name: 'Model', value: 'iPhone 15 Pro', sensitive: true },
    { category: 'camera' as MetadataCategory, group: 'EXIF', name: 'SerialNumber', value: 'F2L9X84K10PQ', sensitive: true },
    { category: 'author' as MetadataCategory, group: 'XMP', name: 'Creator', value: 'Joshua Santillan', sensitive: true },
    { category: 'system' as MetadataCategory, group: 'NTFS', name: 'Zone.Identifier', value: 'Alternate data stream', sensitive: true },
    { category: 'system' as MetadataCategory, group: 'Filesystem', name: 'ModifiedTime', value: '2026-12-27 18:14:02 UTC', sensitive: true },
  ];

  const imgBefore = {
    path: 'D:\\Media\\IMG_4821.jpg',
    file_name: 'IMG_4821.jpg',
    file_kind: 'Image',
    size_bytes: 4_820_410,
    risk_score: 88,
    risk_level: 'critical' as RiskLevel,
    tag_count: imgFields.length,
    sensitive_count: imgFields.filter((f) => f.sensitive).length,
    fields: imgFields,
    warnings: [],
  };

  const imgAfter = {
    ...imgBefore,
    risk_score: 0,
    risk_level: 'clean' as RiskLevel,
    tag_count: 0,
    sensitive_count: 0,
    fields: [],
  };

  const imgResult: CleanFileResult = {
    source_path: imgBefore.path,
    output_path: 'D:\\Media\\IMG_4821.cleaned.jpg',
    file_name: imgBefore.file_name,
    file_kind: 'Image',
    succeeded: true,
    verified_clean: true,
    message: 'Cleaned',
    tags_removed: imgFields.length,
    tags_remaining: 0,
    findings: [],
    before: imgBefore,
    after: imgAfter,
    diff: {
      removed: imgFields.map((f) => ({
        category: f.category,
        group: f.group,
        name: f.name,
        before: f.value,
        after: null,
      })),
      remaining: [],
      modified: [],
      removed_count: imgFields.length,
      remaining_count: 0,
    },
  };

  const docFields = [
    { category: 'author' as MetadataCategory, group: 'docProps/core.xml', name: 'creator', value: 'Finance Lead', sensitive: true },
    { category: 'document' as MetadataCategory, group: 'Workbook', name: 'HiddenSheets', value: 'Payroll_2026', sensitive: true },
  ];

  const videoFields = [
    { category: 'streams' as MetadataCategory, group: 'VideoStream', name: 'Codec', value: 'hevc (3840x2160)', sensitive: true },
    { category: 'streams' as MetadataCategory, group: 'QuickTime', name: 'CreationDate', value: '2026-12-27 14:22:09 UTC', sensitive: true },
    { category: 'system' as MetadataCategory, group: 'Filesystem', name: 'ModifiedTime', value: '2026-12-27 14:25:00 UTC', sensitive: true },
  ];

  return [
    {
      path: imgBefore.path,
      fileName: imgBefore.file_name,
      fileKind: 'Image',
      sizeBytes: imgBefore.size_bytes,
      status: 'clean',
      percent: 100,
      before: imgBefore,
      result: imgResult,
    },
    {
      path: 'D:\\Docs\\Q4_Forecast.xlsx',
      fileName: 'Q4_Forecast.xlsx',
      fileKind: 'Document',
      sizeBytes: 312_900,
      status: 'queued',
      percent: 0,
      before: {
        path: 'D:\\Docs\\Q4_Forecast.xlsx',
        file_name: 'Q4_Forecast.xlsx',
        file_kind: 'Document',
        size_bytes: 312_900,
        risk_score: 64,
        risk_level: 'high',
        tag_count: docFields.length,
        sensitive_count: docFields.filter((f) => f.sensitive).length,
        fields: docFields,
        warnings: ['Hidden worksheets: Payroll_2026'],
      },
      result: null,
    },
    {
      path: 'D:\\Clips\\Studio_Take_04.mp4',
      fileName: 'Studio_Take_04.mp4',
      fileKind: 'Video',
      sizeBytes: 42_500_000,
      status: 'queued',
      percent: 0,
      before: {
        path: 'D:\\Clips\\Studio_Take_04.mp4',
        file_name: 'Studio_Take_04.mp4',
        file_kind: 'Video',
        size_bytes: 42_500_000,
        risk_score: 42,
        risk_level: 'medium',
        tag_count: videoFields.length,
        sensitive_count: videoFields.filter((f) => f.sensitive).length,
        fields: videoFields,
        warnings: ['HEVC SEI requires Deep or Maximum level'],
      },
      result: null,
    },
  ];
}
