import assert from 'node:assert/strict'
import { mkdtempSync, mkdirSync, rmSync, writeFileSync } from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import test from 'node:test'
import { checkRepoUiCopy, extractHostLocKeyCalls, validateHostLocKeyReferences, validateLocPair } from './check-ui-copy.mjs'

test('accepts concise, aligned bilingual entries', () => {
  const errors = validateLocPair(
    'sample',
    {
      'sample.enabled': '自动爆发药',
      'sample.enabled_hint': '在爆发窗口自动吃爆发药（仅首领与训练假人）。',
      'sample.count': '显示 {0} / {1} 条',
    },
    {
      'sample.enabled': 'Auto Potion',
      'sample.enabled_hint': 'Uses the configured potion during burst windows (bosses and training dummies only).',
      'sample.count': '{0} of {1} entries',
    },
    { isAcr: true },
  )
  assert.deepEqual(errors, [])
})

test('detects missing keys, empty values, and placeholder mismatches', () => {
  const errors = validateLocPair(
    'sample',
    {
      'a.only_zh': '你好',
      'a.empty': '   ',
      'a.ph': '剩余 {0} 秒 / {1}',
    },
    {
      'a.only_en': 'Hello',
      'a.empty': 'Value',
      'a.ph': '{0}s left',
    },
  )
  assert.ok(errors.some(e => e.includes('a.only_zh') && e.includes('缺少英文词条')))
  assert.ok(errors.some(e => e.includes('a.only_en') && e.includes('缺少中文词条')))
  assert.ok(errors.some(e => e.includes('a.empty') && e.includes('为空')))
  assert.ok(errors.some(e => e.includes('a.ph') && e.includes('占位符不一致')))
})

test('flags forbidden terminology while allowing official trial name', () => {
  const bad = validateLocPair(
    'sample',
    {
      't.hk': '快捷键',
      't.sp': '疾跑',
      't.td': '木人',
      't.pt': '意念药',
      't.tl': '时间线',
      't.dm': '卫月',
      't.rt': '轮换',
      't.ym': '距离上限（雅尔姆）',
      't.yd_hint': '仅在目标处于 3 码内时自动释放。',
      't.ok_hint': '自动识别高难或日常（含木人讨伐歼灭战），状态码 {0}。',
    },
    {
      't.hk': 'Hotkey',
      't.sp': 'Sprint',
      't.td': 'Dummy',
      't.pt': 'Potion',
      't.tl': 'Timeline',
      't.dm': 'Dalamud',
      't.rt': 'Rotation',
      't.ym': 'Max Range (yalms)',
      't.yd_hint': 'Only casts within 3y.',
      't.ok_hint': 'Detects high-end duties including Stone, Sky, Sea (code {0}).',
    },
  )
  for (const term of ['快捷键', '疾跑', '木人', '意念药', '时间线', '卫月', '轮换', '雅尔姆']) {
    assert.ok(bad.some(e => e.includes(`「${term}」`)), `Expected error for ${term}, got: ${bad.join('; ')}`)
  }
  assert.ok(bad.some(e => e.includes('t.yd_hint') && e.includes('距离单位禁用「码」')), `Expected error for distance 码, got: ${bad.join('; ')}`)
  assert.ok(!bad.some(e => e.includes('t.ok_hint')))
})

test('flags boilerplate phrases and developer jargon', () => {
  const errors = validateLocPair(
    'sample',
    {
      'j.a_hint': '启用战斗调度后，无需选择 ACR 即可生效（仍受框架爆发开关约束）。',
      'j.b_hint': '包含受击人位掩码，关闭保留上游原行为。',
    },
    {
      'j.a_hint': 'Works with scheduler.',
      'j.b_hint': 'Includes bitmask.',
    },
  )
  assert.ok(errors.some(e => e.includes('启用战斗调度后，')))
  assert.ok(errors.some(e => e.includes('无需选择 ACR')))
  assert.ok(errors.some(e => e.includes('仍受框架爆发开关约束')))
  assert.ok(errors.some(e => e.includes('位掩码')))
  assert.ok(errors.some(e => e.includes('上游原行为')))
})

test('enforces hint length ceilings and label punctuation/parenthesis limits', () => {
  const errors = validateLocPair(
    'sample',
    {
      's.long_hint': '这是一段非常非常啰嗦的提示文本，用于测试七十五字上限是否能正常触发报错拦截机制，让开发者在提交前就精炼好用户可见的文字说明，不要堆砌冗长描述内容，也不要重复页面级前提条件。',
      's.punct_label': '启用自动盾姿。',
      's.paren_label': '启用查询（关闭后不应答他人查询，也禁止发起查询）',
    },
    {
      's.long_hint': 'A '.repeat(115).trim(),
      's.punct_label': 'Auto tank stance',
      's.paren_label': 'Enable query',
    },
  )
  assert.ok(errors.some(e => e.includes('s.long_hint') && e.includes('中文提示过长')))
  assert.ok(errors.some(e => e.includes('s.long_hint') && e.includes('英文提示过长')))
  assert.ok(errors.some(e => e.includes('s.punct_label') && e.includes('「。」或「；」')))
  assert.ok(errors.some(e => e.includes('s.paren_label') && e.includes('括号说明过长')))
})

test('exempts changelog and diagnostics from style checks but still enforces parity and placeholders', () => {
  const errors = validateLocPair(
    'sample',
    {
      'ai.demo.changelog.4_0_0.note': '接入 AcrStandardUiBuilder 与 PriorityChain，修复 P-10 与木人判定。',
      'combat.diag_detail': '位掩码 {0}',
      'combat.diag_mismatch': '缺少占位符 {0} / {1}',
    },
    {
      'ai.demo.changelog.4_0_0.note': 'Adopted AcrStandardUiBuilder.',
      'combat.diag_detail': 'Bitmask {0}',
      'combat.diag_mismatch': 'Missing {0}',
    },
    { isAcr: true },
  )
  assert.equal(errors.length, 1)
  assert.ok(errors[0].includes('combat.diag_mismatch') && errors[0].includes('占位符不一致'))
})

test('extractHostLocKeyCalls finds static App.Loc and _localization.Translate calls while ignoring comments and strings', () => {
  const sample = [
    'public class Demo {',
    '  // App.Loc("in.line_comment")',
    '  /* _localization.Translate("in.block_comment") */',
    '  string s1 = "App.Loc(\\"in.string\\")";',
    '  string s2 = @"_localization.Translate(""in.verbatim"")";',
    '  string s3 = """App.Loc("in.raw")""";',
    '  char c = \'"\';',
    '  void Run() {',
    '    var a = App.Loc("real.one");',
    '    var b = _localization.Translate(',
    '      "real.two", 123);',
    '    var d = MyApp.Loc("not.host");',
    '    var e = App.Loc(dynamicKey);',
    '    var f = App.Loc($"interp.{x}");',
    '  }',
    '}',
  ].join('\n')

  const calls = extractHostLocKeyCalls(sample)
  assert.deepEqual(
    calls.map(c => [c.callee, c.key, c.line]),
    [
      ['App.Loc', 'real.one', 9],
      ['_localization.Translate', 'real.two', 10],
    ],
  )
})

test('validateHostLocKeyReferences catches missing zh/en keys and skips bin/obj', () => {
  const tempRoot = mkdtempSync(path.join(os.tmpdir(), 'ae4-loc-test-'))
  try {
    const srcDir = path.join(tempRoot, 'src/AEAssist4/Sample')
    const binDir = path.join(srcDir, 'bin')
    const objDir = path.join(srcDir, 'obj')
    mkdirSync(binDir, { recursive: true })
    mkdirSync(objDir, { recursive: true })

    writeFileSync(
      path.join(srcDir, 'Widget.cs'),
      'var ok = App.Loc("ui.ok");\nvar missEn = _localization.Translate("ui.only_zh");\nvar missBoth = App.Loc("ui.missing");\n',
    )
    writeFileSync(path.join(binDir, 'Generated.cs'), 'var ignored = App.Loc("ui.in_bin");\n')
    writeFileSync(path.join(objDir, 'Generated.cs'), 'var ignored = App.Loc("ui.in_obj");\n')

    const errors = validateHostLocKeyReferences(
      tempRoot,
      { 'ui.ok': '好', 'ui.only_zh': '仅中文' },
      { 'ui.ok': 'OK' },
    )

    assert.equal(errors.length, 3)
    assert.ok(errors.some(e => e.includes('src/AEAssist4/Sample/Widget.cs:2') && e.includes('ui.only_zh') && e.includes('英文')))
    assert.ok(errors.some(e => e.includes('src/AEAssist4/Sample/Widget.cs:3') && e.includes('ui.missing') && e.includes('中文')))
    assert.ok(errors.some(e => e.includes('src/AEAssist4/Sample/Widget.cs:3') && e.includes('ui.missing') && e.includes('英文')))
    assert.ok(!errors.some(e => e.includes('ui.in_bin') || e.includes('ui.in_obj')))
  } finally {
    rmSync(tempRoot, { recursive: true, force: true })
  }
})

test('current repository passes UI copy validation cleanly', () => {
  const { fileCount, errors } = checkRepoUiCopy(process.cwd())
  assert.ok(fileCount >= 25, `Expected host + 23 ACRs + starter, got ${fileCount}`)
  assert.deepEqual(errors, [])
})
