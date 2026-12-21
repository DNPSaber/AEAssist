/**
 * indexer — codemap MCP 服务的索引内核：把一个仓库扫成符号索引，并提供查询操作。
 *
 * 职责边界：这里只做「读文件 → 解析 → 建索引 → 查询」，不碰 MCP 协议与 stdio。
 * 服务入口（`../server.mjs`）负责把 op 分派过来；监听器（`watch.js`）负责用
 * `fs.watch` 触发增量刷新；导出器（`export.js`）负责把索引写成分级地图。
 *
 * 索引写到 `<root>/.agents/cache/codemap/index.json`。
 * 增量依据是 `mtime + size`：没变的文件直接复用上一次的解析结果。
 */
import { readFile, writeFile, readdir, mkdir, rename } from 'node:fs/promises'
import { statSync } from 'node:fs'
import { join, relative, resolve, sep, dirname } from 'node:path'

const INDEX_VERSION = 2
const DEFAULT_CACHE = '.agents/cache/codemap/index.json'
const MAX_AGE_MS = 120_000

/** 不参与索引的目录：构建产物、依赖、缓存、agent 中间产物。 */
const IGNORE_DIRS = new Set([
  '.git', '.vs', '.idea', 'bin', 'obj', 'node_modules', 'Output', 'artifacts',
  '.superpowers', '.dsh', '.agents', '.claude', '.tmp', 'packages', '.github'
])

/** 参与完整解析的扩展名。 */
const CODE_EXT = new Set(['.cs'])
const MD_EXT = new Set(['.md', '.mdx'])
const SCRIPT_EXT = new Set(['.js', '.mjs', '.cjs', '.ts', '.tsx'])
const PROJECT_EXT = new Set(['.csproj', '.props', '.targets'])

/** 每行一符号的容器栈用得到：这些行不可能是成员声明。 */
const NON_MEMBER_START = new Set([
  'if', 'for', 'foreach', 'while', 'switch', 'catch', 'using', 'lock', 'return',
  'throw', 'else', 'try', 'do', 'fixed', 'unchecked', 'checked', 'unsafe',
  'await', 'yield', 'new', 'base', 'this', 'case', 'default', 'goto', 'break',
  'continue', 'delegate', 'event'
])

const MODS = '(?:(?:public|private|protected|internal|static|sealed|abstract|partial|readonly|unsafe|file|new|ref|extern|virtual|override|async|required)\\s+)*'
const RE_TYPE = new RegExp(`^${MODS}(record\\s+(?:class\\s+|struct\\s+)?|class\\s+|interface\\s+|struct\\s+|enum\\s+)([A-Za-z_]\\w*)`)
const RE_DELEGATE = new RegExp(`^${MODS}delegate\\s+(?:ref\\s+)?[\\w<>\\[\\],\\.\\?]+\\s+([A-Za-z_]\\w*)`)
const RE_NAMESPACE = /^namespace\s+([A-Za-z_][\w.]*)\s*(;)?/
const RE_ATTR = /^\[([^\]]+)\]/

const now = () => Date.now()

// ---------------------------------------------------------------- 文本扫描

/**
 * 把注释与字符串字面量抹成空格（保留换行与长度），使花括号计数不受干扰。
 * 处理：// 行注释、块注释、普通/逐字(@)/插值($)/原始(""") 字符串、字符字面量。
 */
function maskCSharp(text) {
  const chars = text.split('')
  const n = chars.length
  const blank = (from, to) => {
    for (let k = from; k < to && k < n; k++) if (chars[k] !== '\n') chars[k] = ' '
  }
  let i = 0
  while (i < n) {
    const c = chars[i]
    if (c === '/' && chars[i + 1] === '/') {
      const start = i
      while (i < n && chars[i] !== '\n') i++
      blank(start, i)
      continue
    }
    if (c === '/' && chars[i + 1] === '*') {
      const start = i
      i += 2
      while (i < n && !(chars[i] === '*' && chars[i + 1] === '/')) i++
      i = Math.min(n, i + 2)
      blank(start, i)
      continue
    }
    if (c === '"' || c === "'") {
      const raw = chars[i + 1] === '"' && chars[i + 2] === '"'
      const verbatim = !raw && c === '"' && i > 0 && (
        chars[i - 1] === '@' || (chars[i - 1] === '$' && i > 1 && chars[i - 2] === '@')
      )
      const start = i
      i++
      if (raw) {
        while (i < n && !(chars[i] === '"' && chars[i + 1] === '"' && chars[i + 2] === '"')) i++
        i = Math.min(n, i + 3)
      } else if (verbatim) {
        while (i < n) {
          if (chars[i] === '"') {
            if (chars[i + 1] === '"') { i += 2; continue }
            i++
            break
          }
          i++
        }
      } else if (c === "'") {
        while (i < n && chars[i] !== "'" && chars[i] !== '\n') {
          if (chars[i] === '\\') i++
          i++
        }
        i = Math.min(n, i + 1)
      } else {
        while (i < n && chars[i] !== '"' && chars[i] !== '\n') {
          if (chars[i] === '\\') i++
          i++
        }
        i = Math.min(n, i + 1)
      }
      blank(start, i)
      continue
    }
    i++
  }
  return chars.join('')
}

/** 行首偏移表 + 每行起始处的花括号深度 + 花括号配对表。 */
function scanStructure(masked, n) {
  const starts = [0]
  for (let i = 0; i < n; i++) if (masked.charCodeAt(i) === 10) starts.push(i + 1)
  const depths = new Array(starts.length).fill(0)
  const pairs = new Map()
  const stack = []
  let depth = 0
  let line = 0
  for (let i = 0; i < n; i++) {
    const c = masked.charCodeAt(i)
    if (c === 10) {
      line++
      depths[line] = depth
      continue
    }
    if (c === 123) {
      stack.push(i)
      depth++
    } else if (c === 125) {
      const open = stack.pop()
      if (open !== undefined) pairs.set(open, i)
      if (depth > 0) depth--
    }
  }
  return { starts, depths, pairs }
}

/** 源码偏移 → 1 基行号。 */
function lineAt(starts, offset) {
  let lo = 0
  let hi = starts.length - 1
  while (lo < hi) {
    const mid = (lo + hi + 1) >> 1
    if (starts[mid] <= offset) lo = mid
    else hi = mid - 1
  }
  return lo + 1
}

/** 行区间内第一条声明文本（压成一行、截断），用作签名。 */
function signatureOf(text, masked, from, to, maxLen = 170) {
  const stop = masked.slice(from, Math.min(to, from + 600)).search(/[;{]|=>/)
  const end = stop === -1 ? Math.min(to, from + 600) : from + stop
  return text.slice(from, end).replace(/\s+/g, ' ').trim().slice(0, maxLen)
}

// ---------------------------------------------------------------- C# 解析

/** 解析一个 C# 文件为符号列表 + using 列表。 */
function parseCSharp(text) {
  const n = text.length
  const masked = maskCSharp(text)
  const { starts, depths, pairs } = scanStructure(masked, n)
  const symbols = []
  const containers = []
  const usings = []
  let pendingAttrs = []
  let nsPrefix = ''

  const push = (s) => {
    symbols.push(s)
    return s
  }

  for (let li = 0; li < starts.length; li++) {
    const d = depths[li] ?? 0
    // 容器按「结束行」出栈：声明行与它的 `{` 常常在同一层深度，用深度判断会把刚压进来的容器立刻弹掉。
    while (containers.length > 0) {
      const top = containers[containers.length - 1]
      if (top.end !== undefined && li + 1 > top.end) containers.pop()
      else break
    }

    const from = starts[li]
    const to = li + 1 < starts.length ? starts[li + 1] : n
    const raw = masked.slice(from, to)
    const mStart = from + (raw.length - raw.trimStart().length)
    const mline = raw.trim()
    if (mline.length === 0) continue

    if (mline.startsWith('[')) {
      const m = RE_ATTR.exec(mline)
      if (m) pendingAttrs.push(m[1].trim())
      continue
    }

    const um = /^using\s+(?:static\s+)?(?:[A-Za-z_][\w.]*)\s*(?:=\s*[^;]+)?;/.exec(mline)
    if (um && containers.length === 0) {
      usings.push(um[0].replace(/^using\s+(?:static\s+)?/, '').replace(/\s*=.*$/, '').replace(/;$/, ''))
      continue
    }

    const nm = RE_NAMESPACE.exec(mline)
    if (nm) {
      const name = nm[1]
      const q = name
      const open = nm[2] ? -1 : masked.indexOf('{', mStart)
      const end = open !== -1 && pairs.has(open) ? lineAt(starts, pairs.get(open)) : li + 1
      push({
        n: name, q, k: 'namespace', s: li + 1, e: end,
        d, ...(pendingAttrs.length ? { a: pendingAttrs.slice() } : {})
      })
      pendingAttrs = []
      if (open !== -1 && pairs.has(open)) {
        containers.push({ kind: 'namespace', name, q, depth: d, line: li + 1, open, end })
      } else {
        nsPrefix = name + '.'
      }
      continue
    }

    const top = containers[containers.length - 1]

    const tm = RE_TYPE.exec(mline)
    const dm = !tm && RE_DELEGATE.exec(mline)
    if (tm || dm) {
      const name = tm ? tm[2] : dm[1]
      const kw = tm ? tm[1].trim() : 'delegate'
      const kind = kw.startsWith('record') ? 'record'
        : kw.startsWith('class') ? 'class'
        : kw.startsWith('interface') ? 'interface'
        : kw.startsWith('struct') ? 'struct'
        : kw.startsWith('enum') ? 'enum'
        : 'delegate'
      const q = (top ? top.q + '.' : nsPrefix) + name
      const open = masked.indexOf('{', mStart)
      let endLine = li + 1
      if (open !== -1 && pairs.has(open)) endLine = lineAt(starts, pairs.get(open))
      else {
        const semi = masked.indexOf(';', mStart)
        if (semi !== -1) endLine = lineAt(starts, semi)
      }
      push({
        n: name, q, k: kind, s: li + 1, e: endLine, d,
        sig: signatureOf(text, masked, mStart, to),
        ...(pendingAttrs.length ? { a: pendingAttrs.slice() } : {})
      })
      pendingAttrs = []
      if (open !== -1 && pairs.has(open)) containers.push({ kind, name, q, depth: d, line: li + 1, open, end: endLine })
      continue
    }

    if (!top || top.kind === 'method' || d !== top.depth + 1) {
      pendingAttrs = []
      continue
    }

    // —— 类型成员 ——
    if (top.kind === 'enum') {
      const em = /^([A-Za-z_]\w*)\s*(?:=[^,;]*)?[,;]?/.exec(mline)
      if (em) {
        push({
          n: em[1], q: `${top.q}.${em[1]}`, k: 'enumMember', s: li + 1, e: li + 1, d,
          ...(pendingAttrs.length ? { a: pendingAttrs.slice() } : {})
        })
      }
      pendingAttrs = []
      continue
    }

    const head = mline.slice(0, 200)
    const firstWord = /^([A-Za-z_]\w*)/.exec(head)?.[1] ?? ''
    if (NON_MEMBER_START.has(firstWord)) { pendingAttrs = [] ; continue }

    // 注意：mline 去掉了行首缩进，索引必须相对于去除缩进后的起点（mStart），
    // 否则缩进会被算进偏移，名字会从返回类型中间截断（"string Loc" → "str"）。
    const slice = masked.slice(mStart, to)
    const parenIdx = slice.indexOf('(')
    const eqIdx = slice.indexOf('=')
    const arrowIdx = slice.indexOf('=>')
    const braceIdx = slice.indexOf('{')

    let kind = null
    let name = null
    let endLine = li + 1

    const pre = parenIdx === -1 ? '' : mline.slice(0, parenIdx)
    // 续行（上一条属性/字段的表达式尾巴）不可能是声明：`??`、`throw`、运算符都是信号。
    const looksLikeExpr = /\?\?|\|\||&&|[=+*\\/%]|\bthrow\b|\bnew\b|\breturn\b/.test(pre)

    if (parenIdx !== -1 && !looksLikeExpr && (eqIdx === -1 || parenIdx < eqIdx) && !(arrowIdx !== -1 && parenIdx > arrowIdx)) {
      const cleaned = pre.replace(/<[^<>]*>/g, '')
      const m = /([A-Za-z_]\w*)\s*$/.exec(cleaned)
      if (m && !NON_MEMBER_START.has(m[1])) {
        name = m[1]
        kind = name === top.name ? 'ctor' : 'method'
      }
    } else if (braceIdx !== -1 && /\b(get|set|init)\b/.test(slice.slice(braceIdx, braceIdx + 40))) {
      const m = /([A-Za-z_]\w*)\s*\{/.exec(mline)
      if (m) { name = m[1]; kind = 'property' }
    } else if (arrowIdx !== -1) {
      const m = /([A-Za-z_]\w*)\s*=>/.exec(mline)
      if (m) { name = m[1]; kind = 'property' }
    } else {
      const m = /^(?:[\w<>\[\],\.\?]+\s+)+([A-Za-z_]\w*)\s*(?:=|;|,|$)/.exec(mline)
      if (m) { name = m[1]; kind = /\bevent\b/.test(mline) ? 'event' : 'field' }
    }

    if (!name) { pendingAttrs = []; continue }

    if (kind === 'method' || kind === 'ctor') {
      const open = masked.indexOf('{', mStart)
      const semi = masked.indexOf(';', mStart)
      const exprArrow = masked.indexOf('=>', mStart)
      if (open !== -1 && (semi === -1 || open < semi) && pairs.has(open)) endLine = lineAt(starts, pairs.get(open))
      else if (exprArrow !== -1 && (semi === -1 || exprArrow < semi)) endLine = lineAt(starts, semi === -1 ? exprArrow : semi)
      else if (semi !== -1) endLine = lineAt(starts, semi)
      containers.push({ kind: 'method', name, q: `${top.q}.${name}`, depth: d, line: li + 1, open, end: endLine })
    } else if (kind === 'property' || kind === 'field' || kind === 'event') {
      if (braceIdx !== -1 && pairs.has(mStart + braceIdx)) {
        // 属性体在同一行闭合就到此为止；再去后面找 `;` 会跨到下一行，把下一条字段吞进来。
        endLine = lineAt(starts, pairs.get(mStart + braceIdx))
      } else {
        const semi = masked.slice(mStart, Math.min(n, mStart + 400)).indexOf(';')
        if (semi !== -1) endLine = lineAt(starts, mStart + semi)
      }
    }

    push({
      n: name, q: `${top.q}.${name}`, k: kind, s: li + 1, e: endLine, d,
      sig: signatureOf(text, masked, mStart, to),
      ...(pendingAttrs.length ? { a: pendingAttrs.slice() } : {})
    })
    pendingAttrs = []
  }

  return { symbols, usings }
}

// ------------------------------------------------------- Markdown / JS / 工程

function parseMarkdown(text) {
  const symbols = []
  const lines = text.split('\n')
  for (let i = 0; i < lines.length; i++) {
    const m = /^(#{1,4})\s+(.+?)\s*#*\s*$/.exec(lines[i])
    if (!m) continue
    symbols.push({
      n: m[2].replace(/`/g, ''),
      q: m[2].replace(/`/g, ''),
      k: `h${m[1].length}`, s: i + 1, e: i + 1, d: m[1].length - 1
    })
  }
  return { symbols, usings: [] }
}

function parseScript(text) {
  const masked = maskCSharp(text)
  const n = text.length
  const { starts, depths } = scanStructure(masked, n)
  const symbols = []
  const usings = []
  for (let li = 0; li < starts.length; li++) {
    const from = starts[li]
    const to = li + 1 < starts.length ? starts[li + 1] : n
    const line = masked.slice(from, to).trim()
    if (!line) continue
    const im = /^import\s+.*?from\s+['"]([^'"]+)['"]/.exec(line) || /^import\s+['"]([^'"]+)['"]/.exec(line)
    if (im) { usings.push(im[1]); continue }
    const fm = /^(?:export\s+)?(?:default\s+)?(?:async\s+)?function\s*\*?\s*([A-Za-z_$][\w$]*)/.exec(line)
    const cm = /^(?:export\s+)?(?:default\s+)?(?:abstract\s+)?class\s+([A-Za-z_$][\w$]*)/.exec(line)
    const im2 = /^(?:export\s+)?interface\s+([A-Za-z_$][\w$]*)/.exec(line)
    const tm = /^(?:export\s+)?type\s+([A-Za-z_$][\w$]*)/.exec(line)
    const vm = /^(?:export\s+)?(?:const|let|var)\s+([A-Za-z_$][\w$]*)\s*(?::[^=]+)?=\s*(?:async\s*)?(?:\([^)]*\)|[A-Za-z_$][\w$]*)\s*=>/.exec(line)
    if (fm) symbols.push({ n: fm[1], q: fm[1], k: 'function', s: li + 1, e: li + 1, d: depths[li], sig: line.slice(0, 150) })
    else if (cm) symbols.push({ n: cm[1], q: cm[1], k: 'class', s: li + 1, e: li + 1, d: depths[li], sig: line.slice(0, 150) })
    else if (im2) symbols.push({ n: im2[1], q: im2[1], k: 'interface', s: li + 1, e: li + 1, d: depths[li], sig: line.slice(0, 150) })
    else if (tm) symbols.push({ n: tm[1], q: tm[1], k: 'type', s: li + 1, e: li + 1, d: depths[li], sig: line.slice(0, 150) })
    else if (vm) symbols.push({ n: vm[1], q: vm[1], k: 'function', s: li + 1, e: li + 1, d: depths[li], sig: line.slice(0, 150) })
  }
  return { symbols, usings }
}

function parseProject(text) {
  const usings = []
  const re = /<ProjectReference\s+[^>]*Include\s*=\s*"([^"]+)"/g
  let m
  while ((m = re.exec(text)) !== null) usings.push(m[1])
  if (usings.length === 0) {
    const re2 = /<ProjectReference\s+[^>]*>[\s\S]*?<Include>([^<]+)<\/Include>/g
    while ((m = re2.exec(text)) !== null) usings.push(m[1])
  }
  return { symbols: [], usings }
}

// ---------------------------------------------------------------- 索引

async function listFiles(root) {
  const out = []
  async function walk(dir) {
    let entries
    try {
      entries = await readdir(dir, { withFileTypes: true })
    } catch {
      return
    }
    for (const e of entries) {
      if (e.isDirectory()) {
        if (IGNORE_DIRS.has(e.name)) continue
        await walk(join(dir, e.name))
      } else if (e.isFile()) {
        const ext = e.name.slice(e.name.lastIndexOf('.')).toLowerCase()
        if (CODE_EXT.has(ext) || MD_EXT.has(ext) || SCRIPT_EXT.has(ext) || PROJECT_EXT.has(ext)) {
          out.push(join(dir, e.name))
        }
      }
    }
  }
  await walk(root)
  return out
}

const toRel = (root, abs) => relative(root, abs).split(sep).join('/')

async function loadCache(root, cachePath) {
  try {
    const raw = await readFile(cachePath, 'utf8')
    const data = JSON.parse(raw)
    if (data.v !== INDEX_VERSION || data.root !== root) return null
    return data
  } catch {
    return null
  }
}

async function saveCache(cachePath, data) {
  const target = cachePath
  await mkdir(dirname(target), { recursive: true })
  // 写临时文件再改名：MCP 服务与 watch.mjs 可能同时刷新，读者不该读到写了一半的 JSON。
  const temp = `${target}.${process.pid}.tmp`
  await writeFile(temp, JSON.stringify(data))
  await rename(temp, target)
}

/**
 * 建/刷新索引。只重解析 mtime 或大小变了的文件，其余复用上一次的结果。
 * @returns 索引对象与本次统计（复用数、重解析数、耗时）。
 */
async function buildIndex(root, { force = false, cachePath = join(root, DEFAULT_CACHE) } = {}) {
  const started = now()
  const files = await listFiles(root)
  const prev = force ? null : await loadCache(root, cachePath)
  const prevFiles = prev?.files ?? {}
  const next = { v: INDEX_VERSION, root, builtAt: started, files: {} }
  let reused = 0
  let parsed = 0
  let bytes = 0
  let lines = 0
  let symbols = 0

  for (const abs of files) {
    const rel = toRel(root, abs)
    let st
    try {
      st = statSync(abs)
    } catch {
      continue
    }
    const old = prevFiles[rel]
    if (old && old.m === st.mtimeMs && old.b === st.size) {
      next.files[rel] = old
      reused++
    } else {
      let text
      try {
        text = await readFile(abs, 'utf8')
      } catch {
        continue
      }
      const ext = rel.slice(rel.lastIndexOf('.')).toLowerCase()
      const result = CODE_EXT.has(ext) ? parseCSharp(text)
        : MD_EXT.has(ext) ? parseMarkdown(text)
        : SCRIPT_EXT.has(ext) ? parseScript(text)
        : parseProject(text)
      const lineCount = text.length === 0 ? 0 : text.split('\n').length
      next.files[rel] = {
        m: st.mtimeMs,
        b: st.size,
        l: lineCount,
        s: result.symbols,
        ...(result.usings.length ? { i: result.usings } : {})
      }
      parsed++
    }
    const entry = next.files[rel]
    bytes += entry.b
    lines += entry.l
    symbols += entry.s.length
  }

  // 没有变化就不重写 ~2 MB 的缓存：工具调用默认每次都会做增量校验，
  // 没必要把同一份索引反复落盘。文件增删（数量变了）或解析过新文件时才写。
  const prevCount = prev ? Object.keys(prevFiles).length : -1
  if (!prev || parsed > 0 || prevCount !== Object.keys(next.files).length) {
    await saveCache(cachePath, next)
  }
  return {
    index: next,
    stats: {
      files: Object.keys(next.files).length,
      parsed,
      reused,
      bytes,
      lines,
      symbols,
      ms: now() - started
    }
  }
}

const state = { root: null, index: null, builtAt: 0 }

/** 需要时（冷启动或超过 MAX_AGE_MS）刷新索引；只重解析变化文件。 */
async function ensureIndex(root, { force = false, cachePath = join(root, DEFAULT_CACHE), maxAgeMs = MAX_AGE_MS } = {}) {
  if (!force && state.root === root && state.index && now() - state.builtAt < maxAgeMs) {
    return state.index
  }
  const { index, stats } = await buildIndex(root, { force, cachePath })
  state.root = root
  state.index = index
  state.builtAt = now()
  state.lastStats = stats
  return index
}

// ---------------------------------------------------------------- 查询实现

const estTokens = (bytes) => Math.round(bytes / 3.6)
const fmtNum = (n) => n.toLocaleString('en-US')

/**
 * 按目录汇总：每个文件计入自身目录与全部祖先目录，因此目录行的计数是累计值。
 * types 只取直接放在该目录里的顶层类型名，用来回答「这里有什么」。
 */
function dirSummary(index, prefix) {
  const dirs = new Map()
  const bump = (name) => {
    let d = dirs.get(name)
    if (!d) {
      d = { files: 0, lines: 0, bytes: 0, types: [] }
      dirs.set(name, d)
    }
    return d
  }
  const inScope = (name) => prefix === '.' || name === prefix || name.startsWith(prefix + '/')
  for (const [rel, f] of Object.entries(index.files)) {
    if (prefix !== '.' && !(rel === prefix || rel.startsWith(prefix + '/'))) continue
    const dir = rel.includes('/') ? rel.slice(0, rel.lastIndexOf('/')) : '.'
    const chain = [dir, ...ancestors(dir)]
    if (prefix === '.' && dir !== '.') chain.push('.')
    for (const name of chain) {
      if (!inScope(name)) continue
      const d = bump(name)
      d.files++
      d.lines += f.l
      d.bytes += f.b
    }
    const own = bump(dir)
    for (const s of f.s) {
      if (own.types.length >= 5) break
      if (topLevelType(s) && !own.types.includes(s.n)) own.types.push(s.n)
    }
  }
  return dirs
}

function ancestors(dir) {
  if (dir === '.') return []
  const parts = dir.split('/')
  const out = []
  for (let i = parts.length - 1; i > 0; i--) out.push(parts.slice(0, i).join('/'))
  return out
}

const TYPE_KINDS = new Set(['class', 'interface', 'struct', 'record', 'enum', 'delegate'])
const topLevelType = (s) => TYPE_KINDS.has(s.k)

function kindMatches(s, kind) {
  if (!kind) return true
  const want = kind.toLowerCase()
  if (s.k === want) return true
  if (want === 'type') return TYPE_KINDS.has(s.k)
  if (want === 'member') return ['method', 'ctor', 'property', 'field', 'event', 'enumMember'].includes(s.k)
  return s.k.startsWith(want)
}

function fmtSymbol(rel, s, withSig = true) {
  const loc = `${rel}:${s.s}${s.e > s.s ? `-${s.e}` : ''}`
  const sig = withSig && s.sig ? `  ${s.sig}` : ''
  const attrs = s.a?.length ? `[${s.a.join(', ')}] ` : ''
  return `${s.q}  (${s.k})  ${loc}${sig ? '\n    ' + sig : ''}${attrs ? '\n    ' + attrs : ''}`
}

function opMap(index, args, root) {
  const prefix = normPath(args.path)
  const depth = Math.min(Math.max(Number(args.depth ?? 2), 1), 6)
  const limit = Math.min(Math.max(Number(args.limit ?? 120), 10), 400)
  const dirs = dirSummary(index, prefix)
  const baseDepth = prefix === '.' ? 0 : prefix.split('/').length
  const rows = [...dirs.entries()]
    .filter(([name]) => name !== '.')
    .filter(([, d]) => d.files > 0)
    .map(([name, d]) => ({ name, d, relDepth: name.split('/').length - baseDepth }))
    .filter((r) => r.relDepth >= 1 && r.relDepth <= depth)
    .sort((a, b) => a.name.localeCompare(b.name, 'en'))

  const total = dirs.get(prefix) ?? { files: 0, lines: 0, bytes: 0 }
  const out = [
    `# ${prefix === '.' ? root : prefix} — ${fmtNum(total.files)} files, ` +
    `${fmtNum(total.lines)} lines, ~${fmtNum(estTokens(total.bytes))} tokens`
  ]
  let emitted = 0
  for (const r of rows) {
    const indent = '  '.repeat(r.relDepth - 1)
    const label = r.name.split('/').pop()
    const types = r.d.types.length ? `  ${r.d.types.join(', ')}` : ''
    out.push(`${indent}${label}/  ${fmtNum(r.d.files)} files, ${fmtNum(r.d.lines)} lines${types}`)
    if (++emitted >= limit) {
      out.push(`… truncated at ${limit} dirs; narrow with path= or raise limit`)
      break
    }
  }
  if (emitted === 0) out.push('(no files under this path)')
  return out.join('\n')
}

function opOutline(index, args, root) {
  const rel = normPath(args.path)
  const f = index.files[rel]
  if (!f) {
    const near = Object.keys(index.files)
      .filter((k) => k.endsWith('/' + rel) || k.endsWith(rel))
      .slice(0, 5)
    return near.length
      ? `not indexed: ${rel}\npath ends with one of:\n${near.map((x) => '  ' + x).join('\n')}`
      : `not indexed: ${rel}`
  }
  const minDepth = f.s.length ? Math.min(...f.s.map((s) => s.d)) : 0
  const out = [`# ${rel} — ${fmtNum(f.l)} lines, ~${fmtNum(estTokens(f.b))} tokens`]
  for (const s of f.s) {
    const indent = '  '.repeat(Math.max(0, s.d - minDepth))
    const attrs = s.a?.length ? `[${s.a.join(',')}] ` : ''
    const sig = s.sig && (TYPE_KINDS.has(s.k) || s.k === 'method' || s.k === 'ctor' || s.k === 'property')
      ? `  ${s.sig}`
      : ''
    out.push(`${String(s.s).padStart(5)} ${indent}${attrs}${s.k} ${s.n}${s.e > s.s ? `:${s.e}` : ''}${sig}`)
  }
  return out.join('\n')
}

function opFind(index, args) {
  const query = String(args.query ?? args.name ?? '').trim()
  if (!query) return 'find needs query (name substring or /regex/)'
  const limit = Math.min(Math.max(Number(args.limit ?? 25), 1), 200)
  let test
  const isRe = query.startsWith('/') && query.lastIndexOf('/') > 0
  if (isRe) {
    const body = query.slice(1, query.lastIndexOf('/'))
    try {
      const re = new RegExp(body, 'i')
      test = (s) => re.test(s.n) || re.test(s.q)
    } catch {
      return `bad regex: ${body}`
    }
  } else {
    const q = query.toLowerCase()
    test = (s) => s.n.toLowerCase().includes(q) || s.q.toLowerCase().includes(q)
  }
  const hits = []
  for (const [rel, f] of Object.entries(index.files)) {
    for (const s of f.s) if (kindMatches(s, args.kind) && test(s)) hits.push({ rel, s })
  }
  const ql = query.toLowerCase()
  hits.sort((a, b) => {
    const ax = a.s.n.toLowerCase() === ql ? 0 : 1
    const bx = b.s.n.toLowerCase() === ql ? 0 : 1
    if (ax !== bx) return ax - bx
    const ak = topLevelType(a.s) ? 0 : 1
    const bk = topLevelType(b.s) ? 0 : 1
    if (ak !== bk) return ak - bk
    return a.s.n.length - b.s.n.length
  })
  if (hits.length === 0) return `no symbol matches ${query}`
  const shown = hits.slice(0, limit)
  const body = shown.map(({ rel, s }) => fmtSymbol(rel, s)).join('\n')
  return `${hits.length} match${hits.length === 1 ? '' : 'es'} for ${query}${hits.length > limit ? ` (showing ${limit})` : ''}\n${body}`
}

async function opRead(index, args, root) {
  const name = String(args.name ?? '').trim()
  if (!name) return 'read needs name (qualified or plain symbol name)'
  const candidates = []
  const q = name.toLowerCase()
  for (const [rel, f] of Object.entries(index.files)) {
    for (const s of f.s) {
      if (s.q.toLowerCase() === q || s.n.toLowerCase() === q) candidates.push({ rel, s })
    }
  }
  if (candidates.length === 0) {
    for (const [rel, f] of Object.entries(index.files)) {
      for (const s of f.s) if (s.q.toLowerCase().endsWith('.' + q)) candidates.push({ rel, s })
    }
  }
  if (candidates.length === 0) return `no symbol named ${name}`
  if (candidates.length > 1) {
    const exact = candidates.filter((c) => c.s.q.toLowerCase() === q)
    if (exact.length !== 1) {
      return `ambiguous (${candidates.length}); pick one:\n` +
        candidates.slice(0, 12).map(({ rel, s }) => `  ${s.q} (${s.k}) ${rel}:${s.s}-${s.e}`).join('\n')
    }
    candidates.splice(0, candidates.length, exact[0])
  }
  const { rel, s } = candidates[0]
  const text = await readFile(join(root, rel), 'utf8')
  const lines = text.split('\n')
  const from = Math.max(0, s.s - 1)
  const to = Math.min(lines.length, Math.max(s.e, s.s))
  const slice = lines.slice(from, to)
  const cap = 400
  const body = slice.slice(0, cap).join('\n')
  const trunc = slice.length > cap ? `\n… ${slice.length - cap} more lines (${rel}:${s.s + cap}-${s.e})` : ''
  return `# ${s.q} (${s.k}) ${rel}:${s.s}-${s.e}\n${body}${trunc}`
}

async function opRefs(index, args, root) {
  const name = String(args.name ?? '').trim()
  if (!name) return 'refs needs name'
  const limit = Math.min(Math.max(Number(args.limit ?? 40), 1), 200)
  const re = new RegExp(`\\b${name.replace(/[.*+?^${}()|[\]\\]/g, '\\$&')}\\b`)
  const rows = []
  let total = 0
  for (const [rel, f] of Object.entries(index.files)) {
    if (!CODE_EXT.has(rel.slice(rel.lastIndexOf('.')))) continue
    let text
    try {
      text = await readFile(join(root, rel), 'utf8')
    } catch {
      continue
    }
    const lines = text.split('\n')
    const hits = []
    for (let i = 0; i < lines.length; i++) {
      if (re.test(lines[i])) hits.push(i + 1)
    }
    if (hits.length === 0) continue
    total += hits.length
    rows.push({ rel, hits })
  }
  if (total === 0) return `no references to ${name}`
  rows.sort((a, b) => b.hits.length - a.hits.length)
  const out = [`${total} references in ${rows.length} files`]
  for (const { rel, hits } of rows.slice(0, limit)) {
    const shown = hits.slice(0, 12).join(', ')
    out.push(`${rel}  ${hits.length}x  ${shown}${hits.length > 12 ? ', …' : ''}`)
    if (out.length > limit + 1) break
  }
  return out.join('\n')
}

function opStats(index, args, root) {
  const files = Object.entries(index.files)
  const byExt = new Map()
  let bytes = 0
  let lines = 0
  let symbols = 0
  for (const [rel, f] of files) {
    const ext = rel.slice(rel.lastIndexOf('.')).toLowerCase()
    const cur = byExt.get(ext) ?? { files: 0, lines: 0, bytes: 0 }
    cur.files++
    cur.lines += f.l
    cur.bytes += f.b
    byExt.set(ext, cur)
    bytes += f.b
    lines += f.l
    symbols += f.s.length
  }
  const largest = files
    .map(([rel, f]) => ({ rel, f }))
    .sort((a, b) => b.f.b - a.f.b)
    .slice(0, 8)
  const projects = files.filter(([rel]) => rel.endsWith('.csproj'))
  const out = [
    `# ${root}`,
    `${fmtNum(files.length)} files, ${fmtNum(lines)} lines, ${fmtNum(bytes)} bytes (~${fmtNum(estTokens(bytes))} tokens), ${fmtNum(symbols)} symbols`,
    `index built ${new Date(index.builtAt).toISOString()}${state.lastStats ? ` (last run: ${state.lastStats.parsed} parsed / ${state.lastStats.reused} reused, ${state.lastStats.ms}ms)` : ''}`,
    '',
    'by type:',
    ...[...byExt.entries()].sort((a, b) => b[1].bytes - a[1].bytes)
      .map(([ext, v]) => `  ${ext.padEnd(8)} ${String(v.files).padStart(4)} files  ${String(v.lines).padStart(7)} lines  ~${fmtNum(estTokens(v.bytes))} tokens`),
    '',
    'largest files:',
    ...largest.map(({ rel, f }) => `  ${rel}  ${fmtNum(f.l)} lines  ~${fmtNum(estTokens(f.b))} tokens`),
    '',
    `projects (${projects.length}): ${projects.map(([rel]) => rel).join(', ')}`
  ]
  const refs = projects
    .map(([rel, f]) => ({ rel, refs: f.i ?? [] }))
    .filter((p) => p.refs.length)
  if (refs.length) {
    out.push('', 'project references:')
    for (const p of refs) out.push(`  ${p.rel} → ${p.refs.join(', ')}`)
  }
  return out.join('\n')
}

function normPath(p) {
  if (!p) return '.'
  let s = String(p).replace(/\\/g, '/')
  if (s.startsWith('./')) s = s.slice(2)
  if (s.endsWith('/')) s = s.slice(0, -1)
  return s || '.'
}

async function runOp(op, args, defaultRoot, cachePath = join(resolve(args.root || defaultRoot || process.cwd()), DEFAULT_CACHE)) {
  const root = resolve(args.root || defaultRoot || process.cwd())
  if (op === 'index') {
    const index = await ensureIndex(root, { force: Boolean(args.force), cachePath })
    const st = state.lastStats
    return `indexed ${fmtNum(st.files)} files (${st.parsed} parsed, ${st.reused} reused) in ${st.ms}ms\n` +
      `${fmtNum(st.symbols)} symbols, ${fmtNum(st.lines)} lines, ~${fmtNum(estTokens(st.bytes))} tokens\n` +
      `cache: ${cachePath}`
  }
  const index = await ensureIndex(root, { force: args.force === true, cachePath })
  switch (op) {
    case 'map': return opMap(index, args, root)
    case 'outline': return opOutline(index, args, root)
    case 'find': return opFind(index, args)
    case 'read': return opRead(index, args, root)
    case 'refs': return opRefs(index, args, root)
    case 'stats': return opStats(index, args, root)
    default: throw new Error(`unknown op: ${op} (expected map|outline|find|read|refs|stats|index)`)
  }
}


const lastStats = () => state.lastStats

export { buildIndex, ensureIndex, runOp, parseCSharp, lastStats, DEFAULT_CACHE }
