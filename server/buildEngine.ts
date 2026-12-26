import fs from 'node:fs';
import fsp from 'node:fs/promises';
import path from 'node:path';

export type BuildKind =
  | 'DotNet'
  | 'Node'
  | 'Python'
  | 'Php'
  | 'JavaMaven'
  | 'JavaGradle'
  | 'Go'
  | 'Rust'
  | 'Docker'
  | 'StaticSite'
  | 'Subdirectory'
  | 'Monorepo'
  | 'Unsupported';

export interface BuildPlan {
  kind: BuildKind;
  name: string;
  description: string;
  entryFile?: string;
  components?: string[];
}

export type CommandRunner = (
  executable: string,
  args: string[],
  workingDirectory: string,
  signal: AbortSignal
) => Promise<void>;

export type LoggerFn = (message: string) => void;

export const EXCLUDED_DIRECTORIES = new Set([
  '.git',
  'node_modules',
  '.venv',
  'venv',
  '__pycache__',
  'bin',
  'obj',
  '.idea',
  '.vs',
  'target',
  'build',
  'dist',
]);

function safeName(value: string): string {
  const cleaned = value
    .toLowerCase()
    .replace(/[^a-z0-9_-]/g, '-')
    .replace(/^[-.]+|[-.]+$/g, '');
  return cleaned.length === 0 ? 'application' : cleaned;
}

function findFilesByExt(root: string, extensions: string[], results: string[] = []): string[] {
  let entries: fs.Dirent[];
  try {
    entries = fs.readdirSync(root, { withFileTypes: true });
  } catch {
    return results;
  }

  for (const entry of entries) {
    const fullPath = path.join(root, entry.name);
    if (entry.isDirectory()) {
      if (!EXCLUDED_DIRECTORIES.has(entry.name.toLowerCase())) {
        findFilesByExt(fullPath, extensions, results);
      }
    } else if (entry.isFile()) {
      const lower = entry.name.toLowerCase();
      if (extensions.some((ext) => lower.endsWith(ext))) {
        results.push(fullPath);
      }
    }
  }
  return results;
}

export function detectRoot(root: string): BuildPlan {
  const topEntries = fs.readdirSync(root, { withFileTypes: true });
  const files = new Map<string, string>();
  for (const entry of topEntries) {
    if (entry.isFile()) {
      files.set(entry.name.toLowerCase(), entry.name);
    }
  }

  const dotnetMatches = findFilesByExt(root, ['.sln', '.slnx', '.csproj', '.fsproj', '.vbproj']);
  if (dotnetMatches.length > 0) {
    return {
      kind: 'DotNet',
      name: '.NET',
      description: 'Existing .NET solution or project',
      entryFile: path.relative(root, dotnetMatches[0]),
    };
  }

  if (files.has('dockerfile')) {
    return {
      kind: 'Docker',
      name: 'Docker',
      description: 'Container image from Dockerfile',
      entryFile: files.get('dockerfile'),
    };
  }

  if (files.has('package.json')) {
    const packagePath = path.join(root, files.get('package.json')!);
    let projectName = 'Node application';
    try {
      const parsed = JSON.parse(fs.readFileSync(packagePath, 'utf-8')) as { name?: unknown };
      if (typeof parsed.name === 'string' && parsed.name.trim().length > 0) {
        projectName = parsed.name.trim();
      }
    } catch {
      // Keep default label if package.json cannot be parsed.
    }
    return {
      kind: 'Node',
      name: 'Node.js',
      description: `Node.js project: ${projectName}`,
      entryFile: 'package.json',
    };
  }

  if (files.has('pyproject.toml') || files.has('requirements.txt') || files.has('pipfile')) {
    return {
      kind: 'Python',
      name: 'Python',
      description: 'Python application or package',
      entryFile: files.has('pyproject.toml') ? 'pyproject.toml' : files.get('requirements.txt') ?? 'Pipfile',
    };
  }

  if (files.has('composer.json')) {
    return {
      kind: 'Php',
      name: 'PHP',
      description: 'Composer-managed PHP application',
      entryFile: 'composer.json',
    };
  }

  if (files.has('pom.xml')) {
    return {
      kind: 'JavaMaven',
      name: 'Java / Maven',
      description: 'Maven project',
      entryFile: 'pom.xml',
    };
  }

  if (files.has('build.gradle') || files.has('build.gradle.kts')) {
    return {
      kind: 'JavaGradle',
      name: 'Java / Gradle',
      description: 'Gradle project',
      entryFile: files.has('build.gradle.kts') ? 'build.gradle.kts' : 'build.gradle',
    };
  }

  if (files.has('go.mod')) {
    return {
      kind: 'Go',
      name: 'Go',
      description: 'Go module',
      entryFile: 'go.mod',
    };
  }

  if (files.has('cargo.toml')) {
    return {
      kind: 'Rust',
      name: 'Rust',
      description: 'Cargo project',
      entryFile: 'Cargo.toml',
    };
  }

  if (files.has('index.html')) {
    return {
      kind: 'StaticSite',
      name: 'Static website',
      description: 'Static HTML/CSS/JavaScript website',
      entryFile: 'index.html',
    };
  }

  return {
    kind: 'Unsupported',
    name: 'Unknown',
    description: 'No supported project manifest or build entry point was detected.',
  };
}

export function detectBuildPlan(root: string): BuildPlan {
  const rootPlan = detectRoot(root);
  if (rootPlan.kind !== 'Unsupported') {
    return rootPlan;
  }

  const subDirs = fs
    .readdirSync(root, { withFileTypes: true })
    .filter((entry) => entry.isDirectory() && !EXCLUDED_DIRECTORIES.has(entry.name.toLowerCase()))
    .map((entry) => {
      const fullPath = path.join(root, entry.name);
      return { fullPath, relPath: entry.name, plan: detectRoot(fullPath) };
    })
    .filter((item) => item.plan.kind !== 'Unsupported');

  if (subDirs.length === 1) {
    return {
      kind: 'Subdirectory',
      name: subDirs[0].plan.name,
      description: `Detected a buildable project in ${subDirs[0].relPath}`,
      entryFile: subDirs[0].relPath,
    };
  }

  if (subDirs.length > 1) {
    return {
      kind: 'Monorepo',
      name: 'Multi-project repository',
      description: `Detected ${subDirs.length} buildable components. Each component will be built separately.`,
      components: subDirs.map((x) => x.relPath),
    };
  }

  return rootPlan;
}

export async function copyDirectory(
  source: string,
  destination: string,
  excludeDependencies: boolean
): Promise<void> {
  await fsp.mkdir(destination, { recursive: true });
  const entries = await fsp.readdir(source, { withFileTypes: true });
  for (const entry of entries) {
    const srcPath = path.join(source, entry.name);
    const dstPath = path.join(destination, entry.name);
    if (entry.isFile()) {
      await fsp.copyFile(srcPath, dstPath);
    } else if (entry.isDirectory()) {
      const lower = entry.name.toLowerCase();
      if (EXCLUDED_DIRECTORIES.has(lower) || (excludeDependencies && lower === 'vendor')) {
        continue;
      }
      await copyDirectory(srcPath, dstPath, excludeDependencies);
    }
  }
}

async function copyMatching(
  source: string,
  output: string,
  extension: string,
  folders: string[]
): Promise<void> {
  const matches: string[] = [];
  for (const folder of folders) {
    const dir = path.join(source, folder);
    if (fs.existsSync(dir)) {
      findFilesByExt(dir, [extension], matches);
    }
  }
  if (matches.length === 0) {
    throw new Error(`Build completed, but no matching output artifact was found (*${extension}).`);
  }
  await fsp.mkdir(output, { recursive: true });
  for (const file of matches) {
    await fsp.copyFile(file, path.join(output, path.basename(file)));
  }
}

async function buildNode(
  source: string,
  output: string,
  run: CommandRunner,
  log: LoggerFn,
  signal: AbortSignal
): Promise<void> {
  await run('node', ['--version'], source, signal);

  const packageRaw = await fsp.readFile(path.join(source, 'package.json'), 'utf-8');
  const pkg = JSON.parse(packageRaw) as {
    scripts?: Record<string, string>;
    packageManager?: string;
  };
  const hasBuild = Boolean(pkg.scripts && typeof pkg.scripts.build === 'string');
  const hasLock =
    fs.existsSync(path.join(source, 'package-lock.json')) ||
    fs.existsSync(path.join(source, 'npm-shrinkwrap.json'));
  const packageManager = typeof pkg.packageManager === 'string' ? pkg.packageManager : '';

  if (
    packageManager.toLowerCase().startsWith('pnpm') ||
    fs.existsSync(path.join(source, 'pnpm-lock.yaml'))
  ) {
    log('Note: AI Studio runs npm; falling back from pnpm to npm install.');
    await run('npm', ['--version'], source, signal);
    await run('npm', ['install'], source, signal);
    if (hasBuild) await run('npm', ['run', 'build'], source, signal);
  } else if (
    packageManager.toLowerCase().startsWith('yarn') ||
    fs.existsSync(path.join(source, 'yarn.lock'))
  ) {
    log('Note: AI Studio runs npm; falling back from yarn to npm install.');
    await run('npm', ['--version'], source, signal);
    await run('npm', ['install'], source, signal);
    if (hasBuild) await run('npm', ['run', 'build'], source, signal);
  } else if (
    packageManager.toLowerCase().startsWith('bun') ||
    fs.existsSync(path.join(source, 'bun.lockb')) ||
    fs.existsSync(path.join(source, 'bun.lock'))
  ) {
    log('Note: AI Studio runs npm; falling back from bun to npm install.');
    await run('npm', ['--version'], source, signal);
    await run('npm', ['install'], source, signal);
    if (hasBuild) await run('npm', ['run', 'build'], source, signal);
  } else {
    await run('npm', ['--version'], source, signal);
    await run('npm', hasLock ? ['ci'] : ['install'], source, signal);
    if (hasBuild) await run('npm', ['run', 'build'], source, signal);
  }

  const buildDir = ['dist', 'build', 'out']
    .map((dir) => path.join(source, dir))
    .find((dir) => fs.existsSync(dir) && fs.statSync(dir).isDirectory());

  if (buildDir) {
    await copyDirectory(buildDir, output, true);
    log(`Frontend build output copied from ${path.basename(buildDir)}.`);
  } else {
    await copyDirectory(source, output, true);
    log(
      hasBuild
        ? 'Build script completed; no conventional output folder found. Packaged project files.'
        : 'No build script found. Packaged Node.js project for deployment.'
    );
  }
}

async function buildPython(
  source: string,
  output: string,
  run: CommandRunner,
  log: LoggerFn,
  signal: AbortSignal
): Promise<void> {
  const pythonBin = process.platform === 'win32' ? 'python' : 'python3';
  if (fs.existsSync(path.join(source, 'requirements.txt'))) {
    await run(
      pythonBin,
      ['-m', 'pip', 'install', '-r', 'requirements.txt', '--target', path.join(output, 'python-dependencies')],
      source,
      signal
    );
  }
  if (fs.existsSync(path.join(source, 'pyproject.toml'))) {
    try {
      await run(pythonBin, ['-m', 'build', '--outdir', path.join(output, 'dist')], source, signal);
    } catch (err) {
      log(`Python wheel build unavailable or failed: ${err instanceof Error ? err.message : String(err)}`);
    }
  }
  await copyDirectory(source, path.join(output, 'source'), true);
}

async function buildPhp(
  source: string,
  output: string,
  run: CommandRunner,
  signal: AbortSignal
): Promise<void> {
  if (fs.existsSync(path.join(source, 'composer.lock'))) {
    await run(
      'composer',
      ['install', '--no-dev', '--prefer-dist', '--no-interaction', '--optimize-autoloader'],
      source,
      signal
    );
  }
  await copyDirectory(source, output, false);
}

export async function runBuildPlan(
  plan: BuildPlan,
  source: string,
  output: string,
  run: CommandRunner,
  log: LoggerFn,
  signal: AbortSignal
): Promise<void> {
  if (signal.aborted) {
    throw new DOMException('Aborted', 'AbortError');
  }

  switch (plan.kind) {
    case 'Subdirectory': {
      if (!plan.entryFile) throw new Error('Missing component directory.');
      const componentRoot = path.join(source, plan.entryFile);
      await runBuildPlan(detectRoot(componentRoot), componentRoot, output, run, log, signal);
      break;
    }
    case 'Monorepo': {
      for (const component of plan.components ?? []) {
        if (signal.aborted) throw new DOMException('Aborted', 'AbortError');
        const componentRootPath = path.join(source, component);
        const componentOutput = path.join(output, safeName(path.basename(component)));
        await fsp.mkdir(componentOutput, { recursive: true });
        const componentPlan = detectRoot(componentRootPath);
        log(`Building component ${component}: ${componentPlan.name}`);
        await runBuildPlan(componentPlan, componentRootPath, componentOutput, run, log, signal);
      }
      break;
    }
    case 'Node':
      await buildNode(source, output, run, log, signal);
      break;
    case 'Python':
      await buildPython(source, output, run, log, signal);
      break;
    case 'Php':
      await buildPhp(source, output, run, signal);
      break;
    case 'JavaMaven':
      await run('mvn', ['-B', '-DskipTests', 'package'], source, signal);
      await copyMatching(source, output, '.jar', ['target']);
      break;
    case 'JavaGradle': {
      const hasUnixWrapper = fs.existsSync(path.join(source, 'gradlew'));
      if (hasUnixWrapper) {
        await run('sh', ['./gradlew', '--no-daemon', 'build', '-x', 'test'], source, signal);
      } else {
        await run('gradle', ['--no-daemon', 'build', '-x', 'test'], source, signal);
      }
      await copyMatching(source, output, '.jar', ['build']);
      break;
    }
    case 'Go': {
      const goName = `${safeName(path.basename(source))}.exe`;
      await run('go', ['build', '-o', path.join(output, goName), '.'], source, signal);
      break;
    }
    case 'Rust': {
      await run('cargo', ['build', '--release'], source, signal);
      const releaseDir = path.join(source, 'target', 'release');
      if (!fs.existsSync(releaseDir)) {
        throw new Error('Cargo completed but its release output directory was not found.');
      }
      await copyDirectory(releaseDir, output, false);
      break;
    }
    case 'Docker': {
      const repoName = safeName(path.basename(source));
      const image = `repoforge/${repoName}:latest`;
      await run('docker', ['build', '-t', image, '.'], source, signal);
      await run('docker', ['save', '-o', path.join(output, `${repoName}.tar`), image], source, signal);
      break;
    }
    case 'StaticSite':
      await copyDirectory(source, output, true);
      log('Static site copied as a deployable web root. No bundler was detected.');
      break;
    default:
      throw new Error(
        'RepoForge could not identify a supported build system. Add a recognized project manifest (for example package.json, pyproject.toml, pom.xml, go.mod, Cargo.toml or Dockerfile), or choose a manual build profile in a future version.'
      );
  }

  if (plan.kind === 'Node' || plan.kind === 'Python' || plan.kind === 'Php') {
    log('Application source and generated build artifacts were packaged. This is not a standalone Windows executable.');
  }
}

export function resolveDotnetProject(source: string, manualPath: string): string {
  const trimmed = manualPath.trim().replace(/^"+|"+$/g, '');
  const normalizedSource = path.resolve(source);

  if (trimmed.length > 0) {
    const candidate = path.isAbsolute(trimmed)
      ? path.resolve(trimmed)
      : path.resolve(normalizedSource, trimmed);

    if (!candidate.startsWith(normalizedSource + path.sep)) {
      throw new Error('The project path must be inside the cloned repository. Enter a repository-relative path.');
    }
    if (!fs.existsSync(candidate) || !fs.statSync(candidate).isFile()) {
      throw new Error(`The selected project or solution was not found in the cloned repository: ${trimmed}`);
    }
    return candidate;
  }

  const solutions = findFilesByExt(normalizedSource, ['.sln', '.slnx']);
  if (solutions.length === 1) return solutions[0];
  if (solutions.length > 1) {
    throw new Error('Multiple solutions were found. Enter the desired solution path relative to the repository root.');
  }

  const projects = findFilesByExt(normalizedSource, ['.csproj', '.fsproj', '.vbproj']);
  if (projects.length === 1) return projects[0];
  if (projects.length === 0) {
    throw new Error('No .sln, .slnx, .csproj, .fsproj or .vbproj file was found.');
  }
  throw new Error('Multiple projects were found and no solution identifies the entry point. Enter the desired project path relative to the repository root.');
}
