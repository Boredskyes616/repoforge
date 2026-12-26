import { useCallback, useEffect, useRef, useState } from 'react';
import { DraggableSection } from './components/DraggableSection';
import {
  AlertCircleIcon,
  AlertTriangleIcon,
  CheckCircleIcon,
  CopyIcon,
  DownloadIcon,
  FolderIcon,
  FolderOpenIcon,
  GitBranchIcon,
  InfoIcon,
  PlayIcon,
  RefreshIcon,
  RotateCcwIcon,
  SettingsIcon,
  SlidersIcon,
  StopIcon,
  TerminalIcon,
  TrashIcon,
} from './components/Icons';
import type {
  BuildState,
  CompletedBuildInfo,
  DetectedPlan,
  DialogState,
  LogEntry,
  SdkInfo,
  SectionId,
  StreamEvent,
} from './types';

const DEFAULT_SECTION_ORDER: SectionId[] = [
  'repository',
  'configuration',
  'options',
  'output',
  'activity',
];

const DEFAULT_EXPANDED: Record<SectionId, boolean> = {
  repository: true,
  configuration: true,
  options: true,
  output: true,
  activity: true,
};

const STORAGE_ORDER_KEY = 'repoforge.layout.sectionOrder.v1';
const STORAGE_EXPANDED_KEY = 'repoforge.layout.sectionExpanded.v1';

function loadSectionOrder(): SectionId[] {
  try {
    const raw = localStorage.getItem(STORAGE_ORDER_KEY);
    if (!raw) return DEFAULT_SECTION_ORDER;
    const parsed = JSON.parse(raw) as unknown;
    if (!Array.isArray(parsed)) return DEFAULT_SECTION_ORDER;
    const validSet = new Set<SectionId>(DEFAULT_SECTION_ORDER);
    const filtered = parsed.filter(
      (item): item is SectionId => typeof item === 'string' && validSet.has(item as SectionId)
    );
    const missing = DEFAULT_SECTION_ORDER.filter((id) => !filtered.includes(id));
    const merged = [...filtered, ...missing];
    return merged.length === DEFAULT_SECTION_ORDER.length ? merged : DEFAULT_SECTION_ORDER;
  } catch {
    return DEFAULT_SECTION_ORDER;
  }
}

function loadExpandedState(): Record<SectionId, boolean> {
  try {
    const raw = localStorage.getItem(STORAGE_EXPANDED_KEY);
    if (!raw) return DEFAULT_EXPANDED;
    const parsed = JSON.parse(raw) as Partial<Record<SectionId, unknown>>;
    return {
      repository: typeof parsed.repository === 'boolean' ? parsed.repository : true,
      configuration: typeof parsed.configuration === 'boolean' ? parsed.configuration : true,
      options: typeof parsed.options === 'boolean' ? parsed.options : true,
      output: typeof parsed.output === 'boolean' ? parsed.output : true,
      activity: typeof parsed.activity === 'boolean' ? parsed.activity : true,
    };
  } catch {
    return DEFAULT_EXPANDED;
  }
}

function formatNow(): string {
  const now = new Date();
  const hh = String(now.getHours()).padStart(2, '0');
  const mm = String(now.getMinutes()).padStart(2, '0');
  const ss = String(now.getSeconds()).padStart(2, '0');
  return `${hh}:${mm}:${ss}`;
}

function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
}

function isValidRepoUrl(value: string): boolean {
  const trimmed = value.trim();
  if (!trimmed || trimmed.startsWith('-') || /[\s\0]/.test(trimmed)) return false;
  if (/^[a-zA-Z0-9._-]+@[a-zA-Z0-9.-]+:[a-zA-Z0-9._\-/]+(?:\.git)?$/.test(trimmed)) return true;
  try {
    const parsed = new URL(trimmed);
    return (parsed.protocol === 'https:' || parsed.protocol === 'ssh:') && parsed.pathname.length > 1;
  } catch {
    return false;
  }
}

function reorderSections(
  order: SectionId[],
  draggedId: SectionId,
  targetId: SectionId,
  position: 'before' | 'after'
): SectionId[] {
  if (draggedId === targetId) return order;
  const withoutDragged = order.filter((id) => id !== draggedId);
  const targetIndex = withoutDragged.indexOf(targetId);
  if (targetIndex === -1) return order;
  const insertIndex = position === 'before' ? targetIndex : targetIndex + 1;
  const next = [...withoutDragged];
  next.splice(insertIndex, 0, draggedId);
  return next;
}

export default function App() {
  // Repository & Build Configuration fields
  const [repository, setRepository] = useState('');
  const [branch, setBranch] = useState('');
  const [projectPath, setProjectPath] = useState('');
  const [dotnetPath, setDotnetPath] = useState('');
  const [sdks, setSdks] = useState<SdkInfo[]>([]);
  const [selectedSdk, setSelectedSdk] = useState('');
  const [runtime, setRuntime] = useState('win-x64');
  const [deployment, setDeployment] = useState('self-contained');
  const [configuration, setConfiguration] = useState('Release');
  const [outputFolder, setOutputFolder] = useState('RepoForge Builds');

  // Publish Options (preserving original defaults)
  const [singleFile, setSingleFile] = useState(true);
  const [compression, setCompression] = useState(true);
  const [nativeBundle, setNativeBundle] = useState(true);
  const [cleanOutput, setCleanOutput] = useState(true);
  const [trim, setTrim] = useState(false);
  const [makeInstaller, setMakeInstaller] = useState(false);
  const [readyToRun, setReadyToRun] = useState(false);

  // Draggable layout state (persisted in localStorage)
  const [sectionOrder, setSectionOrder] = useState<SectionId[]>(loadSectionOrder);
  const [expanded, setExpanded] = useState<Record<SectionId, boolean>>(loadExpandedState);
  const [draggingId, setDraggingId] = useState<SectionId | null>(null);
  const [dropTarget, setDropTarget] = useState<{
    id: SectionId;
    position: 'before' | 'after';
  } | null>(null);

  // Build state
  const [buildState, setBuildState] = useState<BuildState>('idle');
  const [activeBuildId, setActiveBuildId] = useState<string | null>(null);
  const [detectedPlan, setDetectedPlan] = useState<DetectedPlan | null>(null);
  const [completedBuild, setCompletedBuild] = useState<CompletedBuildInfo | null>(null);
  const [statusText, setStatusText] = useState('Ready — connect a repository to get started.');
  const [logs, setLogs] = useState<LogEntry[]>([]);
  const [dialog, setDialog] = useState<DialogState | null>(null);
  const [copyFeedback, setCopyFeedback] = useState(false);

  const logIdRef = useRef(0);
  const logContainerRef = useRef<HTMLDivElement | null>(null);
  const eventSourceRef = useRef<EventSource | null>(null);
  const copyTimerRef = useRef<number | null>(null);

  const building = buildState === 'running';

  useEffect(() => {
    try {
      localStorage.setItem(STORAGE_ORDER_KEY, JSON.stringify(sectionOrder));
    } catch {
      // Ignore storage quota errors.
    }
  }, [sectionOrder]);

  useEffect(() => {
    try {
      localStorage.setItem(STORAGE_EXPANDED_KEY, JSON.stringify(expanded));
    } catch {
      // Ignore storage quota errors.
    }
  }, [expanded]);

  const appendLog = useCallback((message: string, isError = false, timestamp?: string) => {
    logIdRef.current += 1;
    const entry: LogEntry = {
      id: logIdRef.current,
      timestamp: timestamp ?? formatNow(),
      message,
      isError,
    };
    setLogs((prev) => {
      const next = [...prev, entry];
      return next.length > 1500 ? next.slice(next.length - 1500) : next;
    });
    if (!isError && message.length > 0) {
      setStatusText(message.length > 110 ? `${message.slice(0, 110)}…` : message);
    }
  }, []);

  const detectSdks = useCallback(
    async (customPath?: string) => {
      const targetPath = (customPath ?? dotnetPath).trim();
      try {
        const query = targetPath ? `?dotnetPath=${encodeURIComponent(targetPath)}` : '';
        const response = await fetch(`/api/sdks${query}`);
        const data = (await response.json()) as {
          executable: string;
          sdks: SdkInfo[];
          error?: string;
        };
        if (data.error) {
          appendLog(`SDK detection failed: ${data.error}`, true);
          setSdks([]);
          setSelectedSdk('');
          return;
        }
        setSdks(data.sdks);
        setSelectedSdk(data.sdks[0]?.version ?? '');
        appendLog(`Found ${data.sdks.length} installed SDK(s) using ${data.executable}`);
        for (const item of data.sdks) {
          appendLog(`  ${item.version}  [${item.path}]`);
        }
        if (data.sdks.length === 0) {
          appendLog('No .NET SDKs found. Install an SDK or select its dotnet.exe.', true);
        }
      } catch (err) {
        appendLog(
          `SDK detection failed: ${err instanceof Error ? err.message : String(err)}`,
          true
        );
      }
    },
    [appendLog, dotnetPath]
  );

  useEffect(() => {
    void detectSdks('');
    return () => {
      eventSourceRef.current?.close();
      if (copyTimerRef.current !== null) {
        window.clearTimeout(copyTimerRef.current);
      }
    };
    // Initial SDK discovery runs once on launch.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  useEffect(() => {
    const el = logContainerRef.current;
    if (el) {
      el.scrollTop = el.scrollHeight;
    }
  }, [logs]);

  const handleToggleExpand = (id: SectionId) => {
    setExpanded((prev) => ({ ...prev, [id]: !prev[id] }));
  };

  const handleResetLayout = () => {
    setSectionOrder(DEFAULT_SECTION_ORDER);
    setExpanded(DEFAULT_EXPANDED);
  };

  const handleDragStartSection = (id: SectionId) => {
    setDraggingId(id);
    setDropTarget(null);
  };

  const handleDragOverSection = (id: SectionId, position: 'before' | 'after') => {
    if (!draggingId || draggingId === id) {
      setDropTarget(null);
      return;
    }
    setDropTarget((prev) =>
      prev && prev.id === id && prev.position === position ? prev : { id, position }
    );
  };

  const handleDropOnSection = (targetId: SectionId, position: 'before' | 'after') => {
    if (draggingId && draggingId !== targetId) {
      setSectionOrder((prev) => reorderSections(prev, draggingId, targetId, position));
    }
    setDraggingId(null);
    setDropTarget(null);
  };

  const handleDragEndSection = () => {
    setDraggingId(null);
    setDropTarget(null);
  };

  const handleKeyboardMove = (id: SectionId, direction: -1 | 1) => {
    setSectionOrder((prev) => {
      const idx = prev.indexOf(id);
      const nextIdx = idx + direction;
      if (idx === -1 || nextIdx < 0 || nextIdx >= prev.length) return prev;
      const copy = [...prev];
      const [moved] = copy.splice(idx, 1);
      copy.splice(nextIdx, 0, moved);
      return copy;
    });
  };

  const handleCopyLog = async () => {
    if (logs.length === 0) return;
    const text = logs
      .map((line) => `[${line.timestamp}] ${line.isError ? 'ERROR: ' : ''}${line.message}`)
      .join('\n');
    try {
      await navigator.clipboard.writeText(text);
      setCopyFeedback(true);
      if (copyTimerRef.current !== null) window.clearTimeout(copyTimerRef.current);
      copyTimerRef.current = window.setTimeout(() => setCopyFeedback(false), 1800);
    } catch {
      appendLog('Could not copy logs to clipboard.', true);
    }
  };

  const handleBuild = async () => {
    if (!isValidRepoUrl(repository)) {
      setDialog({
        title: 'Repository required',
        message: 'Enter a valid HTTPS or SSH Git repository URL.',
        tone: 'warning',
      });
      return;
    }
    if (!outputFolder.trim()) {
      setDialog({
        title: 'Output folder required',
        message: 'Enter a destination folder name for collected build artifacts.',
        tone: 'warning',
      });
      return;
    }

    eventSourceRef.current?.close();
    setCompletedBuild(null);
    setDetectedPlan(null);
    setBuildState('running');
    setStatusText('Starting build...');
    setExpanded((prev) => ({ ...prev, activity: true }));

    try {
      const response = await fetch('/api/builds', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          repository: repository.trim(),
          branch: branch.trim(),
          dotnetPath: dotnetPath.trim(),
          sdkVersion: selectedSdk,
          projectPath: projectPath.trim(),
          outputFolder: outputFolder.trim(),
          runtime,
          deployment,
          configuration,
          singleFile,
          compression,
          nativeBundle,
          trim,
          readyToRun,
          cleanOutput,
          makeInstaller,
        }),
      });

      const payload = (await response.json()) as { id?: string; error?: string };
      if (!response.ok || !payload.id) {
        throw new Error(payload.error ?? 'Could not start build.');
      }

      const buildId = payload.id;
      setActiveBuildId(buildId);

      const source = new EventSource(`/api/builds/${buildId}/events`);
      eventSourceRef.current = source;

      source.onmessage = (event) => {
        const data = JSON.parse(event.data) as StreamEvent;
        if (data.type === 'log') {
          appendLog(data.message, Boolean(data.isError), data.timestamp);
        } else if (data.type === 'status') {
          setStatusText(data.message);
          if (data.detectedPlan) {
            setDetectedPlan(data.detectedPlan);
          }
        } else if (data.type === 'done') {
          setStatusText('Build completed successfully.');
          setBuildState('succeeded');
          setActiveBuildId(null);
          if ((data.artifactCount ?? 0) > 0) {
            setCompletedBuild({
              id: buildId,
              outputLabel: data.outputLabel ?? outputFolder.trim(),
              artifactCount: data.artifactCount ?? 0,
              artifactSizeBytes: data.artifactSizeBytes ?? 0,
            });
          }
          setDialog({
            title: 'Build succeeded',
            message: `Build completed successfully.\n\nCollected artifacts:\n${data.outputLabel ?? outputFolder.trim()} (${data.artifactCount ?? 0} file(s))`,
            tone: 'success',
          });
          source.close();
          eventSourceRef.current = null;
        } else if (data.type === 'cancelled') {
          setStatusText('Build cancelled.');
          setBuildState('cancelled');
          setActiveBuildId(null);
          source.close();
          eventSourceRef.current = null;
        } else if (data.type === 'error') {
          setStatusText('Build failed — inspect the log for details.');
          setBuildState('failed');
          setActiveBuildId(null);
          setDialog({
            title: 'Build failed',
            message: data.message,
            tone: 'error',
          });
          source.close();
          eventSourceRef.current = null;
        }
      };

      source.onerror = () => {
        if (eventSourceRef.current === source) {
          source.close();
          eventSourceRef.current = null;
          setBuildState('failed');
          setActiveBuildId(null);
        }
      };
    } catch (err) {
      const message = err instanceof Error ? err.message : String(err);
      appendLog(message, true);
      setStatusText('Build failed — inspect the log for details.');
      setBuildState('failed');
      setActiveBuildId(null);
      setDialog({
        title: 'Build failed',
        message,
        tone: 'error',
      });
    }
  };

  const handleCancel = async () => {
    if (!activeBuildId) return;
    try {
      await fetch(`/api/builds/${activeBuildId}/cancel`, { method: 'POST' });
    } catch {
      // Stream will report cancellation state.
    }
  };

  const isLayoutCustomized =
    sectionOrder.some((id, idx) => id !== DEFAULT_SECTION_ORDER[idx]) ||
    Object.values(expanded).some((val) => !val);

  const renderSection = (id: SectionId) => {
    const commonProps = {
      id,
      expanded: expanded[id],
      onToggleExpand: () => handleToggleExpand(id),
      isDragging: draggingId === id,
      dropPosition: dropTarget?.id === id ? dropTarget.position : null,
      onDragStartSection: handleDragStartSection,
      onDragOverSection: handleDragOverSection,
      onDropOnSection: handleDropOnSection,
      onDragEndSection: handleDragEndSection,
      onKeyboardMove: handleKeyboardMove,
    };

    switch (id) {
      case 'repository':
        return (
          <DraggableSection
            key={id}
            {...commonProps}
            title="Repository"
            description="Source URL, branch, detection and entry project"
            icon={<GitBranchIcon size={16} />}
          >
            <div className="form-grid">
              <div className="form-field form-field--span-2">
                <label className="field-label" htmlFor="repo-url">
                  Git repository
                </label>
                <input
                  id="repo-url"
                  className="text-input text-input--mono"
                  type="text"
                  placeholder="https://github.com/owner/repository.git"
                  value={repository}
                  onChange={(e) => setRepository(e.target.value)}
                />
              </div>

              <div className="form-field">
                <label className="field-label" htmlFor="repo-branch">
                  Branch or tag
                </label>
                <input
                  id="repo-branch"
                  className="text-input"
                  type="text"
                  placeholder="Default branch (leave blank)"
                  value={branch}
                  onChange={(e) => setBranch(e.target.value)}
                />
              </div>

              <div className="form-field">
                <label className="field-label" htmlFor="repo-project">
                  Project path
                </label>
                <div className="input-group">
                  <input
                    id="repo-project"
                    className="text-input text-input--mono"
                    type="text"
                    placeholder="Auto-detect relative to root"
                    value={projectPath}
                    onChange={(e) => setProjectPath(e.target.value)}
                  />
                  <button
                    type="button"
                    className="btn btn-secondary"
                    onClick={() => setProjectPath('')}
                    title="Clear manual override and use automatic detection"
                  >
                    Auto
                  </button>
                </div>
              </div>

              <div className="form-field form-field--span-2">
                <div className="detection-row" aria-live="polite">
                  <div>
                    <span className="detection-label">Technology detection</span>
                    <span className="detection-separator" aria-hidden="true">
                      /
                    </span>
                    <span className="detection-value">
                      {detectedPlan ? detectedPlan.name : 'Automatic'}
                    </span>
                  </div>
                  <span className="detection-detail">
                    {detectedPlan
                      ? detectedPlan.description
                      : 'Supports .NET, Node.js, Python, PHP, Java, Go, Rust, Docker and static sites'}
                  </span>
                </div>
              </div>
            </div>
          </DraggableSection>
        );

      case 'configuration':
        return (
          <DraggableSection
            key={id}
            {...commonProps}
            title="Build Configuration"
            description="SDK discovery, runtime target and deployment mode"
            icon={<SlidersIcon size={16} />}
          >
            <div className="form-grid">
              <div className="form-field">
                <label className="field-label" htmlFor="cfg-sdk">
                  .NET SDK (when needed)
                </label>
                <div className="input-group">
                  <select
                    id="cfg-sdk"
                    className="select-input"
                    value={selectedSdk}
                    onChange={(e) => setSelectedSdk(e.target.value)}
                    disabled={sdks.length === 0}
                  >
                    {sdks.length === 0 ? (
                      <option value="">No SDKs detected</option>
                    ) : (
                      sdks.map((sdk) => (
                        <option key={sdk.version} value={sdk.version}>
                          {sdk.version}
                        </option>
                      ))
                    )}
                  </select>
                  <button
                    type="button"
                    className="btn btn-secondary"
                    onClick={() => void detectSdks()}
                  >
                    <RefreshIcon size={14} />
                    <span>Refresh</span>
                  </button>
                </div>
              </div>

              <div className="form-field">
                <label className="field-label" htmlFor="cfg-dotnet">
                  dotnet executable
                </label>
                <div className="input-group">
                  <input
                    id="cfg-dotnet"
                    className="text-input text-input--mono"
                    type="text"
                    placeholder="Auto-detect from PATH"
                    value={dotnetPath}
                    onChange={(e) => setDotnetPath(e.target.value)}
                  />
                  <button
                    type="button"
                    className="btn btn-secondary"
                    onClick={() =>
                      setDialog({
                        title: 'dotnet executable path',
                        message:
                          'Enter the path to dotnet or dotnet.exe available on the build host, then click Refresh to detect installed .NET SDKs.',
                        tone: 'info',
                      })
                    }
                  >
                    <FolderOpenIcon size={14} />
                    <span>Browse</span>
                  </button>
                </div>
              </div>

              <div className="form-field">
                <label className="field-label" htmlFor="cfg-runtime">
                  Target runtime
                </label>
                <select
                  id="cfg-runtime"
                  className="select-input"
                  value={runtime}
                  onChange={(e) => setRuntime(e.target.value)}
                >
                  <option value="win-x64">win-x64 (64-bit Windows)</option>
                  <option value="win-x86">win-x86 (32-bit Windows)</option>
                  <option value="win-arm64">win-arm64 (ARM64 Windows)</option>
                </select>
              </div>

              <div className="form-field">
                <label className="field-label" htmlFor="cfg-config">
                  Configuration
                </label>
                <select
                  id="cfg-config"
                  className="select-input"
                  value={configuration}
                  onChange={(e) => setConfiguration(e.target.value)}
                >
                  <option value="Release">Release</option>
                  <option value="Debug">Debug</option>
                </select>
              </div>

              <div className="form-field form-field--span-2">
                <label className="field-label" htmlFor="cfg-deployment">
                  Deployment type
                </label>
                <select
                  id="cfg-deployment"
                  className="select-input"
                  value={deployment}
                  onChange={(e) => setDeployment(e.target.value)}
                >
                  <option value="self-contained">Self-contained — includes .NET runtime</option>
                  <option value="framework-dependent">Framework-dependent — smaller output</option>
                </select>
              </div>
            </div>
          </DraggableSection>
        );

      case 'options':
        return (
          <DraggableSection
            key={id}
            {...commonProps}
            title="Build Options"
            description="Bundling, optimization and installer settings"
            icon={<SettingsIcon size={16} />}
          >
            <div className="options-grid">
              <label className="option-row">
                <input
                  type="checkbox"
                  className="option-checkbox"
                  checked={singleFile}
                  onChange={(e) => setSingleFile(e.target.checked)}
                />
                <span className="option-text">
                  <span className="option-title">Single-file executable</span>
                  <span className="option-hint">
                    Bundle managed dependencies into one executable
                  </span>
                </span>
              </label>

              <label className={`option-row${!singleFile ? ' option-row--disabled' : ''}`}>
                <input
                  type="checkbox"
                  className="option-checkbox"
                  checked={compression}
                  onChange={(e) => setCompression(e.target.checked)}
                />
                <span className="option-text">
                  <span className="option-title">Compress single-file bundle</span>
                  <span className="option-hint">Reduce output size when single-file is enabled</span>
                </span>
              </label>

              <label className={`option-row${!singleFile ? ' option-row--disabled' : ''}`}>
                <input
                  type="checkbox"
                  className="option-checkbox"
                  checked={nativeBundle}
                  onChange={(e) => setNativeBundle(e.target.checked)}
                />
                <span className="option-text">
                  <span className="option-title">Bundle native libraries</span>
                  <span className="option-hint">Self-extract native binaries at launch</span>
                </span>
              </label>

              <label className="option-row">
                <input
                  type="checkbox"
                  className="option-checkbox"
                  checked={trim}
                  onChange={(e) => setTrim(e.target.checked)}
                />
                <span className="option-text">
                  <span className="option-title">Trim unused code</span>
                  <span className="option-hint">May break reflection or dynamic plugins</span>
                </span>
              </label>

              <label className="option-row">
                <input
                  type="checkbox"
                  className="option-checkbox"
                  checked={readyToRun}
                  onChange={(e) => setReadyToRun(e.target.checked)}
                />
                <span className="option-text">
                  <span className="option-title">ReadyToRun</span>
                  <span className="option-hint">Faster startup; may increase output size</span>
                </span>
              </label>

              <label className="option-row">
                <input
                  type="checkbox"
                  className="option-checkbox"
                  checked={makeInstaller}
                  onChange={(e) => setMakeInstaller(e.target.checked)}
                />
                <span className="option-text">
                  <span className="option-title">Generate Inno Setup installer</span>
                  <span className="option-hint">Runs automatically when ISCC.exe is available</span>
                </span>
              </label>

              <label className="option-row">
                <input
                  type="checkbox"
                  className="option-checkbox"
                  checked={cleanOutput}
                  onChange={(e) => setCleanOutput(e.target.checked)}
                />
                <span className="option-text">
                  <span className="option-title">Clear output folder before publishing</span>
                  <span className="option-hint">Removes stale artifacts from earlier runs</span>
                </span>
              </label>
            </div>
          </DraggableSection>
        );

      case 'output':
        return (
          <DraggableSection
            key={id}
            {...commonProps}
            title="Output"
            description="Destination folder and collected release artifacts"
            icon={<FolderIcon size={16} />}
          >
            <div className="form-grid">
              <div className="form-field form-field--span-2">
                <label className="field-label" htmlFor="out-folder">
                  Destination folder
                </label>
                <div className="input-group">
                  <input
                    id="out-folder"
                    className="text-input text-input--mono"
                    type="text"
                    value={outputFolder}
                    onChange={(e) => setOutputFolder(e.target.value)}
                    placeholder="RepoForge Builds"
                  />
                  <button
                    type="button"
                    className="btn btn-secondary"
                    onClick={() => {
                      setOutputFolder('RepoForge Builds');
                      setDialog({
                        title: 'Output destination',
                        message:
                          'Enter a destination folder name for build artifacts. When a build succeeds, use Download artifacts below to save the packaged .tar.gz archive.',
                        tone: 'info',
                      });
                    }}
                  >
                    <FolderOpenIcon size={14} />
                    <span>Browse</span>
                  </button>
                </div>
                <p className="field-helper">
                  All work runs in an isolated temporary clone; generated files are never committed
                  back to the source repository.
                </p>
              </div>
            </div>

            {completedBuild && (
              <div className="artifact-row">
                <div className="artifact-summary">
                  <CheckCircleIcon size={16} style={{ color: 'var(--success-text)' }} />
                  <span>
                    Collected artifacts in <strong>{completedBuild.outputLabel}</strong>
                  </span>
                  <span className="detection-separator" aria-hidden="true">
                    ·
                  </span>
                  <span className="artifact-meta">
                    {completedBuild.artifactCount} file(s) ·{' '}
                    {formatBytes(completedBuild.artifactSizeBytes)}
                  </span>
                </div>

                <a
                  className="btn btn-secondary"
                  href={`/api/builds/${completedBuild.id}/download`}
                >
                  <DownloadIcon size={15} />
                  <span>Download artifacts</span>
                </a>
              </div>
            )}
          </DraggableSection>
        );

      case 'activity':
        return (
          <DraggableSection
            key={id}
            {...commonProps}
            title="Build Activity"
            description="Progress, status and live pipeline output"
            icon={<TerminalIcon size={16} />}
            headerActions={
              <div className="activity-tools">
                <button
                  type="button"
                  className="btn btn-tertiary btn--sm"
                  disabled={logs.length === 0}
                  onClick={() => void handleCopyLog()}
                >
                  <CopyIcon size={13} />
                  <span>{copyFeedback ? 'Copied' : 'Copy log'}</span>
                </button>
                <button
                  type="button"
                  className="btn btn-tertiary btn--sm"
                  disabled={logs.length === 0}
                  onClick={() => setLogs([])}
                >
                  <TrashIcon size={13} />
                  <span>Clear</span>
                </button>
              </div>
            }
          >
            <div className="activity-status-bar">
              <div
                className={`activity-status-text${
                  buildState === 'succeeded'
                    ? ' activity-status-text--success'
                    : buildState === 'failed'
                      ? ' activity-status-text--error'
                      : buildState === 'idle'
                        ? ' activity-status-text--muted'
                        : ''
                }`}
              >
                {buildState === 'succeeded' && <CheckCircleIcon size={15} />}
                {buildState === 'failed' && <AlertCircleIcon size={15} />}
                {buildState === 'cancelled' && <AlertTriangleIcon size={15} />}
                <span>{statusText}</span>
              </div>

              {completedBuild && (
                <a
                  className="btn btn-tertiary btn--sm"
                  href={`/api/builds/${completedBuild.id}/download`}
                >
                  <DownloadIcon size={13} />
                  <span>Download archive</span>
                </a>
              )}
            </div>

            <div className="progress-track" role="progressbar" aria-busy={building}>
              {building ? (
                <div className="progress-fill progress-fill--indeterminate" />
              ) : (
                <div
                  className={`progress-fill${
                    buildState === 'succeeded'
                      ? ' progress-fill--success'
                      : buildState === 'failed'
                        ? ' progress-fill--error'
                        : ''
                  }`}
                  style={{
                    transform: `scaleX(${
                      buildState === 'succeeded' || buildState === 'failed' ? 1 : 0
                    })`,
                  }}
                />
              )}
            </div>

            <div className="log-console" ref={logContainerRef} aria-live="polite">
              {logs.length === 0 ? (
                <div className="log-empty">
                  Build output will stream here once a repository build starts.
                </div>
              ) : (
                logs.map((line) => (
                  <div
                    key={line.id}
                    className={`log-line${line.isError ? ' log-line--error' : ''}`}
                  >
                    <span className="log-ts">{line.timestamp}</span>
                    <span className="log-msg">
                      {line.isError ? 'ERROR: ' : ''}
                      {line.message}
                    </span>
                  </div>
                ))
              )}
            </div>
          </DraggableSection>
        );
    }
  };

  return (
    <div className="app-shell">
      <header className="topbar">
        <div className="topbar-inner">
          <div className="brand-lockup">
            <img className="brand-icon" src="/repoforge.svg" alt="RepoForge icon" />
            <h1 className="brand-name">RepoForge</h1>
          </div>

          <div className="topbar-actions">
            {isLayoutCustomized && (
              <button
                type="button"
                className="btn btn-tertiary"
                onClick={handleResetLayout}
                title="Restore default section order and expand all sections"
              >
                <RotateCcwIcon size={14} />
                <span className="btn-reset-label">Reset layout</span>
              </button>
            )}

            <button
              type="button"
              className="btn btn-destructive"
              disabled={!building}
              onClick={() => void handleCancel()}
            >
              <StopIcon size={12} />
              <span>Cancel</span>
            </button>

            <button
              type="button"
              className="btn btn-primary"
              disabled={building}
              onClick={() => void handleBuild()}
            >
              <PlayIcon size={13} />
              <span>{building ? 'Building…' : 'Build Project'}</span>
            </button>
          </div>
        </div>
      </header>

      <main className="workspace">
        <div className="workspace-intro">
          <p className="workspace-subtitle">
            Multi-language build workbench for cloning Git repositories and packaging release
            artifacts
          </p>
          <div className="workspace-meta">
            <span>Drag section headers to rearrange</span>
            <span aria-hidden="true">·</span>
            <span>Layout saved automatically</span>
          </div>
        </div>

        <div className="section-stack">{sectionOrder.map(renderSection)}</div>
      </main>

      {dialog && (
        <div
          className="dialog-backdrop"
          role="dialog"
          aria-modal="true"
          aria-labelledby="dialog-title"
          onClick={() => setDialog(null)}
        >
          <div className="dialog-box" onClick={(e) => e.stopPropagation()}>
            <div id="dialog-title" className="dialog-header">
              <span className={`dialog-icon--${dialog.tone}`}>
                {dialog.tone === 'success' && <CheckCircleIcon size={18} />}
                {dialog.tone === 'warning' && <AlertTriangleIcon size={18} />}
                {dialog.tone === 'error' && <AlertCircleIcon size={18} />}
                {dialog.tone === 'info' && <InfoIcon size={18} />}
              </span>
              <span>{dialog.title}</span>
            </div>
            <div className="dialog-body">{dialog.message}</div>
            <div className="dialog-footer">
              <button
                type="button"
                className="btn btn-primary"
                onClick={() => setDialog(null)}
              >
                OK
              </button>
            </div>
          </div>
        </div>
      )}
    </div>
  );
}
