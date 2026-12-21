import { existsSync, readdirSync, readFileSync } from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const GUIDE_REF = 'docs/conventions/comments-and-i18n.md'

const HINT_KEY_RE = /(?:_hint|_help|_tip|_desc|\.help|\.tip|\.desc|\.subtitle|_subtitle|_tagline|Desc)$/
const HINT_PREFIX_RE = /^(?:integrations\.(?:bmr_auto_|ipc_)|target_selector\.scenes\.|automation\.occult_crescent\.(?:followups|consumable|starfall)$)/

const MESSAGE_OR_OPTION_RE = /(?:_err_|_error|_failed|_empty|_missing|_fault|_unsaved|_status|_summary|_badge|_active$|_toast$|_confirm$|_recording$|_disabled$|_repeat$|_detail$|_loaded$|_root$|_flags$|_timers$|_notice\.|_pending|_reload|_available|_unavailable|_unknown$|_not_applicable$|_no_|\.(?:no_matches|no_recordings)$|_since$|_maintenance$|_tooltip$|_commits$)/
const MESSAGE_PREFIX_RE = /^(?:waymark_peers\.|updater\.(?:loader\.|notice\.|core\.diff|optional\.meta|optional\.diff|busy|minLoader|disabled|cancelled|rollback|failed|checking|loading|optionalEmpty)|combat\.(?:no_rotation|no_casting|acr_setting|timeline_diag_|timeline_repo_err_|timeline_repo_dir_|timeline_repo_effect_|timeline_repo_root|timeline_load_|timeline_script_|timeline_studio_|overview_popup_|overview_clickthrough|hub_panel_|drawer_not_applicable|drawer_modified_default|hotkey_tile_|overlay_gate_|overlay_hotkey_|overlay_drag_|queue_counts)|online_data\.(?:downloaded_at|checked_at|entry_count|cached_after|waiting|record_unavailable|no_)|ai\.[^.]+\.(?:opener\.|burst_mode\.|potion_cadence\.|harvest_moon_mode\.|debug\.))/

const FORBIDDEN_TERMS = [
  ['快捷键', '热键'],
  ['疾跑', '冲刺'],
  ['时间线', '时间轴'],
  ['卫月', 'Dalamud（或省略）'],
  ['轮换', '循环 / 战斗循环'],
  ['意念药', '爆发药'],
  ['意力药', '爆发药'],
  ['意力之宝药', '爆发药'],
  ['巧力药', '爆发药'],
  ['巧力之宝药', '爆发药'],
  ['刚力药', '爆发药'],
  ['灵巧爆发药', '爆发药'],
  ['力量药', '爆发药'],
  ['力量爆发药', '爆发药'],
  ['智力药', '爆发药'],
  ['智力爆发药', '爆发药'],
]

const FORBIDDEN_BOILERPLATE = [
  '启用战斗调度后，',
  '启用调度后，',
  '无需选择 ACR',
  '仍受框架爆发开关约束',
  '新配置默认',
  '总控开关（默认',
]

const FORBIDDEN_JARGON = [
  '位掩码',
  '上游原行为',
  'AcrStandardUiBuilder',
  'AcrTimelineView',
  'SettingQuery',
  'PriorityChain',
  'P-10',
  'P-11',
]

const PLACEHOLDER_RE = /\{\d+(?::[^}]*)?\}/g
const PAREN_NOTE_RE = /[（(]([^）)]{11,})[）)]/

function extractPlaceholders(value) {
  const matches = String(value).match(PLACEHOLDER_RE) || []
  return [...new Set(matches)].sort().join('|')
}

function isStyleExempt(key, isAcr) {
  if (isAcr && key.includes('.changelog.')) return true
  return /^(?:combat\.(?:diag_|why_|recap_)|command\.)/.test(key)
}

function isHintKey(key) {
  return key === 'dtr.tooltip' || HINT_KEY_RE.test(key) || HINT_PREFIX_RE.test(key)
}

function isLabelKey(key, value) {
  if (isHintKey(key)) return false
  if (MESSAGE_OR_OPTION_RE.test(key) || MESSAGE_PREFIX_RE.test(key)) return false
  if (/\{\d+(?::[^}]*)?\}/.test(value)) return false
  if (key.includes('.opener.') || key.includes('.opener_arcane.') || key.includes('.burst_mode.') || key.includes('.potion_cadence.') || key.includes('.harvest_moon_mode.')) return false
  if (key === 'about.tagline' || key === 'about.contributors_loading') return false
  return true
}

function readJsonFile(fullPath) {
  const raw = readFileSync(fullPath, 'utf8')
  const text = raw.charCodeAt(0) === 0xFEFF ? raw.slice(1) : raw
  return JSON.parse(text)
}

/**
 * 校验一组中英文 UI 文案对象，返回违规列表（每项形如 `label:key: reason`）。
 */
export function validateLocPair(label, zhObj, enObj, options = {}) {
  const isAcr = Boolean(options.isAcr)
  const errors = []

  if (!zhObj || typeof zhObj !== 'object' || Array.isArray(zhObj)) {
    return [`${label}:<root>: 中文 JSON 顶层必须是对象`]
  }
  if (!enObj || typeof enObj !== 'object' || Array.isArray(enObj)) {
    return [`${label}:<root>: 英文 JSON 顶层必须是对象`]
  }

  const zhKeys = Object.keys(zhObj)
  const enKeys = Object.keys(enObj)
  const zhKeySet = new Set(zhKeys)
  const enKeySet = new Set(enKeys)

  for (const key of zhKeys) {
    if (!enKeySet.has(key)) errors.push(`${label}:${key}: 缺少英文词条`)
  }
  for (const key of enKeys) {
    if (!zhKeySet.has(key)) errors.push(`${label}:${key}: 缺少中文词条`)
  }

  for (const key of zhKeys) {
    const zhVal = zhObj[key]
    if (typeof zhVal !== 'string' || !zhVal.trim()) {
      errors.push(`${label}:${key}: 中文词条为空或非字符串`)
      continue
    }
    const enVal = enObj[key]
    if (enKeySet.has(key)) {
      if (typeof enVal !== 'string' || !enVal.trim()) {
        errors.push(`${label}:${key}: 英文词条为空或非字符串`)
        continue
      }
      const zhPh = extractPlaceholders(zhVal)
      const enPh = extractPlaceholders(enVal)
      if (zhPh !== enPh) {
        errors.push(`${label}:${key}: 占位符不一致（zh=[${zhPh}] vs en=[${enPh}]）`)
      }
    }

    if (isStyleExempt(key, isAcr)) continue

    // 术语禁词（放行官方副本名「木人讨伐歼灭战」）
    const withoutTrialName = zhVal.replaceAll('木人讨伐歼灭战', '')
    if (withoutTrialName.includes('木人')) {
      errors.push(`${label}:${key}: 禁用词「木人」，请改用「训练假人」`)
    }
    for (const [bad, good] of FORBIDDEN_TERMS) {
      if (zhVal.includes(bad)) {
        errors.push(`${label}:${key}: 禁用词「${bad}」，请改用「${good}」`)
      }
    }

    // 反啰嗦套话与开发黑话
    for (const phrase of FORBIDDEN_BOILERPLATE) {
      if (zhVal.includes(phrase)) {
        errors.push(`${label}:${key}: 冗余套话「${phrase}」，请删去页面级重复前提`)
      }
    }
    for (const jargon of FORBIDDEN_JARGON) {
      if (zhVal.includes(jargon)) {
        errors.push(`${label}:${key}: 内部开发术语「${jargon}」，请改用玩家语言`)
      }
    }

    // 长度与结构护栏
    if (isHintKey(key)) {
      if (zhVal.length > 75) {
        errors.push(`${label}:${key}: 中文提示过长（${zhVal.length} > 75 字），请精炼`)
      }
      if (typeof enVal === 'string' && enVal.length > 220) {
        errors.push(`${label}:${key}: 英文提示过长（${enVal.length} > 220 字符），请精炼`)
      }
    } else if (isLabelKey(key, zhVal)) {
      if (zhVal.length > 30) {
        errors.push(`${label}:${key}: 中文标签过长（${zhVal.length} > 30 字），请把说明移到 *_hint`)
      }
      if (typeof enVal === 'string' && enVal.length > 60) {
        errors.push(`${label}:${key}: 英文标签过长（${enVal.length} > 60 字符），请把说明移到 *_hint`)
      }
      if (/[。；]/.test(zhVal)) {
        errors.push(`${label}:${key}: 控件标签含「。」或「；」，请将解释移到 *_hint`)
      }
      const parenMatch = zhVal.match(PAREN_NOTE_RE)
      if (parenMatch) {
        errors.push(`${label}:${key}: 控件标签括号说明过长（${parenMatch[1].length} > 10 字），请移到 *_hint`)
      }
    }
  }

  return errors
}

function collectLocTargets(repoRoot) {
  const targets = [
    {
      label: 'src/AEAssist4/Config/loc/zh-cn.json',
      zhPath: path.join(repoRoot, 'src/AEAssist4/Config/loc/zh-cn.json'),
      enPath: path.join(repoRoot, 'src/AEAssist4/Config/loc/en.json'),
      isAcr: false,
      type: 'pair',
    },
    {
      label: 'src/AEAssist4.Loader/Updater/loader-loc.json',
      filePath: path.join(repoRoot, 'src/AEAssist4.Loader/Updater/loader-loc.json'),
      isAcr: false,
      type: 'nested',
    },
  ]

  const acrSrcDir = path.join(repoRoot, 'acr/src')
  if (existsSync(acrSrcDir)) {
    const entries = readdirSync(acrSrcDir, { withFileTypes: true })
      .filter(d => d.isDirectory() && /^AEAssist\.ACR\..+AI$/.test(d.name))
      .sort((a, b) => a.name.localeCompare(b.name))
    for (const d of entries) {
      const zhPath = path.join(acrSrcDir, d.name, 'loc/zh-CN.json')
      const enPath = path.join(acrSrcDir, d.name, 'loc/en.json')
      if (existsSync(zhPath) || existsSync(enPath)) {
        targets.push({
          label: `acr/src/${d.name}/loc/zh-CN.json`,
          zhPath,
          enPath,
          isAcr: true,
          type: 'pair',
        })
      }
    }
  }

  const starterZh = path.join(repoRoot, 'templates/ExternalAcr/StarterAcr/loc/zh-CN.json')
  const starterEn = path.join(repoRoot, 'templates/ExternalAcr/StarterAcr/loc/en.json')
  if (existsSync(starterZh) || existsSync(starterEn)) {
    targets.push({
      label: 'templates/ExternalAcr/StarterAcr/loc/zh-CN.json',
      zhPath: starterZh,
      enPath: starterEn,
      isAcr: true,
      type: 'pair',
    })
  }

  return targets
}

/**
 * 从 C# 源码中提取静态字面量调用 `App.Loc("key")` 与 `_localization.Translate("key")`，
 * 跳过注释、字符字面量及非调用位置的普通/逐字/原始字符串字面量。
 */
export function extractHostLocKeyCalls(source) {
  const results = []
  const len = source.length
  let i = 0
  let line = 1

  const isIdentStart = ch => (ch >= 'a' && ch <= 'z') || (ch >= 'A' && ch <= 'Z') || ch === '_'
  const isIdentPart = ch => isIdentStart(ch) || (ch >= '0' && ch <= '9')

  const skipTrivia = () => {
    while (i < len) {
      const ch = source[i]
      if (ch === '\n') {
        line++
        i++
        continue
      }
      if (ch === ' ' || ch === '\t' || ch === '\r' || ch === '\f' || ch === '\v') {
        i++
        continue
      }
      if (ch === '/' && source[i + 1] === '/') {
        i += 2
        while (i < len && source[i] !== '\n') i++
        continue
      }
      if (ch === '/' && source[i + 1] === '*') {
        i += 2
        while (i < len && !(source[i] === '*' && source[i + 1] === '/')) {
          if (source[i] === '\n') line++
          i++
        }
        if (i < len) i += 2
        continue
      }
      break
    }
  }

  const readIdent = () => {
    const start = i
    while (i < len && isIdentPart(source[i])) i++
    return source.slice(start, i)
  }

  const skipStringOrChar = () => {
    const ch = source[i]
    if (ch === '\'') {
      i++
      while (i < len) {
        if (source[i] === '\\') {
          if (source[i + 1] === '\n') line++
          i += 2
          continue
        }
        if (source[i] === '\n') line++
        if (source[i] === '\'') {
          i++
          break
        }
        i++
      }
      return
    }

    // 处理 @"..."、$@"..."、@$"..." 逐字字符串
    if ((ch === '@' && source[i + 1] === '"')
      || ((ch === '$' && source[i + 1] === '@' && source[i + 2] === '"')
        || (ch === '@' && source[i + 1] === '$' && source[i + 2] === '"'))) {
      i += ch === '@' && source[i + 1] === '"' ? 2 : 3
      while (i < len) {
        if (source[i] === '\n') line++
        if (source[i] === '"') {
          if (source[i + 1] === '"') {
            i += 2
            continue
          }
          i++
          break
        }
        i++
      }
      return
    }

    // 处理原始字符串字面量 """..."""（含可选前缀 $）
    if (ch === '"' || (ch === '$' && source[i + 1] === '"')) {
      let quoteStart = ch === '$' ? i + 1 : i
      let quoteCount = 0
      while (quoteStart + quoteCount < len && source[quoteStart + quoteCount] === '"') {
        quoteCount++
      }
      if (quoteCount >= 3) {
        i = quoteStart + quoteCount
        while (i < len) {
          if (source[i] === '\n') line++
          if (source[i] === '"') {
            let run = 0
            while (i + run < len && source[i + run] === '"') run++
            i += run
            if (run >= quoteCount) break
            continue
          }
          i++
        }
        return
      }

      // 普通或插值双引号字符串
      i = quoteStart + 1
      while (i < len) {
        if (source[i] === '\\') {
          if (source[i + 1] === '\n') line++
          i += 2
          continue
        }
        if (source[i] === '\n') line++
        if (source[i] === '"') {
          i++
          break
        }
        i++
      }
    }
  }

  let prevDot = false
  while (i < len) {
    const ch = source[i]
    if (ch === '\n') {
      line++
      i++
      continue
    }
    if (ch === ' ' || ch === '\t' || ch === '\r' || ch === '\f' || ch === '\v') {
      i++
      continue
    }
    if (ch === '/' && (source[i + 1] === '/' || source[i + 1] === '*')) {
      skipTrivia()
      continue
    }
    if (ch === '\'' || ch === '"'
      || (ch === '@' && (source[i + 1] === '"' || (source[i + 1] === '$' && source[i + 2] === '"')))
      || (ch === '$' && (source[i + 1] === '"' || (source[i + 1] === '@' && source[i + 2] === '"')))) {
      skipStringOrChar()
      prevDot = false
      continue
    }

    if (isIdentStart(ch)) {
      const idLine = line
      const id = readIdent()
      const isCandidate = !prevDot && (id === 'App' || id === '_localization')
      prevDot = false
      if (!isCandidate) continue

      const savedIndex = i
      const savedLine = line
      skipTrivia()
      if (source[i] !== '.') {
        i = savedIndex
        line = savedLine
        continue
      }
      i++
      skipTrivia()
      const expectedMember = id === 'App' ? 'Loc' : 'Translate'
      const member = readIdent()
      if (member !== expectedMember) {
        i = savedIndex
        line = savedLine
        continue
      }
      skipTrivia()
      if (source[i] !== '(') {
        i = savedIndex
        line = savedLine
        continue
      }
      i++
      skipTrivia()
      if (source[i] === '"' && !(source[i + 1] === '"' && source[i + 2] === '"')) {
        const keyStart = i + 1
        let j = keyStart
        let escaped = false
        while (j < len && source[j] !== '"' && source[j] !== '\n') {
          if (source[j] === '\\') {
            escaped = true
            break
          }
          j++
        }
        if (!escaped && j < len && source[j] === '"') {
          const key = source.slice(keyStart, j)
          const afterQuote = j + 1
          i = afterQuote
          skipTrivia()
          if (key.length > 0 && (source[i] === ',' || source[i] === ')')) {
            results.push({ key, line: idLine, callee: `${id}.${expectedMember}` })
            continue
          }
        }
      }
      i = savedIndex
      line = savedLine
      continue
    }

    prevDot = ch === '.'
    i++
  }

  return results
}

function collectCsFiles(rootDir) {
  const files = []
  const stack = [rootDir]
  while (stack.length > 0) {
    const dir = stack.pop()
    for (const entry of readdirSync(dir, { withFileTypes: true })) {
      const fullPath = path.join(dir, entry.name)
      if (entry.isDirectory()) {
        if (entry.name === 'bin' || entry.name === 'obj') continue
        stack.push(fullPath)
      } else if (entry.isFile() && entry.name.endsWith('.cs')) {
        files.push(fullPath)
      }
    }
  }
  files.sort((a, b) => a.localeCompare(b))
  return files
}

/**
 * 扫描 `src/AEAssist4` 下全部 `.cs` 文件中的静态 `App.Loc("key")` 与 `_localization.Translate("key")` 引用，
 * 校验每个键均存在于宿主 `zh-cn.json` 与 `en.json` 中。
 */
export function validateHostLocKeyReferences(repoRoot, zhObj, enObj) {
  const coreRoot = path.join(repoRoot, 'src/AEAssist4')
  if (!existsSync(coreRoot)) return []
  if (!zhObj || typeof zhObj !== 'object' || Array.isArray(zhObj)) return []
  if (!enObj || typeof enObj !== 'object' || Array.isArray(enObj)) return []

  const zhKeys = new Set(Object.keys(zhObj))
  const enKeys = new Set(Object.keys(enObj))
  const errors = []

  for (const filePath of collectCsFiles(coreRoot)) {
    const relPath = path.relative(repoRoot, filePath).replaceAll('\\', '/')
    const source = readFileSync(filePath, 'utf8')
    const calls = extractHostLocKeyCalls(source)
    for (const call of calls) {
      if (!zhKeys.has(call.key)) {
        errors.push(`${relPath}:${call.line}: ${call.callee}("${call.key}") 缺少中文词条 (src/AEAssist4/Config/loc/zh-cn.json)`)
      }
      if (!enKeys.has(call.key)) {
        errors.push(`${relPath}:${call.line}: ${call.callee}("${call.key}") 缺少英文词条 (src/AEAssist4/Config/loc/en.json)`)
      }
    }
  }

  return errors
}

/**
 * 扫描仓库内全部 UI 本地化文件并返回检查统计与违规列表。
 */
export function checkRepoUiCopy(repoRoot = process.cwd()) {
  const targets = collectLocTargets(repoRoot)
  const errors = []

  for (const t of targets) {
    try {
      if (t.type === 'nested') {
        if (!existsSync(t.filePath)) {
          errors.push(`${t.label}:<file>: 文件不存在`)
          continue
        }
        const data = readJsonFile(t.filePath)
        errors.push(...validateLocPair(t.label, data['zh-cn'], data['en'], { isAcr: t.isAcr }))
      } else {
        if (!existsSync(t.zhPath)) {
          errors.push(`${t.label}:<file>: 缺少中文文件 ${t.zhPath}`)
          continue
        }
        if (!existsSync(t.enPath)) {
          errors.push(`${t.label}:<file>: 缺少英文文件 ${t.enPath}`)
          continue
        }
        const zhObj = readJsonFile(t.zhPath)
        const enObj = readJsonFile(t.enPath)
        errors.push(...validateLocPair(t.label, zhObj, enObj, { isAcr: t.isAcr }))
        if (t.label === 'src/AEAssist4/Config/loc/zh-cn.json') {
          errors.push(...validateHostLocKeyReferences(repoRoot, zhObj, enObj))
        }
      }
    } catch (err) {
      errors.push(`${t.label}:<json>: JSON 解析失败：${err.message}`)
    }
  }

  return { fileCount: targets.length, errors }
}

const isMain = process.argv[1] && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)
if (isMain) {
  const repoRoot = path.resolve(path.dirname(fileURLToPath(import.meta.url)), '..')
  const { fileCount, errors } = checkRepoUiCopy(repoRoot)
  if (errors.length > 0) {
    console.error(`UI 文案校验失败（扫描 ${fileCount} 组文件，发现 ${errors.length} 处问题）：`)
    for (const err of errors) {
      console.error(`  ${err}`)
    }
    console.error(`规范与模板见 ${GUIDE_REF}`)
    process.exitCode = 1
  } else {
    console.log(`UI 文案校验通过（扫描 ${fileCount} 组本地化文件，0 问题）。`)
  }
}
