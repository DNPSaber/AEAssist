import assert from 'node:assert/strict'
import { execFileSync } from 'node:child_process'
import { chmodSync, copyFileSync, mkdirSync, mkdtempSync, readFileSync, rmSync, writeFileSync } from 'node:fs'
import { tmpdir } from 'node:os'
import { dirname, join, resolve } from 'node:path'
import { test } from 'node:test'
import { fileURLToPath } from 'node:url'
import { collectNotes, parseCommit } from './commit-policy.mjs'
import { formatMarkdown, generate, keepRecentReleases } from './generate-release-notes.mjs'

// 临时 Git 操作不得使用调用方（如 Git Hook）的索引、工作树或分支。
for (const key of ['GIT_DIR', 'GIT_WORK_TREE', 'GIT_INDEX_FILE', 'GIT_COMMON_DIR', 'GIT_OBJECT_DIRECTORY', 'GIT_ALTERNATE_OBJECT_DIRECTORIES'])
  delete process.env[key]

const root = fileURLToPath(new URL('../', import.meta.url))
const parse = message => {
  const { notes, errors } = parseCommit(message)
  assert.deepEqual(errors, [])
  return notes
}

test('public titles are labelled and categorized; internal changes and bodies stay private', () => {
  for (const [subject, category, zh, en] of [
    ['feat(ui): 支持调整图标\n\ninternal details\nRelease-Note-en: Support resizing icons.', 'feature', '界面：支持调整图标。', 'UI: Support resizing icons.'],
    ['fix(whm): 避免重复治疗。\n\nRelease-Note-en: Avoid duplicate healing.', 'job', '白魔法师：避免重复治疗。', 'WHM: Avoid duplicate healing.'],
    ['fix(whm): 避免重复治疗。\n\nRelease-Note-en: White Mage: Avoid duplicate healing.', 'job', '白魔法师：避免重复治疗。', 'White Mage: Avoid duplicate healing.'],
    ['fix(target): 修复选敌延迟\n\nRelease-Note-en: Fix targeting delay.', 'fix', '自动选敌：修复选敌延迟。', 'TARGET: Fix targeting delay.'],
    ['perf(core): 降低内存占用\n\nRelease-Note-en: Reduce memory usage.', 'improvement', '核心框架：降低内存占用。', 'CORE: Reduce memory usage.'],
    ['improve(settings): 简化布局\n\nRelease-Note-en: Simplify settings layout.', 'improvement', '插件设置：简化布局。', 'SETTINGS: Simplify settings layout.'],
    ['balance(acr): 调整爆发时机\n\nRelease-Note-en: Adjust burst timing.', 'job', '职业循环：调整爆发时机。', 'ACR: Adjust burst timing.'],
    ['feat(bst): 支持驯兽师\n\nRelease-Note-en: Add Beastmaster support.', 'job', '驯兽师：支持驯兽师。', 'BST: Add Beastmaster support.'],
  ]) {
    const notes = parse(subject)
    assert.equal(notes.length, 1)
    assert.equal(notes[0].category, category)
    assert.equal(notes[0].zh, zh)
    assert.equal(notes[0].en, en)
  }
  for (const type of ['chore', 'docs', 'test', 'ci', 'build', 'style', 'refactor'])
    assert.deepEqual(parse(`${type}(ui): 调整内部结构`), [])
  assert.deepEqual(parse('docs(macos): 增加 macOS 开发指引并修正跨平台构建路径'), [])
  assert.deepEqual(parse('feat(updater): 支持断点续传\n\nRelease-Note-en: Support resumable downloads.'), [
    { category: 'feature', zh: '支持断点续传。', en: 'Support resumable downloads.' },
  ])
  assert.deepEqual(parse('fix(build): 修复打包路径'), [])
  assert.deepEqual(parse('fix(ui): 调整内部结构\n\nRelease-Note: skip'), [])
  assert.deepEqual(parse('Revert "fix(target): PvP 中敌方玩家被误判为友方，敌对目标请求被拒"'), [])
  assert.deepEqual(parse('Revert "fix(target): PvP 中敌方玩家被误判为友方，敌对目标请求被拒"\n\nRelease-Note: 暂时回退选敌调整\nRelease-Note-en: Temporarily revert targeting change.'), [
    { category: 'fix', zh: '自动选敌：暂时回退选敌调整', en: 'TARGET: Temporarily revert targeting change.' },
  ])
})

test('multi-line bilingual notes override the title and preserve pairing', () => {
  const notes = parse('refactor(ui): 重构尺寸计算\r\n\r\nRelease-Note: 可以调整大小\r\nRelease-Note: 可以重置大小\r\nRelease-Note-en: Resize\r\nRelease-Note-en: Reset')
  assert.deepEqual(notes.map(n => [n.zh, n.en]), [['界面：可以调整大小', 'UI: Resize'], ['界面：可以重置大小', 'UI: Reset']])
  assert.equal(parse('fix(brd): 修复技能判断\n\nRelease-Note: 吟游诗人：修复歌曲中断\nRelease-Note-en: Fix song interruption.')[0].zh, '吟游诗人：修复歌曲中断')
})

test('reject malformed titles and ambiguous release trailers; historical aliases remain readable', () => {
  for (const message of ['Merge branch', 'fix: 缺少范围', 'feat(bard): 支持新歌曲\n\nRelease-Note-en: Support new song.', 'fix(mch,ui): 范围错误',
    'balance(ui): 更改界面布局', 'other(ui): 类型错误', 'fix(ui): 修复一些问题\n\nRelease-Note-en: Fix window layout.', 'fix(ui): invalid\n\nRelease-Note-en: Fix window layout.', 'fix(ui):缺少空格',
    'feat(ui): 支持调整图标\n\nRelease-Note:', 'feat(ui): 支持调整图标\n\nRelease-Note: skip\nRelease-Note: 同时说明\nRelease-Note-en: Also describe.',
    'feat(ui): 支持调整图标', 'refactor(ui): 内部重构\n\nRelease-Note-en: Hello', 'fix(ui): 修复显示\n\nRelease-Notes: 错字',
    'fix(ui): 修复显示\n\nRelease-Note: 第一条\nRelease-Note: 第二条\nRelease-Note-en: Only one',
    'fix(ui): 修复显示\n\nRelease-Note: 中文说明',
    'fix(ui): 修复显示\n\nRelease-Note-en: Fix display 中文',
    'fix(ui): 修复显示\n\nRelease-Note-en: fix some bugs',
    'fix(ui): 修复显示\n\nRelease-Note-en: First line.\nRelease-Note-en: Second line.'])
    assert.ok(parseCommit(message).errors.length, message)
  const legacyParsed = parseCommit('fix(bard): 旧版歌曲修正')
  assert.equal(legacyParsed.notes[0].zh, '吟游诗人：旧版歌曲修正。')
  assert.equal(legacyParsed.notes[0].en, '')

  const bomBodyParsed = parseCommit('fix(combat): 修复法系醒梦判定\n\n\uFEFFRelease-Note: 修正法系职能判定。\nRelease-Note-en: Fix caster role detection.')
  assert.ok(bomBodyParsed.errors.some(err => err.includes('BOM')))
  assert.deepEqual(bomBodyParsed.notes, [
    { category: 'fix', zh: '战斗系统：修正法系职能判定。', en: 'COMBAT: Fix caster role detection.' },
  ])
})

function repository(t) {
  const parent = resolve(tmpdir())
  const repo = mkdtempSync(join(parent, 'aeassist-notes-'))
  t.after(() => {
    assert.equal(dirname(resolve(repo)), parent)
    rmSync(repo, { recursive: true, force: true })
  })
  const git = (...args) => execFileSync('git', ['-c', 'user.name=Test', '-c', 'user.email=test@example.invalid',
    '-c', 'commit.gpgsign=false', ...args], { cwd: repo, encoding: 'utf8', windowsHide: true, stdio: 'pipe' }).trim()
  git('init', '-q', '-b', 'main')
  git('config', 'core.hooksPath', '.githooks')
  return { repo, git, commit: message => git('commit', '--allow-empty', '-qm', message) }
}

test('the actual Git hook checks editor templates, normal commits, auto-bumps and merges', t => {
  const { repo, git, commit } = repository(t)
  for (const dir of ['.githooks', 'tools']) mkdirSync(join(repo, dir))
  for (const file of ['.githooks/commit-msg', 'tools/check-commits.mjs', 'tools/commit-policy.mjs'])
    copyFileSync(join(root, file), join(repo, file))
  chmodSync(join(repo, '.githooks/commit-msg'), 0o755)
  assert.throws(() => commit('fix(ui): 修复问题'), /明确说明/)
  assert.throws(() => commit('Merge branch'), /标题格式/)
  commit('chore(release): 递增下一次发布版本号')
  const base = git('rev-parse', 'HEAD')
  git('switch', '-qc', 'topic')
  commit('feat(ui): 新增窗口入口\n\n# Release-Note: skip\nRelease-Note-en: Add a window entry point.')
  git('switch', '-q', 'main')
  git('merge', '--no-ff', '-qm', 'Merge branch', 'topic')
  assert.equal(collectNotes(repo, base, 'HEAD', true).length, 1)
  const cli = () => execFileSync(process.execPath, [join(repo, 'tools/check-commits.mjs'), '--range', base,
    git('rev-parse', 'HEAD')], { cwd: repo, encoding: 'utf8', stdio: 'pipe' })
  assert.match(cli(), /检查通过/)
  git('commit', '--allow-empty', '--no-verify', '-qm', 'bad message')
  assert.throws(cli, /标题格式/)
})

test('merges, release boundaries, sorting, deduplication and strict checks only for unpublished commits', t => {
  const { repo, git, commit } = repository(t)
  const path = join(repo, 'version.json')
  const bump = version => {
    writeFileSync(path, JSON.stringify({ version }))
    git('add', 'version.json')
    commit('chore(release): 递增下一次发布版本号')
  }
  bump('1.0.9')
  const seed = { through: git('rev-parse', 'HEAD'), releases: { '1.0.8': [] } }
  git('switch', '-qc', 'topic')
  commit('feat(ui): 新增图标')
  commit('feat(ui): 新增图标')
  commit('old unstructured message')
  git('switch', '-q', 'main')
  git('merge', '--no-ff', '-qm', 'Merge branch', 'topic')
  bump('1.0.10')
  commit('fix(ui): 只在新版本出现\n\nRelease-Note-en: Show only in the new version.')
  commit('feat(ui): 新增日志页\n\nRelease-Note-en: Add release notes page.')
  commit('balance(brd): 调整歌曲顺序\n\nRelease-Note-en: Adjust song order.')
  commit('improve(settings): 简化设置\n\nRelease-Note-en: Simplify settings layout.')
  const result = generate(repo, path, seed, true)
  assert.deepEqual(result['1.0.8'], [])
  assert.deepEqual(result['1.0.9'].map(x => x.zh), ['界面：新增图标。'])
  assert.deepEqual(result['1.0.10'].map(x => x.category), ['feature', 'improvement', 'job', 'fix'])
  assert.deepEqual(generate(repo, path, seed, true), result)
  commit('bad commit')
  const warnings = []
  const withBadCommit = generate(repo, path, seed, true, { onWarning: message => warnings.push(message) })
  assert.deepEqual(withBadCommit, result)
  assert.equal(warnings.length, 1)
  assert.match(warnings[0], /标题格式/)
  assert.throws(() => generate(repo, path, { ...seed, through: 'missing' }, true))
})

test('a shallow checkout can build locally but cannot supply a release preview', t => {
  const { repo, git, commit } = repository(t)
  const path = join(repo, 'version.json')
  writeFileSync(path, JSON.stringify({ version: '1.0.3' }))
  git('add', 'version.json')
  commit('chore(release): 设置版本基线')
  const seed = { through: git('rev-parse', 'HEAD'), releases: { '1.0.2': [] } }
  commit('fix(core): 修复设置保存失败')
  // 在临时仓库标记浅边界，基线即使存在，发布也必须拒绝残缺的历史。
  writeFileSync(join(repo, '.git', 'shallow'), seed.through + '\n')
  assert.equal(generate(repo, path, seed)['1.0.3'].length, 1)
  assert.throws(() => generate(repo, path, seed, true), /full Git history/)
})

test('schemaVersion 2 migrates cleanly from v1 and tracks regular and small releases by next version', t => {
  const { repo, git, commit } = repository(t)
  const path = join(repo, 'version.json')
  const writeVersion = (doc, msg = 'chore(release): 更新发布版本号') => {
    writeFileSync(path, JSON.stringify(doc))
    git('add', 'version.json')
    commit(msg)
  }
  writeVersion({ schemaVersion: 1, version: '1.0.9' }, 'chore(release): 递增下一次发布版本号')
  const seed = { through: git('rev-parse', 'HEAD'), releases: { '1.0.8': [] } }
  commit('feat(ui): 迁移前新增功能')
  // 从 v1(1.0.9) 一次性迁移到 v2(1.0.8)：不吞掉尚未发布的提交。
  writeVersion({ schemaVersion: 2, version: '1.0.8' }, 'chore(release): 切换版本文件到已发布语义')
  commit('fix(core): 迁移后修复核心问题')
  const beforeRelease = generate(repo, path, seed, true)
  assert.deepEqual(beforeRelease['1.1.0'].map(x => x.zh), ['界面：迁移前新增功能。', '核心框架：迁移后修复核心问题。'])
  assert.equal(beforeRelease['1.0.9'], undefined)
  const smallPreview = generate(repo, path, seed, true, { bump: 'patch' })
  assert.deepEqual(smallPreview['1.0.9'].map(x => x.zh), ['界面：迁移前新增功能。', '核心框架：迁移后修复核心问题。'])

  // 常规发布 1.1.0 后写回 version.json = 1.1.0
  writeVersion({ schemaVersion: 2, version: '1.1.0' }, 'chore(release): 更新发布版本号为 1.1.0')
  commit('fix(whm): 常规发布后的小改动')
  const afterSmall = generate(repo, path, seed, true, { bump: 'patch' })
  assert.deepEqual(afterSmall['1.1.0'].map(x => x.zh), ['界面：迁移前新增功能。', '核心框架：迁移后修复核心问题。'])
  assert.deepEqual(afterSmall['1.1.1'].map(x => x.zh), ['白魔法师：常规发布后的小改动。'])

  // 小版本发布 1.1.1 后，下一次常规发布应为 1.2.0
  writeVersion({ schemaVersion: 2, version: '1.1.1' }, 'chore(release): 更新发布版本号为 1.1.1')
  commit('feat(settings): 支持新选项')
  const nextRegular = generate(repo, path, seed, true, { bump: 'minor' })
  assert.deepEqual(nextRegular['1.1.1'].map(x => x.zh), ['白魔法师：常规发布后的小改动。'])
  assert.deepEqual(nextRegular['1.2.0'].map(x => x.zh), ['插件设置：支持新选项。'])

  const explicit = generate(repo, path, seed, true, { explicitVersion: '2.0.0' })
  assert.deepEqual(explicit['2.0.0'].map(x => x.zh), ['插件设置：支持新选项。'])

  // 重新按显式版本号导出已发布的 v2 版本时，不应被空的 start..HEAD 区间覆盖。
  const reexported = generate(repo, path, seed, true, { explicitVersion: '1.1.1' })
  assert.deepEqual(reexported['1.1.1'].map(x => x.zh), ['白魔法师：常规发布后的小改动。'])
})

test('formatMarkdown groups categories for Discord and --markdown exports cleanly', t => {
  const md = formatMarkdown('1.3.0', [
    { category: 'fix', zh: '自动选敌：修复延迟。', en: 'fix' },
    { category: 'feature', zh: '战斗系统：新增开关。', en: 'feat' },
    { category: 'feature', zh: '支持断点续传。', en: 'resume' },
  ])
  assert.equal(md, [
    '## AEAssist4 v1.3.0 更新日志',
    '',
    '### ✨ 新增功能',
    '- **战斗系统**：新增开关。',
    '- 支持断点续传。',
    '',
    '### 🐛 问题修复',
    '- **自动选敌**：修复延迟。',
    '',
  ].join('\n'))
  assert.equal(formatMarkdown('1.3.1', []), '## AEAssist4 v1.3.1 更新日志\n\n本次为常规维护与内部优化更新。\n')

  const { repo, git, commit } = repository(t)
  const toolsDir = join(repo, 'tools')
  mkdirSync(toolsDir, { recursive: true })
  for (const file of ['tools/generate-release-notes.mjs', 'tools/commit-policy.mjs']) {
    copyFileSync(join(root, file), join(repo, file))
  }
  const versionPath = join(repo, 'version.json')
  writeFileSync(versionPath, JSON.stringify({ schemaVersion: 2, version: '1.2.0' }))
  git('add', 'version.json')
  commit('chore(release): 更新发布版本号为 1.2.0')
  const through = git('rev-parse', 'HEAD')
  writeFileSync(join(toolsDir, 'release-notes.seed.json'), JSON.stringify({
    schemaVersion: 1,
    through,
    releases: { '1.2.0': [] },
  }))
  git('add', 'tools/release-notes.seed.json')
  commit('fix(target): 修复选敌延迟')

  const tempDir = mkdtempSync(join(resolve(tmpdir()), 'aeassist-md-'))
  t.after(() => rmSync(tempDir, { recursive: true, force: true }))
  const outFile = join(tempDir, 'nested', 'ReleaseNotes-1.3.0.md')
  const script = join(toolsDir, 'generate-release-notes.mjs')
  // Untranslated commit fails --check.
  assert.throws(() => execFileSync(process.execPath, [script, versionPath, '--check', '--version', '1.3.0', '--markdown', outFile], {
    cwd: repo, encoding: 'utf8', stdio: 'pipe',
  }), /缺少纯英文翻译/)

  // Adding enOverrides makes --check succeed and produces pure English markdown.
  writeFileSync(join(toolsDir, 'release-notes.seed.json'), JSON.stringify({
    schemaVersion: 1,
    through,
    releases: { '1.2.0': [] },
    enOverrides: { '自动选敌：修复选敌延迟。': 'TARGET: Fix targeting delay.' },
  }))
  git('add', 'tools/release-notes.seed.json')
  commit('chore(release): 补充英文更新日志')

  const checkOut = execFileSync(process.execPath, [script, versionPath, '--check', '--version', '1.3.0', '--markdown', outFile], {
    cwd: repo, encoding: 'utf8', stdio: 'pipe',
  })
  assert.match(checkOut, /v1\.3\.0 · \d+ 条更新说明/)
  assert.match(checkOut, /已导出更新日志（Markdown）：/)
  const fileContent = readFileSync(outFile, 'utf8')
  assert.match(fileContent, /^## AEAssist4 v1\.3\.0 更新日志\n/)

  const stdoutMd = execFileSync(process.execPath, [script, versionPath, '--version', '1.3.0', '--markdown', '-'], {
    cwd: repo, encoding: 'utf8', stdio: 'pipe',
  })
  assert.equal(stdoutMd, fileContent)

  const enStdout = execFileSync(process.execPath, [script, versionPath, '--version', '1.3.0', '--lang', 'en', '--markdown', '-'], {
    cwd: repo, encoding: 'utf8', stdio: 'pipe',
  })
  assert.match(enStdout, /^## AEAssist4 v1\.3\.0 Release Notes\n/)
  assert.match(enStdout, /- \*\*TARGET\*\*: Fix targeting delay\./)
  assert.ok(!/\p{Script=Han}/u.test(enStdout))
})

test('generate applies enOverrides and rejects invalid or Chinese enOverrides', t => {
  const { repo, git, commit } = repository(t)
  const path = join(repo, 'version.json')
  writeFileSync(path, JSON.stringify({ schemaVersion: 2, version: '1.0.0' }))
  git('add', 'version.json')
  commit('chore(release): 设置版本基线')
  const through = git('rev-parse', 'HEAD')
  commit('fix(target): 修复选敌延迟')
  const seed = {
    through,
    releases: { '1.0.0': [] },
    enOverrides: { '自动选敌：修复选敌延迟。': 'TARGET: Fix targeting delay.' },
  }
  const res = generate(repo, path, seed, true)
  assert.equal(res['1.1.0'][0].en, 'TARGET: Fix targeting delay.')
  assert.throws(() => generate(repo, path, {
    ...seed,
    enOverrides: { '自动选敌：修复选敌延迟。': '包含中文' },
  }, true), /Invalid release notes enOverrides/)
  assert.throws(() => generate(repo, path, {
    ...seed,
    releases: { '1.0.0': [{ category: 'fix', zh: '测试', en: '包含中文' }] },
  }, true), /Invalid release notes seed/)
})

test('formatMarkdown supports pure English output without Chinese fallback and safe URL handling', () => {
  const md = formatMarkdown('1.4.0', [
    { category: 'feature', zh: '界面：新增开关。', en: 'UI: Added toggle.' },
    { category: 'fix', zh: '自动选敌：修复延迟。', en: '自动选敌：修复延迟。' },
    { category: 'fix', zh: '核心框架：未翻译。', en: '' },
    { category: 'improvement', zh: '详情见 https://example.com/a', en: 'See https://example.com/a for details.' },
  ], 'en')
  assert.equal(md, [
    '## AEAssist4 v1.4.0 Release Notes',
    '',
    '### ✨ New Features',
    '- **UI**: Added toggle.',
    '',
    '### ⚡ Improvements',
    '- See https://example.com/a for details.',
    '',
  ].join('\n'))
  assert.ok(!/\p{Script=Han}/u.test(md))
  assert.equal(
    formatMarkdown('1.4.1', [{ category: 'fix', zh: '界面：仅有中文。', en: '' }], 'en'),
    '## AEAssist4 v1.4.1 Release Notes\n\nRoutine maintenance and internal improvements.\n',
  )
  assert.equal(
    formatMarkdown('1.4.1', [], 'en'),
    '## AEAssist4 v1.4.1 Release Notes\n\nRoutine maintenance and internal improvements.\n',
  )
  assert.throws(() => formatMarkdown('1.4.1', [], 'jp'), /Unsupported release notes language/)
})

test('keepRecentReleases retains only the 3 newest numeric versions', () => {
  const input = {
    '1.0.9': [{ category: 'fix', zh: 'a', en: 'a' }],
    '1.0.10': [{ category: 'fix', zh: 'b', en: 'b' }],
    '1.2.0': [{ category: 'feature', zh: 'c', en: 'c' }],
    '1.1.5': [{ category: 'job', zh: 'd', en: 'd' }],
    '1.0.2': [{ category: 'fix', zh: 'e', en: 'e' }],
    invalid: [],
  }
  assert.deepEqual(Object.keys(keepRecentReleases(input, 3)), ['1.2.0', '1.1.5', '1.0.10'])
})
