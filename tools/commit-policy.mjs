import { execFileSync } from 'node:child_process'

// 提交校验和日志生成共用字典。旧范围只用于读取历史，不接受为新提交。
const jobs = {
  pld: '骑士', war: '战士', drk: '暗黑骑士', gnb: '绝枪战士', whm: '白魔法师', sch: '学者',
  ast: '占星术士', sge: '贤者', mnk: '武僧', drg: '龙骑士', nin: '忍者', sam: '武士',
  rpr: '钐镰客', vpr: '蝰蛇剑士', brd: '吟游诗人', mch: '机工士', dnc: '舞者',
  blm: '黑魔法师', smn: '召唤师', rdm: '赤魔法师', pct: '绘灵法师', blu: '青魔法师', bst: '驯兽师',
}
const modules = {
  ui: '界面', core: '核心框架', combat: '战斗系统', acr: '职业循环', target: '自动选敌',
  mitigation: '自动减伤', timeline: '时间轴', automation: '自动功能', loader: '启动器',
  settings: '插件设置', home: '首页', actions: '共通技能', jobs: '职业数据', online: '在线数据',
  mechanics: '机制求解', dutyflow: '副本流程', scripting: '脚本引擎',
}
const enAreaNames = {
  pld: 'Paladin', war: 'Warrior', drk: 'Dark Knight', gnb: 'Gunbreaker', whm: 'White Mage', sch: 'Scholar',
  ast: 'Astrologian', sge: 'Sage', mnk: 'Monk', drg: 'Dragoon', nin: 'Ninja', sam: 'Samurai',
  rpr: 'Reaper', vpr: 'Viper', brd: 'Bard', mch: 'Machinist', dnc: 'Dancer',
  blm: 'Black Mage', smn: 'Summoner', rdm: 'Red Mage', pct: 'Pictomancer', blu: 'Blue Mage', bst: 'Beastmaster',
  ui: 'UI', core: 'Core', combat: 'Combat', acr: 'ACR', target: 'Target',
  mitigation: 'Mitigation', timeline: 'Timeline', automation: 'Automation', loader: 'Loader',
  settings: 'Settings', home: 'Home', actions: 'Actions', jobs: 'Jobs', online: 'Online Data',
  mechanics: 'Mechanics', dutyflow: 'Duty Flow', scripting: 'Scripting',
}
const internal = ['release', 'build', 'test', 'ui-test', 'ci', 'dev', 'debug', 'tools', 'bench', 'gate',
  'workflow', 'trainer', 'repo', 'docs', 'simulator', 'contracts', 'analyzers']
const legacy = { 'target-selector': 'target', targeting: 'target', bard: 'brd', viper: 'vpr', warrior: 'war' }
const groups = { feat: 'feature', improve: 'improvement', perf: 'improvement', balance: 'job', fix: 'fix' }
const types = [...Object.keys(groups), 'refactor', 'docs', 'test', 'build', 'ci', 'chore', 'style']
export const containsChinese = text => /\p{Script=Han}/u.test(text)
const vague = /^(?:修复|优化|调整|修改|新增|更新)(?:了)?(?:一些|若干|部分|相关)?(?:问题|功能|参数|代码|内容|细节|错误|bug)?[。.!！]?$/i
const vagueEn = /^(?:fix|fixed|update|updated|improve|improved|optimiz(?:e|ed)|adjust|adjusted|change|changed|add|added)(?:\s+(?:some|a\s+few|several|various|related|minor))?(?:\s+(?:bugs?|issues?|things?|stuff|code|changes?|details?|features?|logic|behavior))?[.!]?$/i

const hasEnPrefix = (english, scope) => {
  const lower = english.toLowerCase()
  if (lower.startsWith(`${scope}:`)) return true
  const displayName = enAreaNames[scope]
  return Boolean(displayName && lower.startsWith(`${displayName.toLowerCase()}:`))
}

// 单次解析提供校验结果和可展示内容。宽松解析只服务历史/本地预览，提交/PR 门禁要求 errors 为空。
export function parseCommit(message) {
  const errors = []
  let bomReported = false
  if (message.startsWith('\uFEFF')) {
    errors.push('提交信息不得包含 UTF-8 BOM')
    bomReported = true
  }
  const [subject, ...body] = message.replace(/^\uFEFF/, '').replaceAll('\r\n', '\n').trim().split('\n')
  const revert = /^Revert "(.+)"$/.exec(subject)
  const titleSubject = revert ? revert[1] : subject
  const title = /^([a-z]+)\(([a-z][a-z0-9-]*)\)!?: (\S.*)$/.exec(titleSubject)
  if (!revert) {
    if (!title) errors.push('标题格式应为 type(scope): 中文描述，例如 fix(ui): 修复窗口重开后位置偏移的问题')
    else {
      if (!types.includes(title[1])) errors.push(`无效类型，可选：${types.join(', ')}`)
      if (Object.hasOwn(legacy, title[2])) errors.push(`旧范围 ${title[2]} 已停用，请改用 ${legacy[title[2]]}`)
      if (title[1] === 'balance' && !Object.hasOwn(jobs, title[2]) && !['acr', 'jobs'].includes(title[2]))
        errors.push('balance 仅用于职业缩写、acr 或 jobs 范围')
      if (!containsChinese(title[3])) errors.push('标题描述须包含中文')
      if (vague.test(title[3])) errors.push('请明确说明改动对象和效果，避免“修复一些问题”等空泛标题')
    }
  }
  const zh = [], en = []
  for (const rawLine of body) {
    if (rawLine.startsWith('\uFEFF') && !bomReported) {
      errors.push('提交信息不得包含 UTF-8 BOM')
      bomReported = true
    }
    const line = rawLine.replace(/^\uFEFF/, '')
    if (!/^\s*release[- ]notes?\b/i.test(line)) continue
    const field = /^Release-Note(-en)?: (\S.*)$/.exec(line.trimEnd())
    if (!field) errors.push('说明须单独成行，格式为 Release-Note: 中文说明 或 Release-Note-en: English text')
    else (field[1] ? en : zh).push(field[2])
  }
  if (zh.includes('skip')) {
    if (zh.length !== 1 || en.length) errors.push('Release-Note: skip 不能与其他说明并用')
    return { errors, notes: [] }
  }

  const [, rawType, rawScope, text] = title ?? /^([a-z]+|改善|修复|新增)(?:\(([^)]+)\))?!?[:：]\s*(.+)$/i.exec(titleSubject) ?? []
  const type = ({ 改善: 'improve', 修复: 'fix', 新增: 'feat' })[rawType] ?? rawType?.toLowerCase()
  const key = rawScope?.toLowerCase()
  const scope = Object.hasOwn(legacy, key) ? legacy[key] : key
  const job = Object.hasOwn(jobs, scope)
  const category = job || type === 'balance' ? 'job' : Object.hasOwn(groups, type) ? groups[type] : 'improvement'
  const isDefaultPublic = !revert && Object.hasOwn(groups, type) && !internal.includes(scope)

  if (zh.length > 0) {
    if (zh.some(t => !containsChinese(t) || vague.test(t))) errors.push('Release-Note 须为具体的中文用户说明')
    if (en.length !== zh.length) errors.push('每条 Release-Note 均须提供对应的英文说明 Release-Note-en')
  } else if (isDefaultPublic) {
    if (text) zh.push(text.replace(/[。.]$/, '') + '。')
    if (en.length === 0) errors.push('面向用户的公开提交须附带英文说明 Release-Note-en: ...（不对外展示请写 Release-Note: skip）')
    else if (en.length > 1) errors.push('仅省略 Release-Note 时只能写 1 条 Release-Note-en；多条变更请用 Release-Note 与 Release-Note-en 逐条配对')
  } else {
    if (en.length > 0) errors.push('内部或回退提交提供英文说明时，须同时提供对应数量的中文 Release-Note')
    return { errors, notes: [] }
  }

  if (en.some(t => containsChinese(t))) errors.push('Release-Note-en 不得包含中文')
  if (en.some(t => !/[A-Za-z]/.test(t) || vagueEn.test(t))) errors.push('Release-Note-en 须为具体的英文用户说明')

  const area = job ? jobs[scope] : Object.hasOwn(modules, scope) ? modules[scope] : null
  const notes = zh.map((value, i) => {
    const chinese = area && !value.startsWith(area + '：') ? `${area}：${value}` : value
    const validEnglish = en[i] && !containsChinese(en[i]) ? en[i] : ''
    const english = !validEnglish
      ? ''
      : area && !hasEnPrefix(validEnglish, scope)
        ? `${scope.toUpperCase()}: ${validEnglish}`
        : validEnglish
    return { category, zh: chinese, en: english }
  })
  return { errors, notes }
}

// Git 用 NUL 分隔哈希和完整提交信息，正文中的换行和标点不会被误当作提交分隔符。
export function collectNotes(repo, base, head, strict, onWarning) {
  const fields = execFileSync('git', ['log', '--no-merges', '-z', '--format=%H%x00%B', `${base}..${head}`, '--'],
    { cwd: repo, encoding: 'utf8', windowsHide: true, maxBuffer: 16 * 1024 * 1024 }).split('\0')
  const notes = [], errors = []
  for (let i = 0; i + 1 < fields.length; i += 2) {
    const parsed = parseCommit(fields[i + 1])
    if (parsed.errors.length) {
      const detail = `${fields[i].slice(0, 10)}: ${parsed.errors.join('；')}`
      if (strict) errors.push(detail)
      else if (typeof onWarning === 'function') onWarning(detail)
    }
    notes.push(...parsed.notes)
  }
  if (errors.length) throw new Error(errors.join('\n') + '\n参见 CONTRIBUTING.md。')
  return notes
}
