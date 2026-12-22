#!/usr/bin/env node
// 从官方/指定渠道拉取并校验 Dalamud dev 编译期程序集，缓存至 artifacts/dalamud-dev/。
// 国服（默认）：Dalamud-DailyRoutines/Dalamud GitHub Releases（latest.7z + hashes.json）
// 国际服：goatcorp/dalamud-distrib（latest.zip + version）
import { spawnSync } from 'node:child_process'
import { createHash } from 'node:crypto'
import {
  cpSync,
  existsSync,
  mkdirSync,
  mkdtempSync,
  readdirSync,
  readFileSync,
  renameSync,
  rmSync,
  statSync,
  writeFileSync,
} from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, extname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const REPO_ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '..')
const DEFAULT_DIR = join(REPO_ROOT, 'artifacts', 'dalamud-dev')
const META_FILE = '.dalamud-source.json'

const REQUIRED_DLLS = [
  'Dalamud.dll',
  'FFXIVClientStructs.dll',
  'InteropGenerator.Runtime.dll',
  'Lumina.dll',
  'Lumina.Excel.dll',
  'Dalamud.Bindings.ImGui.dll',
  'Dalamud.Bindings.ImPlot.dll',
  'Newtonsoft.Json.dll',
  'Serilog.dll',
  'Serilog.Sinks.Async.dll',
  'Serilog.Sinks.File.dll',
  'TerraFX.Interop.Windows.dll',
]

function printHelp() {
  console.log(`Usage: node tools/setup-dalamud-dev.mjs [options]

Options:
  --region <cn|global>  Source region (default: cn)
                        cn     -> Dalamud-DailyRoutines/Dalamud (latest.7z + hashes.json)
                        global -> goatcorp/dalamud-distrib (latest.zip + version)
  --dir <path>          Target directory (default: artifacts/dalamud-dev)
  --tag <tag>           CN release tag (default: latest)
  --ref <branch|sha>    Global distrib branch or commit SHA (default: main)
  --url <url>           Direct archive URL override (or env AEASSIST_DALAMUD_ARCHIVE_URL)
  --force               Force re-download even if cache matches
  --check               Exit 0 if required DLLs already exist in --dir, else exit 1
  -h, --help            Show this help message`)
}

function parseArgs(argv) {
  const opts = {
    region: 'cn',
    dir: DEFAULT_DIR,
    tag: 'latest',
    ref: 'main',
    url: process.env.AEASSIST_DALAMUD_ARCHIVE_URL?.trim() || '',
    force: false,
    check: false,
    help: false,
  }
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i]
    switch (arg) {
      case '--region':
        opts.region = String(argv[++i] ?? '').trim().toLowerCase()
        break
      case '--dir':
        opts.dir = resolve(String(argv[++i] ?? ''))
        break
      case '--tag':
        opts.tag = String(argv[++i] ?? '').trim()
        break
      case '--ref':
        opts.ref = String(argv[++i] ?? '').trim()
        break
      case '--url':
        opts.url = String(argv[++i] ?? '').trim()
        break
      case '--force':
        opts.force = true
        break
      case '--check':
        opts.check = true
        break
      case '-h':
      case '--help':
        opts.help = true
        break
      default:
        throw new Error(`Unknown option: ${arg}`)
    }
  }
  if (opts.region !== 'cn' && opts.region !== 'global') {
    throw new Error(`Invalid --region "${opts.region}". Expected "cn" or "global".`)
  }
  if (!opts.tag) throw new Error('--tag cannot be empty.')
  if (!opts.ref) throw new Error('--ref cannot be empty.')
  return opts
}

function githubHeaders(url) {
  const headers = { 'user-agent': 'AEAssist4-setup-dalamud-dev' }
  const token = process.env.GITHUB_TOKEN || process.env.GH_TOKEN
  if (token && /^https:\/\/api\.github\.com\//i.test(url)) {
    headers.authorization = `Bearer ${token}`
  }
  return headers
}

async function fetchBuffer(url, init = {}) {
  const res = await fetch(url, {
    ...init,
    headers: { ...githubHeaders(url), ...(init.headers ?? {}) },
  })
  if (!res.ok) {
    throw new Error(`HTTP ${res.status} fetching ${url}`)
  }
  return Buffer.from(await res.arrayBuffer())
}

function sha256(buf) {
  return createHash('sha256').update(buf).digest('hex')
}

async function resolveCnRelease(opts) {
  const repo = 'Dalamud-DailyRoutines/Dalamud'
  let tag = opts.tag
  if (tag === 'latest') {
    const latestUrl = `https://github.com/${repo}/releases/latest`
    const res = await fetch(latestUrl, {
      redirect: 'manual',
      headers: githubHeaders(latestUrl),
    })
    const location = res.headers.get('location') || ''
    const match = location.match(/\/releases\/tag\/([^/?#]+)/)
    if (match) {
      tag = decodeURIComponent(match[1])
    } else {
      const apiUrl = `https://api.github.com/repos/${repo}/releases/latest`
      const apiBuf = await fetchBuffer(apiUrl, { headers: { accept: 'application/vnd.github+json' } })
      const parsed = JSON.parse(apiBuf.toString('utf8'))
      if (!parsed.tag_name) {
        throw new Error(`Could not resolve latest release tag for ${repo}`)
      }
      tag = String(parsed.tag_name)
    }
  }
  const encodedTag = encodeURIComponent(tag)
  const hashesUrl = `https://github.com/${repo}/releases/download/${encodedTag}/hashes.json`
  const archiveUrl = `https://github.com/${repo}/releases/download/${encodedTag}/latest.7z`
  const hashesBuf = await fetchBuffer(hashesUrl)
  return {
    region: 'cn',
    source: repo,
    version: tag,
    fingerprint: sha256(hashesBuf),
    archiveUrl,
    archiveName: 'latest.7z',
  }
}

async function resolveGlobalRelease(opts) {
  const repo = 'goatcorp/dalamud-distrib'
  const base = `https://raw.githubusercontent.com/${repo}/${opts.ref}`
  const versionUrl = `${base}/version`
  const versionBuf = await fetchBuffer(versionUrl)
  let version = opts.ref
  try {
    const parsed = JSON.parse(versionBuf.toString('utf8'))
    if (parsed.AssemblyVersion) version = String(parsed.AssemblyVersion)
  } catch {
    // 保留 ref 作为兜底版本标识
  }
  return {
    region: 'global',
    source: repo,
    version,
    fingerprint: sha256(versionBuf),
    archiveUrl: `${base}/latest.zip`,
    archiveName: 'latest.zip',
  }
}

async function resolveSource(opts) {
  if (opts.url) {
    const pathname = new URL(opts.url).pathname
    const ext = extname(pathname).toLowerCase()
    const archiveName = ext === '.7z' ? 'archive.7z' : 'archive.zip'
    return {
      region: opts.region,
      source: 'custom-url',
      version: 'custom',
      fingerprint: sha256(Buffer.from(opts.url)),
      archiveUrl: opts.url,
      archiveName,
    }
  }
  return opts.region === 'cn' ? resolveCnRelease(opts) : resolveGlobalRelease(opts)
}

function missingRequiredDlls(dir) {
  return REQUIRED_DLLS.filter(dll => !existsSync(join(dir, dll)))
}

function readMeta(dir) {
  const metaPath = join(dir, META_FILE)
  if (!existsSync(metaPath)) return null
  try {
    return JSON.parse(readFileSync(metaPath, 'utf8'))
  } catch {
    return null
  }
}

function commandExists(cmd, checkArgs = ['--help']) {
  const result = spawnSync(cmd, checkArgs, { stdio: 'ignore' })
  return !result.error
}

function runExtractor(cmd, args) {
  const result = spawnSync(cmd, args, { stdio: 'pipe', encoding: 'utf8' })
  if (result.error) {
    throw new Error(`Failed to execute ${cmd}: ${result.error.message}`)
  }
  if (result.status !== 0) {
    const detail = (result.stderr || result.stdout || '').trim()
    throw new Error(`${cmd} exited with ${result.status}${detail ? `: ${detail}` : ''}`)
  }
}

function extractArchive(archivePath, stagingDir) {
  const ext = extname(archivePath).toLowerCase()
  if (ext === '.7z') {
    for (const cmd of ['7z', '7zz', '7za']) {
      if (commandExists(cmd, ['-h'])) {
        runExtractor(cmd, ['x', '-y', `-o${stagingDir}`, archivePath])
        return
      }
    }
    if (commandExists('python3', ['-c', 'import py7zr'])) {
      const pyCheck = spawnSync('python3', ['-c', 'import py7zr'], { stdio: 'ignore' })
      if (pyCheck.status === 0) {
        runExtractor('python3', ['-m', 'py7zr', 'x', archivePath, stagingDir])
        return
      }
    }
    throw new Error(
      'No 7z extractor found. Install one (e.g. `sudo apt-get install -y p7zip-full` on Ubuntu/Debian, `brew install sevenzip` on macOS, or `pip install py7zr`).',
    )
  }

  if (ext === '.zip') {
    if (commandExists('unzip', ['-v'])) {
      runExtractor('unzip', ['-oq', archivePath, '-d', stagingDir])
      return
    }
    if (commandExists('python3', ['--version'])) {
      runExtractor('python3', ['-m', 'zipfile', '-e', archivePath, stagingDir])
      return
    }
    if (commandExists('tar', ['--version'])) {
      runExtractor('tar', ['-xf', archivePath, '-C', stagingDir])
      return
    }
    if (process.platform === 'win32') {
      runExtractor('powershell', [
        '-NoProfile',
        '-Command',
        `Expand-Archive -LiteralPath '${archivePath.replaceAll("'", "''")}' -DestinationPath '${stagingDir.replaceAll("'", "''")}' -Force`,
      ])
      return
    }
    throw new Error('No zip extractor found. Install `unzip` or `python3`.')
  }

  throw new Error(`Unsupported archive format: ${ext || '(none)'}`)
}

function findDalamudRoot(rootDir) {
  if (existsSync(join(rootDir, 'Dalamud.dll'))) return rootDir
  const entries = readdirSync(rootDir)
  for (const name of entries) {
    const child = join(rootDir, name)
    if (statSync(child).isDirectory()) {
      const found = findDalamudRoot(child)
      if (found) return found
    }
  }
  return null
}

function replaceDirectoryAtomically(sourceDir, targetDir) {
  const parent = dirname(targetDir)
  mkdirSync(parent, { recursive: true })
  const stageTarget = `${targetDir}.new-${process.pid}`
  const backupTarget = `${targetDir}.bak-${process.pid}`
  rmSync(stageTarget, { recursive: true, force: true })
  rmSync(backupTarget, { recursive: true, force: true })

  cpSync(sourceDir, stageTarget, { recursive: true })
  try {
    if (existsSync(targetDir)) {
      renameSync(targetDir, backupTarget)
    }
    renameSync(stageTarget, targetDir)
    rmSync(backupTarget, { recursive: true, force: true })
  } catch (err) {
    rmSync(stageTarget, { recursive: true, force: true })
    if (!existsSync(targetDir) && existsSync(backupTarget)) {
      renameSync(backupTarget, targetDir)
    }
    throw err
  }
}

async function main() {
  const opts = parseArgs(process.argv.slice(2))
  if (opts.help) {
    printHelp()
    return
  }

  if (opts.check) {
    const missing = missingRequiredDlls(opts.dir)
    if (missing.length === 0) {
      const meta = readMeta(opts.dir)
      const label = meta ? `${meta.region} ${meta.source} ${meta.version}` : 'present'
      console.log(`Dalamud dev OK (${label}): ${opts.dir}`)
      return
    }
    console.error(`Dalamud dev incomplete at ${opts.dir}. Missing: ${missing.join(', ')}`)
    process.exitCode = 1
    return
  }

  const info = await resolveSource(opts)
  const existingMeta = readMeta(opts.dir)
  if (
    !opts.force
    && existingMeta
    && existingMeta.region === info.region
    && existingMeta.version === info.version
    && existingMeta.fingerprint === info.fingerprint
    && missingRequiredDlls(opts.dir).length === 0
  ) {
    console.log(`Dalamud dev cache hit (${info.region} ${info.source} ${info.version}): ${opts.dir}`)
    return
  }

  const workDir = mkdtempSync(join(tmpdir(), 'aeassist-dalamud-'))
  try {
    const archivePath = join(workDir, info.archiveName)
    const stagingDir = join(workDir, 'extract')
    mkdirSync(stagingDir, { recursive: true })

    console.log(`Downloading ${info.region} Dalamud dev (${info.source} ${info.version}): ${info.archiveUrl}`)
    const archiveBuf = await fetchBuffer(info.archiveUrl)
    writeFileSync(archivePath, archiveBuf)
    console.log(`Downloaded ${(archiveBuf.length / (1024 * 1024)).toFixed(1)} MiB, extracting...`)

    extractArchive(archivePath, stagingDir)
    const dalamudRoot = findDalamudRoot(stagingDir)
    if (!dalamudRoot) {
      throw new Error(`Extracted archive did not contain Dalamud.dll: ${info.archiveUrl}`)
    }

    const missing = missingRequiredDlls(dalamudRoot)
    if (missing.length > 0) {
      throw new Error(`Extracted archive is missing required DLL(s): ${missing.join(', ')}`)
    }

    const meta = {
      region: info.region,
      source: info.source,
      version: info.version,
      fingerprint: info.fingerprint,
      archiveUrl: info.archiveUrl,
      updatedAtUtc: new Date().toISOString(),
    }
    writeFileSync(join(dalamudRoot, META_FILE), `${JSON.stringify(meta, null, 2)}\n`, 'utf8')
    replaceDirectoryAtomically(dalamudRoot, opts.dir)
    console.log(`Dalamud dev ready (${info.region} ${info.source} ${info.version}): ${opts.dir}`)
  } finally {
    rmSync(workDir, { recursive: true, force: true })
  }
}

main().catch(err => {
  console.error(`Error: ${err.message}`)
  process.exitCode = 1
})
