import express from 'express';
import { spawn, type ChildProcess } from 'node:child_process';
import crypto from 'node:crypto';
import fs from 'node:fs';
import fsp from 'node:fs/promises';
import os from 'node:os';
import path from 'node:path';
import readline from 'node:readline';
import { fileURLToPath } from 'node:url';
import { detectBuildPlan, resolveDotnetProject, runBuildPlan } from './server/buildEngine.js';

const __filename = fileURLToPath(import.meta.url);
const __dirname = path.dirname(__filename);
const PORT = Number(process.env.PORT) || 3000;
const ARTIFACTS_ROOT = path.join(os.tmpdir(), 'repoforge-builds');

interface SdkInfo {
  version: string;
  path: string;
}

interface LogEvent {
  type: 'log' | 'status' | 'done' | 'error' | 'cancelled';
  message: string;
  isError?: boolean;
  timestamp: string;
  detectedPlan?: { kind: string; name: string; description: string };
  artifactCount?: number;
  artifactSizeBytes?: number;
  outputLabel?: string;
}

interface BuildJob {
  id: string;
  controller: AbortController;
  activeProcess: ChildProcess | null;
  status: 'running' | 'succeeded' | 'failed' | 'cancelled';
  outputDir: string;
  outputLabel: string;
  archivePath: string | null;
  events: LogEvent[];
  subscribers: Set<(ev: LogEvent) => void>;
}

interface BuildRequestBody {
  repository?: string;
  branch?: string;
  dotnetPath?: string;
  sdkVersion?: string;
  projectPath?: string;
  outputFolder?: string;
  runtime?: string;
  deployment?: string;
  configuration?: string;
  singleFile?: boolean;
  compression?: boolean;
  nativeBundle?: boolean;
  trim?: boolean;
  readyToRun?: boolean;
  cleanOutput?: boolean;
  makeInstaller?: boolean;
}

const buildJobs = new Map<string, BuildJob>();

function formatTimestamp(): string {
  const now = new Date();
  const hh = String(now.getHours()).padStart(2, '0');
  const mm = String(now.getMinutes()).padStart(2, '0');
  const ss = String(now.getSeconds()).padStart(2, '0');
  return `${hh}:${mm}:${ss}`;
}

function minimalEnv(): NodeJS.ProcessEnv {
  return {
    PATH: process.env.PATH ?? '/usr/local/bin:/usr/bin:/bin',
    HOME: os.tmpdir(),
    TMPDIR: os.tmpdir(),
    LANG: process.env.LANG ?? 'C.UTF-8',
    DOTNET_CLI_TELEMETRY_OPTOUT: '1',
    DOTNET_NOLOGO: '1',
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE: '1',
  };
}

function validateRepositoryUrl(raw: string): string {
  const trimmed = raw.trim();
  if (!trimmed || trimmed.startsWith('-') || /[\s\0]/.test(trimmed)) {
    throw new Error('Enter a valid HTTPS or SSH Git repository URL.');
  }

  // Allow scp-like SSH URLs such as git@github.com:owner/repo.git
  const scpSshPattern = /^[a-zA-Z0-9._-]+@[a-zA-Z0-9.-]+:[a-zA-Z0-9._\-/]+(?:\.git)?$/;
  if (scpSshPattern.test(trimmed)) {
    return trimmed;
  }

  let parsed: URL;
  try {
    parsed = new URL(trimmed);
  } catch {
    throw new Error('Enter a valid HTTPS or SSH Git repository URL.');
  }

  if (parsed.protocol !== 'https:' && parsed.protocol !== 'ssh:') {
    throw new Error('Enter a valid HTTPS or SSH Git repository URL.');
  }
  if (!parsed.hostname || parsed.pathname.length <= 1) {
    throw new Error('Enter a valid HTTPS or SSH Git repository URL.');
  }
  return trimmed;
}

function validateBranch(raw: string): string | null {
  const trimmed = raw.trim();
  if (!trimmed) return null;
  if (trimmed.startsWith('-') || trimmed.includes('..') || !/^[A-Za-z0-9._/\-]+$/.test(trimmed)) {
    throw new Error('Invalid branch or tag name.');
  }
  return trimmed;
}

function sanitizeOutputFolder(raw: string): { label: string; safeDir: string } {
  const cleaned = (raw || 'RepoForge Builds').trim().replace(/^"+|"+$/g, '');
  const base = path.basename(cleaned.replace(/\\/g, '/')) || 'RepoForge Builds';
  const safeSlug = base.replace(/[^a-zA-Z0-9._\- ]/g, '_').trim() || 'RepoForge_Builds';
  const resolved = path.resolve(ARTIFACTS_ROOT, safeSlug);
  if (!resolved.startsWith(path.resolve(ARTIFACTS_ROOT) + path.sep)) {
    throw new Error('Invalid output folder name.');
  }
  return { label: base, safeDir: resolved };
}

function resolveDotnetExecutable(raw: string): string {
  const value = (raw || '').trim().replace(/^"+|"+$/g, '');
  if (!value) return 'dotnet';
  if (/[\0\r\n]/.test(value)) {
    throw new Error('Invalid dotnet executable path.');
  }
  if (fs.existsSync(value)) {
    const stat = fs.statSync(value);
    if (stat.isFile()) {
      const base = path.basename(value).toLowerCase();
      if (base === 'dotnet' || base === 'dotnet.exe') {
        return path.resolve(value);
      }
    }
    if (stat.isDirectory()) {
      const winBin = path.join(value, 'dotnet.exe');
      const unixBin = path.join(value, 'dotnet');
      if (fs.existsSync(winBin)) return path.resolve(winBin);
      if (fs.existsSync(unixBin)) return path.resolve(unixBin);
    }
  }
  return 'dotnet';
}

function runCapture(
  executable: string,
  args: string[],
  cwd: string
): Promise<{ exitCode: number; stdout: string; stderr: string }> {
  return new Promise((resolve) => {
    let stdout = '';
    let stderr = '';
    let settled = false;

    const proc = spawn(executable, args, {
      cwd,
      shell: false,
      env: minimalEnv(),
      stdio: ['ignore', 'pipe', 'pipe'],
    });

    proc.stdout.on('data', (chunk: Buffer) => {
      stdout += chunk.toString('utf-8');
    });
    proc.stderr.on('data', (chunk: Buffer) => {
      stderr += chunk.toString('utf-8');
    });
    proc.on('error', (err) => {
      if (!settled) {
        settled = true;
        resolve({ exitCode: -1, stdout, stderr: err.message });
      }
    });
    proc.on('close', (code) => {
      if (!settled) {
        settled = true;
        resolve({ exitCode: code ?? -1, stdout, stderr });
      }
    });
  });
}

function emitJobEvent(job: BuildJob, ev: Omit<LogEvent, 'timestamp'>): void {
  const fullEvent: LogEvent = { ...ev, timestamp: formatTimestamp() };
  job.events.push(fullEvent);
  if (job.events.length > 1500) {
    job.events.shift();
  }
  for (const subscriber of job.subscribers) {
    subscriber(fullEvent);
  }
}

function quoteForLog(value: string): string {
  return value.includes(' ') ? `"${value}"` : value;
}

async function computeDirectoryStats(dir: string): Promise<{ count: number; bytes: number }> {
  let count = 0;
  let bytes = 0;
  if (!fs.existsSync(dir)) return { count, bytes };

  async function walk(current: string): Promise<void> {
    const entries = await fsp.readdir(current, { withFileTypes: true });
    for (const entry of entries) {
      const fullPath = path.join(current, entry.name);
      if (entry.isFile()) {
        const st = await fsp.stat(fullPath);
        count += 1;
        bytes += st.size;
      } else if (entry.isDirectory()) {
        await walk(fullPath);
      }
    }
  }

  await walk(dir);
  return { count, bytes };
}

async function createArtifactArchive(outputDir: string, jobId: string): Promise<string | null> {
  const stats = await computeDirectoryStats(outputDir);
  if (stats.count === 0) return null;

  const archivePath = path.join(ARTIFACTS_ROOT, `repoforge-${jobId}.tar.gz`);
  const result = await runCapture('tar', ['-czf', archivePath, '-C', outputDir, '.'], ARTIFACTS_ROOT);
  if (result.exitCode === 0 && fs.existsSync(archivePath)) {
    return archivePath;
  }
  return null;
}

async function cleanupWorkspace(workspace: string, job: BuildJob): Promise<void> {
  if (!fs.existsSync(workspace)) return;
  for (let attempt = 1; attempt <= 5; attempt++) {
    try {
      await fsp.rm(workspace, { recursive: true, force: true });
      emitJobEvent(job, { type: 'log', message: 'Temporary workspace cleaned.' });
      return;
    } catch {
      await new Promise((r) => setTimeout(r, Math.min(250 * attempt, 1200)));
    }
  }
  emitJobEvent(job, {
    type: 'log',
    isError: true,
    message: `Temporary workspace could not be removed cleanly: ${workspace}`,
  });
}

async function runCheckedForJob(
  job: BuildJob,
  executable: string,
  args: string[],
  workingDirectory: string,
  signal: AbortSignal
): Promise<void> {
  if (signal.aborted) {
    throw new DOMException('Aborted', 'AbortError');
  }

  emitJobEvent(job, {
    type: 'log',
    message: `> ${executable} ${args.map(quoteForLog).join(' ')}`,
  });

  await new Promise<void>((resolve, reject) => {
    const proc = spawn(executable, args, {
      cwd: workingDirectory,
      shell: false,
      env: minimalEnv(),
      stdio: ['ignore', 'pipe', 'pipe'],
    });
    job.activeProcess = proc;

    const onAbort = () => {
      try {
        proc.kill('SIGTERM');
      } catch {
        // Ignore kill failures on already-exited processes.
      }
    };
    signal.addEventListener('abort', onAbort, { once: true });

    const outRl = readline.createInterface({ input: proc.stdout });
    const errRl = readline.createInterface({ input: proc.stderr });

    outRl.on('line', (line) => {
      emitJobEvent(job, { type: 'log', message: line });
    });
    errRl.on('line', (line) => {
      emitJobEvent(job, { type: 'log', isError: true, message: line });
    });

    proc.on('error', (err: NodeJS.ErrnoException) => {
      signal.removeEventListener('abort', onAbort);
      outRl.close();
      errRl.close();
      if (job.activeProcess === proc) job.activeProcess = null;

      if (err.code === 'ENOENT') {
        const guidance =
          executable === 'npm'
            ? ' Install Node.js (which includes npm), then restart RepoForge so it receives the updated PATH.'
            : '';
        reject(
          new Error(
            `Required build tool '${executable}' was not found. Check that it is installed and available on PATH.${guidance}`
          )
        );
      } else {
        reject(new Error(`Could not start process '${executable}': ${err.message}`));
      }
    });

    proc.on('close', (code) => {
      signal.removeEventListener('abort', onAbort);
      outRl.close();
      errRl.close();
      if (job.activeProcess === proc) job.activeProcess = null;

      if (signal.aborted) {
        reject(new DOMException('Aborted', 'AbortError'));
        return;
      }

      if (code !== 0) {
        const detail =
          executable === 'npm'
            ? ' Ensure Node.js and npm are installed and available on PATH.'
            : '';
        reject(
          new Error(
            `${path.basename(executable)} exited with code ${code}. See the build log above.${detail}`
          )
        );
        return;
      }
      resolve();
    });
  });
}

async function detectSdks(dotnetPathInput: string): Promise<{
  executable: string;
  sdks: SdkInfo[];
  error?: string;
}> {
  const exe = resolveDotnetExecutable(dotnetPathInput);
  const result = await runCapture(exe, ['--list-sdks'], process.cwd());
  if (result.exitCode !== 0) {
    return {
      executable: exe,
      sdks: [],
      error: result.stderr.trim() || `Could not run '${exe} --list-sdks'.`,
    };
  }

  const sdks: SdkInfo[] = [];
  for (const line of result.stdout.split(/\r?\n/)) {
    const open = line.indexOf('[');
    const close = line.indexOf(']');
    if (open < 0 || close <= open) continue;
    const version = line.slice(0, open).trim();
    const sdkPath = line.slice(open + 1, close).trim();
    if (version && sdkPath) {
      sdks.push({ version, path: sdkPath });
    }
  }
  sdks.sort((a, b) => b.version.localeCompare(a.version, undefined, { numeric: true }));
  return { executable: exe, sdks };
}

async function executeBuild(job: BuildJob, body: BuildRequestBody): Promise<void> {
  const workspace = path.join(os.tmpdir(), 'repoforge-work', job.id);
  const source = path.join(workspace, 'source');
  const signal = job.controller.signal;
  const runChecked = (exe: string, args: string[], cwd: string, sig: AbortSignal) =>
    runCheckedForJob(job, exe, args, cwd, sig);
  const log = (message: string) => emitJobEvent(job, { type: 'log', message });
  const logError = (message: string) => emitJobEvent(job, { type: 'log', isError: true, message });

  try {
    const repository = validateRepositoryUrl(body.repository ?? '');
    const branch = validateBranch(body.branch ?? '');
    const outputInfo = sanitizeOutputFolder(body.outputFolder ?? 'RepoForge Builds');
    job.outputDir = outputInfo.safeDir;
    job.outputLabel = outputInfo.label;

    await fsp.mkdir(workspace, { recursive: true });
    await fsp.mkdir(ARTIFACTS_ROOT, { recursive: true });

    log('');
    log('========== REPOFORGE BUILD STARTED ==========');
    log(`Temporary workspace: ${workspace}`);

    const gitArgs = ['clone', '--depth', '1'];
    if (branch) {
      gitArgs.push('--branch', branch);
    }
    gitArgs.push(repository, source);
    await runChecked('git', gitArgs, workspace, signal);

    const plan = detectBuildPlan(source);
    log(`Detected build type: ${plan.name}`);
    log(plan.description);
    emitJobEvent(job, {
      type: 'status',
      message: `Detected ${plan.name}`,
      detectedPlan: { kind: plan.kind, name: plan.name, description: plan.description },
    });

    if (body.cleanOutput !== false && fs.existsSync(job.outputDir)) {
      log('Cleaning previous output folder...');
      await fsp.rm(job.outputDir, { recursive: true, force: true });
    }
    await fsp.mkdir(job.outputDir, { recursive: true });

    if (plan.kind === 'DotNet') {
      const sdkDetection = await detectSdks(body.dotnetPath ?? '');
      if (sdkDetection.sdks.length === 0) {
        throw new Error(
          'This repository requires .NET, but no .NET SDK was detected. Install an SDK, refresh the SDK list, and retry.'
        );
      }

      const selectedVersion =
        body.sdkVersion && sdkDetection.sdks.some((s) => s.version === body.sdkVersion)
          ? body.sdkVersion
          : sdkDetection.sdks[0].version;

      const target = resolveDotnetProject(source, body.projectPath ?? '');
      const globalJson = JSON.stringify(
        {
          sdk: {
            version: selectedVersion,
            rollForward: 'disable',
            allowPrerelease: selectedVersion.includes('-'),
          },
        },
        null,
        2
      );
      await fsp.writeFile(path.join(source, 'global.json'), globalJson, 'utf-8');
      log(`Pinned SDK ${selectedVersion} for this isolated clone.`);

      const allowedRuntimes = new Set(['win-x64', 'win-x86', 'win-arm64']);
      const runtime = body.runtime && allowedRuntimes.has(body.runtime) ? body.runtime : 'win-x64';
      const configuration = body.configuration === 'Debug' ? 'Debug' : 'Release';
      const selfContained = body.deployment !== 'framework-dependent';
      const singleFile = Boolean(body.singleFile);

      const args = [
        'publish',
        target,
        '-c',
        configuration,
        '-r',
        runtime,
        '-o',
        job.outputDir,
        '--self-contained',
        selfContained ? 'true' : 'false',
        `-p:PublishSingleFile=${singleFile}`,
        `-p:EnableCompressionInSingleFile=${singleFile && Boolean(body.compression)}`,
        `-p:IncludeNativeLibrariesForSelfExtract=${singleFile && Boolean(body.nativeBundle)}`,
        `-p:PublishTrimmed=${Boolean(body.trim)}`,
        `-p:PublishReadyToRun=${Boolean(body.readyToRun)}`,
        '-p:DebugType=None',
        '-p:DebugSymbols=false',
      ];

      log(`Publishing ${path.relative(source, target)}`);
      log(`Runtime: ${runtime} | ${selfContained ? 'Self-contained' : 'Framework-dependent'}`);
      await runChecked(sdkDetection.executable, args, source, signal);

      if (body.makeInstaller) {
        logError(
          'Installer option requested, but Inno Setup 6 (ISCC.exe) is only available on Windows hosts.'
        );
      }
    } else {
      log(`Running ${plan.name} build pipeline...`);
      await runBuildPlan(plan, source, job.outputDir, runChecked, log, signal);
      if (body.makeInstaller) {
        log(
          'Installer generation is currently available for .NET Windows executable builds only; skipped for this artifact type.'
        );
      }
    }

    const stats = await computeDirectoryStats(job.outputDir);
    job.archivePath = await createArtifactArchive(job.outputDir, job.id);
    job.status = 'succeeded';

    log('BUILD SUCCEEDED');
    log(`Build artifacts: ${job.outputLabel} (${stats.count} file(s))`);
    emitJobEvent(job, {
      type: 'done',
      message: 'Build completed successfully.',
      artifactCount: stats.count,
      artifactSizeBytes: stats.bytes,
      outputLabel: job.outputLabel,
    });
  } catch (err) {
    if (signal.aborted || (err instanceof Error && err.name === 'AbortError')) {
      job.status = 'cancelled';
      log('Build cancelled by user.');
      emitJobEvent(job, { type: 'cancelled', message: 'Build cancelled.' });
    } else {
      job.status = 'failed';
      const message = err instanceof Error ? err.message : String(err);
      logError(message);
      emitJobEvent(job, {
        type: 'error',
        isError: true,
        message,
      });
    }
  } finally {
    await cleanupWorkspace(workspace, job);
    // Clean up old finished jobs after keeping the most recent 10 in memory.
    if (buildJobs.size > 10) {
      for (const [oldId, oldJob] of buildJobs) {
        if (buildJobs.size <= 10) break;
        if (oldId !== job.id && oldJob.status !== 'running') {
          buildJobs.delete(oldId);
          if (oldJob.archivePath && fs.existsSync(oldJob.archivePath)) {
            void fsp.rm(oldJob.archivePath, { force: true }).catch(() => {});
          }
        }
      }
    }
  }
}

async function startServer(): Promise<void> {
  const app = express();
  app.use(express.json({ limit: '64kb' }));

  app.get('/api/sdks', async (req, res) => {
    try {
      const dotnetPath = typeof req.query.dotnetPath === 'string' ? req.query.dotnetPath : '';
      const result = await detectSdks(dotnetPath);
      res.json(result);
    } catch (err) {
      res.status(400).json({
        executable: 'dotnet',
        sdks: [],
        error: err instanceof Error ? err.message : 'SDK detection failed.',
      });
    }
  });

  app.post('/api/builds', (req, res) => {
    const body = (req.body ?? {}) as BuildRequestBody;
    try {
      validateRepositoryUrl(body.repository ?? '');
      validateBranch(body.branch ?? '');
      sanitizeOutputFolder(body.outputFolder ?? 'RepoForge Builds');
    } catch (err) {
      res.status(400).json({ error: err instanceof Error ? err.message : 'Invalid build request.' });
      return;
    }

    const id = crypto.randomBytes(12).toString('hex');
    const job: BuildJob = {
      id,
      controller: new AbortController(),
      activeProcess: null,
      status: 'running',
      outputDir: '',
      outputLabel: (body.outputFolder ?? 'RepoForge Builds').trim() || 'RepoForge Builds',
      archivePath: null,
      events: [],
      subscribers: new Set(),
    };
    buildJobs.set(id, job);

    void executeBuild(job, body);
    res.status(202).json({ id });
  });

  app.get('/api/builds/:id/events', (req, res) => {
    const job = buildJobs.get(req.params.id);
    if (!job) {
      res.status(404).json({ error: 'Build job not found.' });
      return;
    }

    res.setHeader('Content-Type', 'text/event-stream');
    res.setHeader('Cache-Control', 'no-cache, no-transform');
    res.setHeader('Connection', 'keep-alive');
    res.flushHeaders();

    for (const ev of job.events) {
      res.write(`data: ${JSON.stringify(ev)}\n\n`);
    }

    if (job.status !== 'running') {
      res.end();
      return;
    }

    const listener = (ev: LogEvent) => {
      res.write(`data: ${JSON.stringify(ev)}\n\n`);
      if (ev.type === 'done' || ev.type === 'error' || ev.type === 'cancelled') {
        res.end();
      }
    };

    job.subscribers.add(listener);
    req.on('close', () => {
      job.subscribers.delete(listener);
    });
  });

  app.post('/api/builds/:id/cancel', (req, res) => {
    const job = buildJobs.get(req.params.id);
    if (!job) {
      res.status(404).json({ error: 'Build job not found.' });
      return;
    }
    if (job.status === 'running') {
      job.controller.abort();
      try {
        job.activeProcess?.kill('SIGTERM');
      } catch {
        // Ignore kill failures on already-exited processes.
      }
    }
    res.json({ cancelled: true });
  });

  app.get('/api/builds/:id/download', (req, res) => {
    const job = buildJobs.get(req.params.id);
    if (!job || !job.archivePath || !fs.existsSync(job.archivePath)) {
      res.status(404).json({ error: 'No downloadable artifact archive is available for this build.' });
      return;
    }

    const safeFileName = `${job.outputLabel.replace(/[^a-zA-Z0-9._-]/g, '_') || 'repoforge-artifacts'}.tar.gz`;
    res.download(job.archivePath, safeFileName);
  });

  if (process.env.NODE_ENV !== 'production') {
    const { createServer: createViteServer } = await import('vite');
    const vite = await createViteServer({
      server: { middlewareMode: true },
      appType: 'spa',
    });
    app.use(vite.middlewares);
  } else {
    const distDir = path.resolve(__dirname, '..', 'dist');
    app.use(express.static(distDir));
    app.get('*', (_req, res) => {
      res.sendFile(path.join(distDir, 'index.html'));
    });
  }

  app.listen(PORT, '0.0.0.0', () => {
    console.log(`RepoForge listening on http://0.0.0.0:${PORT}`);
  });
}

startServer().catch((err) => {
  console.error('Failed to start RepoForge server:', err);
  process.exit(1);
});
