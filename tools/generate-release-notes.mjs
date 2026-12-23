import { execFileSync } from 'node:child_process'
import { existsSync, mkdirSync, readFileSync, writeFileSync } from 'node:fs'
import { dirname, isAbsolute, relative, resolve, sep } from 'node:path'
import { fileURLToPath } from 'node:url'
import { collectNotes } from './commit-policy.mjs'

const root = fileURLToPath(new URL('../', import.meta.url))
const json = path => JSON.parse(readFileSync(path, 'utf8').replace(/^\uFEFF/, ''))
const versionPattern = /^(0|[1-9]\d{0,8})\.(0|[1-9]\d{0,8})\.(0|[1-9]\d{0,8})$/

export function parseVersion(value) {
  const text = typeof value === 'string' ? value.trim() : ''
  const match = versionPattern.exec(text)
  if (!match) throw new Error('Invalid release version')
  return [Number(match[1]), Number(match[2]), Number(match[3])]
}

export function bumpVersion(version, bump = 'minor') {
  const [major, minor, patch] = parseVersion(version)
  if (bump === 'major') return `${major + 1}.0.0`
  if (bump === 'minor') return `${major}.${minor + 1}.0`
  if (bump === 'patch') return `${major}.${minor}.${patch + 1}`
  throw new Error('Invalid release bump: ' + bump)
}

export function resolveTargetVersion(doc, options = {}) {
  const bump = options.bump || 'minor'
  if (options.explicitVersion) {
    parseVersion(options.explicitVersion)
    return options.explicitVersion.trim()
  }
  parseVersion(doc?.version)
  const schema = doc?.schemaVersion ?? 1
  if (schema === 2) return bumpVersion(doc.version, bump)
  if (schema === 1) return doc.version
  throw new Error('Unsupported version schemaVersion: ' + schema)
}

const categories = { feature: '新增功能', improvement: '功能优化', job: '职业调整', fix: '问题修复' }
const markdownHeadings = {
  feature: '### ✨ 新增功能',
  improvement: '### ⚡ 功能优化',
  job: '### ⚔️ 职业调整',
  fix: '### 🐛 问题修复',
}
function ordered(notes) {
  const unique = [...new Map(notes.map(note => [note.zh, note])).values()]
  return Object.keys(categories).flatMap(category => unique.filter(note => note.category === category))
}

function formatMarkdownItem(text) {
  const trimmed = String(text ?? '').trim()
  const match = /^([^：:\r\n]{1,20})：([\s\S]+)$/.exec(trimmed)
  return match ? `- **${match[1]}**：${match[2]}` : `- ${trimmed}`
}

export function keepRecentReleases(releases, limit = 3) {
  const compareDesc = (a, b) => {
    const va = parseVersion(a)
    const vb = parseVersion(b)
    return vb[0] - va[0] || vb[1] - va[1] || vb[2] - va[2]
  }
  const kept = Object.keys(releases)
    .filter(version => versionPattern.test(version))
    .sort(compareDesc)
    .slice(0, limit)
  return Object.fromEntries(kept.map(version => [version, releases[version]]))
}

export function formatMarkdown(version, notes = []) {
  const orderedNotes = ordered(notes)
  const lines = [`## AEAssist4 v${version} 更新日志`]
  if (!orderedNotes.length) {
    lines.push('', '本次为常规维护与内部优化更新。')
    return lines.join('\n') + '\n'
  }
  for (const category of Object.keys(categories)) {
    const group = orderedNotes.filter(note => note.category === category)
    if (!group.length) continue
    lines.push('', markdownHeadings[category])
    for (const note of group) lines.push(formatMarkdownItem(note.zh))
  }
  return lines.join('\n') + '\n'
}

export function generate(repo, versionPath, seed, strict = false, options = {}) {
  versionPath = resolve(repo, versionPath)
  const current = resolveTargetVersion(json(versionPath), options)
  const git = (...args) => execFileSync('git', args, { cwd: repo, encoding: 'utf8', windowsHide: true,
    maxBuffer: 16 * 1024 * 1024, stdio: ['ignore', 'pipe', 'pipe'] }).trim()
  const releases = {}
  for (const [version, entries] of Object.entries(seed.releases)) {
    if (!versionPattern.test(version) || entries.some(note => !Object.hasOwn(categories, note.category)
      || !note.zh?.trim() || !note.en?.trim())) throw new Error('Invalid release notes seed: ' + version)
    releases[version] = ordered(entries)
  }
  let start = seed.through
  const warn = options.onWarning ?? (detail => console.warn(`警告（已跳过不规范提交校验，不阻断发布）：${detail}`))
  const append = (version, end) => {
    // 发布期仅校验 Git 历史完整性；已合入主线的提交格式异常降级为警告，交由提交 Hook 与 PR 门禁把关。
    const notes = collectNotes(repo, start, end, false, strict && end === 'HEAD' ? warn : undefined)
    releases[version] = ordered([...(releases[version] ?? seed.releases[version] ?? []), ...notes])
    start = end
  }
  try {
    if (strict && git('rev-parse', '--is-shallow-repository') === 'true')
      throw new Error('Release notes require full Git history. Fetch the complete repository before publishing.')
    git('merge-base', '--is-ancestor', start, 'HEAD')
    // v1 发布后才递增下一次版本号（边界提交父版本为已发版本）；v2 记录已发布版本号（边界提交自身为已发版本）。
    const input = relative(repo, versionPath).split(sep).join('/')
    const path = input.startsWith('../') || isAbsolute(input) ? 'version.json' : input
    const bumps = git('log', '--first-parent', '--reverse', '--format=%H', `${start}..HEAD`, '--', path)
    const readDoc = rev => {
      const d = JSON.parse(git('show', `${rev}:${path}`).replace(/^\uFEFF/, ''))
      return { schemaVersion: d.schemaVersion ?? 1, version: d.version }
    }
    const historicalVersions = new Set()
    for (const bump of bumps.split('\n').filter(Boolean)) {
      if (!git('ls-tree', bump + '^', '--', path)) continue
      const previous = readDoc(bump + '^')
      const next = readDoc(bump)
      if (!versionPattern.test(previous.version) || !versionPattern.test(next.version)) throw new Error('Invalid historical version')
      if (previous.schemaVersion === 1 && next.schemaVersion === 1) {
        if (previous.version !== next.version) {
          append(previous.version, bump)
          historicalVersions.add(previous.version)
        }
      } else if (previous.schemaVersion === 1 && next.schemaVersion === 2) {
        // 一次性从 v1 迁移到 v2 仅切换语义，不生成发布区间边界。
      } else if (previous.version !== next.version) {
        append(next.version, bump)
        historicalVersions.add(next.version)
      }
    }
    if (!historicalVersions.has(current) && !(options.explicitVersion && Object.hasOwn(releases, current))) {
      append(current, 'HEAD')
    }
  } catch (error) {
    if (strict) throw error
    console.warn('Release notes: incomplete Git history; using bundled notes only.')
    return releases
  }
  return releases
}

function parseCliArgs(argv) {
  let check = false
  let bump = 'minor'
  let explicitVersion
  let markdownPath
  const positional = []
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i]
    if (arg === '--check') { check = true; continue }
    if (arg === '--bump' || arg.startsWith('--bump=')) {
      const value = arg === '--bump' ? argv[++i] : arg.slice('--bump='.length)
      if (!value) throw new Error('--bump requires a value (major, minor, or patch)')
      bump = value
      continue
    }
    if (arg === '--version' || arg.startsWith('--version=')) {
      const value = arg === '--version' ? argv[++i] : arg.slice('--version='.length)
      if (!value) throw new Error('--version requires a major.minor.patch value')
      explicitVersion = value
      continue
    }
    if (arg === '--markdown' || arg.startsWith('--markdown=')) {
      const value = arg === '--markdown' ? argv[++i] : arg.slice('--markdown='.length)
      if (!value) throw new Error('--markdown requires a file path or "-"')
      markdownPath = value
      continue
    }
    positional.push(arg)
  }
  return { check, bump, explicitVersion, markdownPath, versionPath: positional[0], output: positional[1], mode: positional[2] }
}

if (resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  const seed = json(new URL('release-notes.seed.json', import.meta.url))
  try {
    const cli = parseCliArgs(process.argv.slice(2))
    const resolvedVersionPath = resolve(cli.versionPath)
    const options = { bump: cli.bump, explicitVersion: cli.explicitVersion }
    const current = resolveTargetVersion(json(resolvedVersionPath), options)
    const releases = generate(root, resolvedVersionPath, seed, cli.check || cli.mode === 'strict', options)
    let resolvedMarkdownPath
    if (cli.markdownPath) {
      const markdown = formatMarkdown(current, releases[current] ?? [])
      if (cli.markdownPath === '-') {
        process.stdout.write(markdown)
      } else {
        resolvedMarkdownPath = resolve(cli.markdownPath)
        mkdirSync(dirname(resolvedMarkdownPath), { recursive: true })
        writeFileSync(resolvedMarkdownPath, markdown, 'utf8')
      }
    }
    if (cli.output) {
      const text = JSON.stringify(keepRecentReleases(releases, 3)) + '\n'
      if (!existsSync(cli.output) || readFileSync(cli.output, 'utf8') !== text) writeFileSync(cli.output, text)
    }
    if (cli.check) {
      const notes = releases[current] ?? []
      console.log('v' + current + ' · ' + notes.length + ' 条更新说明')
      for (const note of notes) console.log('[' + categories[note.category] + '] ' + note.zh)
      if (resolvedMarkdownPath) console.log('已导出更新日志（Markdown）：' + resolvedMarkdownPath)
      if (!notes.length) console.warn('本次没有公开条目，界面将显示维护提示。')
    } else if (!cli.output && !cli.markdownPath) {
      console.log(JSON.stringify(keepRecentReleases(releases, 3), null, 2))
    }
  } catch (error) {
    console.error(error.message)
    process.exitCode = 1
  }
}
