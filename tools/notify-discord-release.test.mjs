import assert from 'node:assert/strict'
import { test } from 'node:test'
import {
  buildChannelMessage,
  isVersionReleaseTag,
  notifyRelease,
  sendWebhookMessages,
  shouldNotifyRelease,
  splitDiscordMessage,
  withWaitQuery,
} from './notify-discord-release.mjs'

function makeLogger() {
  const logs = []
  const warns = []
  const errors = []
  return {
    logs,
    warns,
    errors,
    log: msg => logs.push(msg),
    warn: msg => warns.push(msg),
    error: msg => errors.push(msg),
  }
}

test('splitDiscordMessage returns single chunk when text fits and empty array when blank', () => {
  assert.deepEqual(splitDiscordMessage('   \r\n  ', 2000), [])
  assert.deepEqual(splitDiscordMessage('## Hello\r\nWorld', 2000), ['## Hello\nWorld'])
})

test('splitDiscordMessage splits long messages within maxLength and keeps headings with first item', () => {
  const sectionA = [
    '### ✨ New Features',
    '- First feature item with enough words to fill space.',
    '- Second feature item with enough words to fill space.',
  ].join('\n')
  const sectionB = [
    '### 🐛 Bug Fixes',
    '- Fix one specific bug cleanly.',
  ].join('\n')
  const full = `## AEAssist4 v1.5.0\n\n${sectionA}\n\n${sectionB}`
  const chunks = splitDiscordMessage(full, 150)

  assert.ok(chunks.length >= 2)
  for (const chunk of chunks) {
    assert.ok(chunk.length > 0)
    assert.ok(chunk.length <= 150, `chunk exceeded limit: ${chunk.length}\n${chunk}`)
    const lines = chunk.split('\n')
    assert.ok(!/^#{1,6}\s/.test(lines[lines.length - 1]), `orphan heading at end of chunk:\n${chunk}`)
  }
  const bugChunk = chunks.find(c => c.includes('### 🐛 Bug Fixes'))
  assert.ok(bugChunk && bugChunk.includes('- Fix one specific bug cleanly.'))
})

test('splitDiscordMessage handles oversized single line with emojis without splitting surrogate pairs', () => {
  const line = '✨🐛🔗'.repeat(30) // each emoji is 2 UTF-16 code units
  const chunks = splitDiscordMessage(line, 25)
  assert.ok(chunks.length > 1)
  for (const chunk of chunks) {
    assert.ok(chunk.length <= 25)
    // Verify no lone surrogates were created.
    assert.ok(!/[\uD800-\uDBFF](?![\uDC00-\uDFFF])|(?:^|[^\uD800-\uDBFF])[\uDC00-\uDFFF]/.test(chunk))
  }
  assert.equal(chunks.join(''), line)
})

test('splitDiscordMessage closes and reopens fenced code blocks across splits', () => {
  const code = [
    '```js',
    'const line1 = "alpha beta gamma";',
    'const line2 = "delta epsilon zeta";',
    'const line3 = "eta theta iota";',
    'const line4 = "kappa lambda mu";',
    '```',
  ].join('\n')
  const chunks = splitDiscordMessage(code, 90)
  assert.ok(chunks.length >= 2)
  for (const chunk of chunks) {
    assert.ok(chunk.length <= 90, `chunk exceeded 90: ${chunk.length}\n${chunk}`)
    const fences = chunk.split('\n').filter(l => l.startsWith('```'))
    assert.equal(fences.length % 2, 0, `unbalanced code fence:\n${chunk}`)
    assert.ok(chunk.startsWith('```js\n'))
    assert.ok(chunk.endsWith('\n```'))
  }
})

test('withWaitQuery adds wait=true while preserving existing query params', () => {
  assert.equal(
    withWaitQuery('https://discord.com/api/webhooks/123/abc'),
    'https://discord.com/api/webhooks/123/abc?wait=true',
  )
  assert.equal(
    withWaitQuery('https://discord.com/api/webhooks/123/abc?thread_id=456&wait=false'),
    'https://discord.com/api/webhooks/123/abc?thread_id=456&wait=true',
  )
})

test('buildChannelMessage chooses proper source per language and deduplicates release URL', () => {
  const notes = [{ category: 'feature', zh: '界面：新增开关。', en: 'UI: Added toggle.' }]
  const url = 'https://github.com/AEAssistDev/AEAssist/releases/tag/v1.5.0'

  const zhFromBody = buildChannelMessage({
    lang: 'zh',
    tag: 'v1.5.0',
    version: '1.5.0',
    releaseUrl: url,
    releaseBody: '## 自定义正文',
    notes,
  })
  assert.equal(zhFromBody, `## 自定义正文\n\n🔗 [查看 GitHub Release](<${url}>)`)

  const zhFallback = buildChannelMessage({
    lang: 'zh',
    tag: 'v1.5.0',
    version: '1.5.0',
    releaseUrl: url,
    releaseBody: '',
    notes,
  })
  assert.match(zhFallback, /^## AEAssist4 v1\.5\.0 更新日志/)
  assert.match(zhFallback, /- \*\*界面\*\*：新增开关。/)

  const enMsg = buildChannelMessage({
    lang: 'en',
    tag: 'v1.5.0',
    version: '1.5.0',
    releaseUrl: url,
    releaseBody: '## 中文正文',
    notes,
  })
  assert.match(enMsg, /^## AEAssist4 v1\.5\.0 Release Notes/)
  assert.match(enMsg, /- \*\*UI\*\*: Added toggle\./)
  assert.match(enMsg, /\[View GitHub Release\]\(<https:\/\/github\.com\/AEAssistDev\/AEAssist\/releases\/tag\/v1\.5\.0>\)/)
  assert.ok(!/\p{Script=Han}/u.test(enMsg))

  const enNoLeakFromNotes = buildChannelMessage({
    lang: 'en',
    tag: 'v1.5.0',
    version: '1.5.0',
    releaseUrl: url,
    releaseBody: '## 中文正文',
    notes: [
      { category: 'feature', zh: '界面：新增开关。', en: '' },
      { category: 'fix', zh: '自动选敌：修复延迟。', en: '自动选敌：修复延迟。' },
    ],
  })
  assert.match(enNoLeakFromNotes, /Routine maintenance and internal improvements\./)
  assert.ok(!/\p{Script=Han}/u.test(enNoLeakFromNotes))

  const enNoLeakFromBody = buildChannelMessage({
    lang: 'en',
    tag: 'v1.5.0',
    version: '1.5.0',
    releaseUrl: url,
    releaseBody: '## 中文正文',
    notes: undefined,
  })
  assert.match(enNoLeakFromBody, /Routine maintenance and internal improvements\./)
  assert.ok(!/\p{Script=Han}/u.test(enNoLeakFromBody))

  const alreadyHasUrl = buildChannelMessage({
    lang: 'zh',
    tag: 'v1.5.0',
    version: '1.5.0',
    releaseUrl: url,
    releaseBody: `见 ${url}`,
    notes,
  })
  assert.equal(alreadyHasUrl, `见 ${url}`)
})

test('sendWebhookMessages sends sequentially with safe allowed_mentions and retries HTTP 429', async () => {
  const calls = []
  const sleeps = []
  let attempt = 0
  const fetchImpl = async (url, init) => {
    calls.push({ url, body: JSON.parse(init.body) })
    attempt += 1
    if (attempt === 1) {
      return new Response(JSON.stringify({ retry_after: 0.25 }), { status: 429 })
    }
    return new Response(JSON.stringify({ id: String(attempt) }), { status: 200 })
  }
  const logger = makeLogger()
  const res = await sendWebhookMessages({
    webhookUrl: 'https://discord.com/api/webhooks/1/secret-token?thread_id=99',
    chunks: ['part 1', 'part 2'],
    channelLabel: 'en-US',
    fetchImpl,
    sleepImpl: async ms => sleeps.push(ms),
    delayMs: 100,
    logger,
  })

  assert.deepEqual(res, { sent: 2, chunks: 2, dryRun: false })
  assert.equal(calls.length, 3)
  assert.equal(calls[0].url, 'https://discord.com/api/webhooks/1/secret-token?thread_id=99&wait=true')
  assert.deepEqual(calls[0].body, { content: 'part 1', allowed_mentions: { parse: [] } })
  assert.deepEqual(calls[2].body, { content: 'part 2', allowed_mentions: { parse: [] } })
  assert.deepEqual(sleeps, [350, 100])
  assert.ok(!logger.logs.concat(logger.warns, logger.errors).join('\n').includes('secret-token'))
})

test('sendWebhookMessages dryRun never invokes fetch', async () => {
  let called = false
  const logger = makeLogger()
  const res = await sendWebhookMessages({
    webhookUrl: '',
    chunks: ['preview 1'],
    channelLabel: 'zh-CN',
    dryRun: true,
    fetchImpl: async () => { called = true; return new Response('', { status: 200 }) },
    logger,
  })
  assert.equal(called, false)
  assert.deepEqual(res, { sent: 0, chunks: 1, dryRun: true })
  assert.ok(logger.logs.some(l => l.includes('[dry-run]')))
})

test('notifyRelease handles both channels, single channel, none configured, and isolated failures', async () => {
  const url = 'https://github.com/AEAssistDev/AEAssist/releases/tag/v1.0.3'

  // Both channels configured
  const sentUrls = []
  const sentBodies = []
  const okFetch = async (target, init) => {
    sentUrls.push(target)
    if (init?.body) sentBodies.push({ target, content: JSON.parse(init.body).content })
    return new Response('{}', { status: 200 })
  }
  const rBoth = await notifyRelease({
    tag: 'v1.0.3',
    releaseUrl: url,
    releaseBody: '## 中文',
    channels: 'both',
    webhooks: {
      zh: 'https://discord.com/api/webhooks/1/zh',
      en: 'https://discord.com/api/webhooks/2/en',
    },
    fetchImpl: okFetch,
    sleepImpl: async () => {},
    delayMs: 0,
    logger: makeLogger(),
  })
  assert.equal(rBoth.skipped, false)
  assert.equal(rBoth.failures.length, 0)
  assert.equal(rBoth.results.length, 2)
  assert.equal(sentUrls.filter(u => u.includes('/1/zh')).length, 1)
  assert.ok(sentUrls.filter(u => u.includes('/2/en')).length >= 2)
  assert.equal(sentUrls.length, rBoth.results[0].sent + rBoth.results[1].sent)
  for (const item of sentBodies.filter(b => b.target.includes('/2/en'))) {
    assert.ok(!/\p{Script=Han}/u.test(item.content), `EN Discord chunk leaked Chinese:\n${item.content}`)
  }

  // Only ZH configured
  const onlyZhUrls = []
  const rSingle = await notifyRelease({
    tag: 'v1.0.3',
    releaseUrl: url,
    releaseBody: '## 中文',
    channels: 'both',
    webhooks: { zh: 'https://discord.com/api/webhooks/1/zh', en: '' },
    fetchImpl: async target => { onlyZhUrls.push(target); return new Response('{}', { status: 200 }) },
    sleepImpl: async () => {},
    delayMs: 0,
    logger: makeLogger(),
  })
  assert.equal(rSingle.skipped, false)
  assert.equal(rSingle.failures.length, 0)
  assert.equal(rSingle.results.length, 1)
  assert.equal(rSingle.results[0].lang, 'zh')
  assert.equal(onlyZhUrls.length, 1)

  // None configured -> graceful skip
  const rNone = await notifyRelease({
    tag: 'v1.0.3',
    releaseUrl: url,
    channels: 'both',
    webhooks: { zh: '', en: '' },
    fetchImpl: okFetch,
    logger: makeLogger(),
  })
  assert.equal(rNone.skipped, true)
  assert.equal(rNone.failures.length, 0)

  // One channel fails, the other still sends
  const failZhUrls = []
  const logger = makeLogger()
  const rPartial = await notifyRelease({
    tag: 'v1.0.3',
    releaseUrl: url,
    releaseBody: '## 中文',
    channels: 'both',
    webhooks: {
      zh: 'https://discord.com/api/webhooks/1/zh-secret',
      en: 'https://discord.com/api/webhooks/2/en-secret',
    },
    fetchImpl: async target => {
      failZhUrls.push(target)
      if (target.includes('zh-secret')) return new Response('invalid webhook', { status: 400 })
      return new Response('{}', { status: 200 })
    },
    sleepImpl: async () => {},
    delayMs: 0,
    logger,
  })
  assert.equal(rPartial.failures.length, 1)
  assert.equal(rPartial.failures[0].lang, 'zh')
  assert.equal(rPartial.results.length, 1)
  assert.equal(rPartial.results[0].lang, 'en')
  assert.equal(failZhUrls.filter(u => u.includes('zh-secret')).length, 1)
  assert.equal(failZhUrls.filter(u => u.includes('en-secret')).length, rPartial.results[0].sent)
  assert.ok(!logger.errors.join('\n').includes('zh-secret'))
})

test('isVersionReleaseTag matches strict vX.Y.Z tags only', () => {
  assert.equal(isVersionReleaseTag('v1.7.0'), true)
  assert.equal(isVersionReleaseTag('v1.0.3'), true)
  assert.equal(isVersionReleaseTag('V2.10.0'), true)
  assert.equal(isVersionReleaseTag('discord-issue-attachments'), false)
  assert.equal(isVersionReleaseTag('1.7.0'), false)
  assert.equal(isVersionReleaseTag('v1.8.0-rc.1'), false)
  assert.equal(isVersionReleaseTag('v-test'), false)
  assert.equal(isVersionReleaseTag(''), false)
})

test('shouldNotifyRelease and notifyRelease skip non-version, prerelease, and draft releases without calling fetch', async () => {
  assert.deepEqual(shouldNotifyRelease({ tag: 'v1.7.0' }), { eligible: true, reason: null })
  assert.deepEqual(shouldNotifyRelease({ tag: 'discord-issue-attachments' }), { eligible: false, reason: 'non-version-tag' })
  assert.deepEqual(shouldNotifyRelease({ tag: 'discord-issue-attachments', prerelease: true }), { eligible: false, reason: 'prerelease' })
  assert.deepEqual(shouldNotifyRelease({ tag: 'v1.8.0', prerelease: true }), { eligible: false, reason: 'prerelease' })
  assert.deepEqual(shouldNotifyRelease({ tag: 'v1.8.0', draft: true }), { eligible: false, reason: 'draft' })

  let fetchCalled = false
  const failFetch = async () => {
    fetchCalled = true
    throw new Error('fetch should not be called for ineligible releases')
  }
  const webhooks = {
    zh: 'https://discord.com/api/webhooks/1/zh',
    en: 'https://discord.com/api/webhooks/2/en',
  }

  const cases = [
    { tag: 'discord-issue-attachments', prerelease: false, draft: false, expectedReason: 'non-version-tag' },
    { tag: 'discord-issue-attachments', prerelease: true, draft: false, expectedReason: 'prerelease' },
    { tag: 'v1.8.0', prerelease: true, draft: false, expectedReason: 'prerelease' },
    { tag: 'v1.8.0', prerelease: false, draft: true, expectedReason: 'draft' },
    { tag: 'nightly-20261229', prerelease: false, draft: false, expectedReason: 'non-version-tag' },
  ]

  for (const c of cases) {
    const logger = makeLogger()
    const outcome = await notifyRelease({
      tag: c.tag,
      prerelease: c.prerelease,
      draft: c.draft,
      webhooks,
      fetchImpl: failFetch,
      logger,
    })
    assert.equal(outcome.skipped, true)
    assert.equal(outcome.reason, c.expectedReason)
    assert.equal(outcome.results.length, 0)
    assert.equal(outcome.failures.length, 0)
    assert.ok(logger.logs.length > 0)
  }

  assert.equal(fetchCalled, false)
})
