import assert from 'node:assert/strict'
import { test } from 'node:test'
import {
  ATTACHMENT_TAG_BASE,
  cleanupAttachmentsForIssue,
  extractAttachmentRefs,
  isAttachmentStorageTag,
  sweepOrphanedAttachments,
} from './issue-attachments-cleanup.mjs'

const REPO = 'AEAssistDev/AEAssist'

function makeLogger() {
  const logs = []
  return { logs, log: msg => logs.push(msg) }
}

function makeFakeClient({
  openIssues = [],
  commentsByIssue = {},
  releases = [],
  releaseRefetchOverride = null,
  tagExists = new Set(),
} = {}) {
  const calls = []
  const releaseMap = new Map(releases.map(r => [r.tag_name, structuredClone(r)]))
  const refetchCounts = new Map()

  const client = {
    calls,
    async listOpenIssues() {
      calls.push(['listOpenIssues'])
      return openIssues
    },
    async listIssueComments(issueNumber) {
      calls.push(['listIssueComments', issueNumber])
      return commentsByIssue[issueNumber] ?? []
    },
    async listReleases() {
      calls.push(['listReleases'])
      return [...releaseMap.values()]
    },
    async getReleaseByTag(tag) {
      calls.push(['getReleaseByTag', tag])
      const count = (refetchCounts.get(tag) ?? 0) + 1
      refetchCounts.set(tag, count)
      if (releaseRefetchOverride) {
        const overridden = releaseRefetchOverride(tag, count, releaseMap.get(tag) ?? null)
        if (overridden !== undefined) return overridden
      }
      return releaseMap.has(tag) ? structuredClone(releaseMap.get(tag)) : null
    },
    async deleteReleaseAsset(assetId) {
      calls.push(['deleteReleaseAsset', assetId])
      for (const rel of releaseMap.values()) {
        const idx = rel.assets.findIndex(a => a.id === assetId)
        if (idx >= 0) {
          rel.assets.splice(idx, 1)
          return true
        }
      }
      return false
    },
    async deleteRelease(releaseId) {
      calls.push(['deleteRelease', releaseId])
      for (const [tag, rel] of releaseMap.entries()) {
        if (rel.id === releaseId) {
          releaseMap.delete(tag)
          return true
        }
      }
      return false
    },
    async deleteGitTag(tag) {
      calls.push(['deleteGitTag', tag])
      if (tagExists.has(tag)) {
        tagExists.delete(tag)
        return true
      }
      return false
    },
  }

  return client
}

test('isAttachmentStorageTag matches base and suffixed attachment tags only', () => {
  assert.equal(isAttachmentStorageTag(ATTACHMENT_TAG_BASE), true)
  assert.equal(isAttachmentStorageTag('discord-issue-attachments-123'), true)
  assert.equal(isAttachmentStorageTag('discord-issue-attachments-2026.12'), true)
  assert.equal(isAttachmentStorageTag('v1.7.0'), false)
  assert.equal(isAttachmentStorageTag('v1.8.0-rc.1'), false)
  assert.equal(isAttachmentStorageTag('discord-issue-attachments/evil'), false)
  assert.equal(isAttachmentStorageTag(''), false)
})

test('extractAttachmentRefs parses markdown, html, bare URLs with CJK punctuation, and encoded names', () => {
  const text = [
    '- [log.zip](https://github.com/AEAssistDev/AEAssist/releases/download/discord-issue-attachments/a%20b.zip) (2 MB)',
    '![shot](https://github.com/AEAssistDev/AEAssist/releases/download/discord-issue-attachments-12/img.png)',
    '<a href="https://github.com/AEAssistDev/AEAssist/releases/download/discord-issue-attachments/c.txt?raw=1#top">c</a>',
    '附件见 https://github.com/AEAssistDev/AEAssist/releases/download/discord-issue-attachments/bare.zip，请查收。',
    '忽略版本 https://github.com/AEAssistDev/AEAssist/releases/download/v1.7.0/AEAssist4.zip',
    '忽略跨仓 https://github.com/OtherOrg/OtherRepo/releases/download/discord-issue-attachments/foreign.zip',
  ].join('\n')

  const refs = extractAttachmentRefs(text, REPO)
  assert.deepEqual([...refs.keys()].sort(), ['discord-issue-attachments', 'discord-issue-attachments-12'])

  const base = refs.get('discord-issue-attachments')
  assert.ok(base.has('a%20b.zip'))
  assert.ok(base.has('a b.zip'))
  assert.ok(base.has('c.txt'))
  assert.ok(base.has('bare.zip'))
  assert.equal(base.has('AEAssist4.zip'), false)
  assert.equal(base.has('foreign.zip'), false)

  assert.ok(refs.get('discord-issue-attachments-12').has('img.png'))
})

test('cleanupAttachmentsForIssue deletes last asset, empty release, and git tag', async () => {
  const url = `https://github.com/${REPO}/releases/download/discord-issue-attachments/log-1.zip`
  const client = makeFakeClient({
    releases: [{
      id: 500,
      tag_name: 'discord-issue-attachments',
      assets: [{ id: 101, name: 'log-1.zip', browser_download_url: url }],
    }],
    tagExists: new Set(['discord-issue-attachments']),
  })

  const result = await cleanupAttachmentsForIssue({
    client,
    repoFullName: REPO,
    issue: { number: 327, body: `[log-1.zip](${url})`, comments: 0 },
    logger: makeLogger(),
  })

  assert.equal(result.skipped, false)
  assert.deepEqual(result.deletedAssets.map(a => a.id), [101])
  assert.deepEqual(result.deletedReleases, ['discord-issue-attachments'])
  assert.deepEqual(result.deletedTags, ['discord-issue-attachments'])
  assert.deepEqual(
    client.calls.map(c => c[0]),
    ['listOpenIssues', 'getReleaseByTag', 'deleteReleaseAsset', 'getReleaseByTag', 'deleteRelease', 'deleteGitTag'],
  )
})

test('cleanupAttachmentsForIssue keeps release and tag when other assets remain', async () => {
  const url1 = `https://github.com/${REPO}/releases/download/discord-issue-attachments/log-1.zip`
  const url2 = `https://github.com/${REPO}/releases/download/discord-issue-attachments/log-2.zip`
  const client = makeFakeClient({
    releases: [{
      id: 500,
      tag_name: 'discord-issue-attachments',
      assets: [
        { id: 101, name: 'log-1.zip', browser_download_url: url1 },
        { id: 102, name: 'log-2.zip', browser_download_url: url2 },
      ],
    }],
    tagExists: new Set(['discord-issue-attachments']),
  })

  const result = await cleanupAttachmentsForIssue({
    client,
    repoFullName: REPO,
    issue: { number: 327, body: url1, comments: 0 },
    logger: makeLogger(),
  })

  assert.deepEqual(result.deletedAssets.map(a => a.id), [101])
  assert.deepEqual(result.deletedReleases, [])
  assert.deepEqual(result.deletedTags, [])
})

test('cleanupAttachmentsForIssue protects assets still referenced by another open issue body or comment', async () => {
  const url = `https://github.com/${REPO}/releases/download/discord-issue-attachments/shared.zip`
  const client = makeFakeClient({
    openIssues: [
      { number: 328, body: 'see comment below', comments: 1 },
    ],
    commentsByIssue: {
      328: [{ body: `still needed: ${url}` }],
    },
    releases: [{
      id: 500,
      tag_name: 'discord-issue-attachments',
      assets: [{ id: 101, name: 'shared.zip', browser_download_url: url }],
    }],
    tagExists: new Set(['discord-issue-attachments']),
  })

  const result = await cleanupAttachmentsForIssue({
    client,
    repoFullName: REPO,
    issue: { number: 327, body: url, comments: 0 },
    logger: makeLogger(),
  })

  assert.deepEqual(result.deletedAssets, [])
  assert.deepEqual(result.skippedProtectedAssets.map(a => a.id), [101])
  assert.deepEqual(result.deletedReleases, [])
  assert.deepEqual(result.deletedTags, [])
})

test('cleanupAttachmentsForIssue aborts release/tag deletion when refetch reveals a concurrent upload', async () => {
  const url = `https://github.com/${REPO}/releases/download/discord-issue-attachments/log-1.zip`
  const client = makeFakeClient({
    releases: [{
      id: 500,
      tag_name: 'discord-issue-attachments',
      assets: [{ id: 101, name: 'log-1.zip', browser_download_url: url }],
    }],
    tagExists: new Set(['discord-issue-attachments']),
    releaseRefetchOverride(tag, count) {
      if (tag === 'discord-issue-attachments' && count === 2) {
        return {
          id: 500,
          tag_name: tag,
          assets: [{ id: 999, name: 'concurrent-upload.zip', browser_download_url: `https://github.com/${REPO}/releases/download/${tag}/concurrent-upload.zip` }],
        }
      }
      return undefined
    },
  })

  const result = await cleanupAttachmentsForIssue({
    client,
    repoFullName: REPO,
    issue: { number: 327, body: url, comments: 0 },
    logger: makeLogger(),
  })

  assert.deepEqual(result.deletedAssets.map(a => a.id), [101])
  assert.deepEqual(result.deletedReleases, [])
  assert.deepEqual(result.deletedTags, [])
})

test('cleanupAttachmentsForIssue reads comment URLs, skips issues without URLs, and cleans orphaned tags on 404 release', async () => {
  const url = `https://github.com/${REPO}/releases/download/discord-issue-attachments/comment.zip`

  // Issue without attachment URLs -> 0 API calls
  const idleClient = makeFakeClient()
  const skipped = await cleanupAttachmentsForIssue({
    client: idleClient,
    repoFullName: REPO,
    issue: { number: 1, body: 'plain bug report', comments: 0 },
    logger: makeLogger(),
  })
  assert.equal(skipped.skipped, true)
  assert.equal(skipped.reason, 'no-attachments')
  assert.equal(idleClient.calls.length, 0)

  // Comment URL + missing release (404) -> deletes orphaned git tag
  const orphanClient = makeFakeClient({
    releases: [],
    tagExists: new Set(['discord-issue-attachments']),
  })
  const orphanResult = await cleanupAttachmentsForIssue({
    client: orphanClient,
    repoFullName: REPO,
    issue: { number: 2, body: 'no link in body', comments: 1 },
    issueComments: [{ body: `uploaded: ${url}` }],
    logger: makeLogger(),
  })
  assert.deepEqual(orphanResult.deletedTags, ['discord-issue-attachments'])
})

test('sweepOrphanedAttachments respects grace period and open-issue refs, and dryRun never deletes', async () => {
  const nowMs = Date.parse('2026-12-29T01:00:00Z')
  const keptUrl = `https://github.com/${REPO}/releases/download/discord-issue-attachments/open.zip`
  const oldUrl = `https://github.com/${REPO}/releases/download/discord-issue-attachments/old.zip`
  const freshUrl = `https://github.com/${REPO}/releases/download/discord-issue-attachments/fresh.zip`

  const makeReleases = () => [
    {
      id: 600,
      tag_name: 'discord-issue-attachments',
      created_at: '2026-12-28T00:00:00Z',
      assets: [
        { id: 1, name: 'open.zip', browser_download_url: keptUrl, created_at: '2026-12-28T00:00:00Z' },
        { id: 2, name: 'old.zip', browser_download_url: oldUrl, created_at: '2026-12-28T00:00:00Z' },
        { id: 3, name: 'fresh.zip', browser_download_url: freshUrl, created_at: '2026-12-29T00:55:00Z' },
      ],
    },
    {
      id: 601,
      tag_name: 'discord-issue-attachments-old',
      created_at: '2026-12-20T00:00:00Z',
      assets: [
        { id: 4, name: 'stale.zip', browser_download_url: `https://github.com/${REPO}/releases/download/discord-issue-attachments-old/stale.zip`, created_at: '2026-12-20T00:00:00Z' },
      ],
    },
    {
      id: 700,
      tag_name: 'v1.7.0',
      created_at: '2026-12-20T00:00:00Z',
      assets: [
        { id: 9, name: 'AEAssist4.zip', browser_download_url: `https://github.com/${REPO}/releases/download/v1.7.0/AEAssist4.zip`, created_at: '2026-12-20T00:00:00Z' },
      ],
    },
  ]

  const dryClient = makeFakeClient({
    openIssues: [{ number: 327, body: keptUrl, comments: 0 }],
    releases: makeReleases(),
    tagExists: new Set(['discord-issue-attachments', 'discord-issue-attachments-old']),
  })
  const dryRes = await sweepOrphanedAttachments({
    client: dryClient,
    repoFullName: REPO,
    dryRun: true,
    gracePeriodMs: 15 * 60 * 1000,
    nowMs,
    logger: makeLogger(),
  })
  assert.deepEqual(dryRes.deletedAssets.map(a => a.id).sort(), [2, 4])
  assert.deepEqual(dryRes.deletedReleases, ['discord-issue-attachments-old'])
  assert.deepEqual(dryRes.deletedTags, ['discord-issue-attachments-old'])
  assert.equal(dryClient.calls.some(c => c[0].startsWith('delete')), false)

  const liveClient = makeFakeClient({
    openIssues: [{ number: 327, body: keptUrl, comments: 0 }],
    releases: makeReleases(),
    tagExists: new Set(['discord-issue-attachments', 'discord-issue-attachments-old']),
  })
  const liveRes = await sweepOrphanedAttachments({
    client: liveClient,
    repoFullName: REPO,
    dryRun: false,
    gracePeriodMs: 15 * 60 * 1000,
    nowMs,
    logger: makeLogger(),
  })
  assert.deepEqual(liveRes.deletedAssets.map(a => a.id).sort(), [2, 4])
  assert.deepEqual(liveRes.skippedProtectedAssets.map(a => a.id), [1])
  assert.deepEqual(liveRes.skippedGraceAssets.map(a => a.id), [3])
  assert.deepEqual(liveRes.deletedReleases, ['discord-issue-attachments-old'])
  assert.deepEqual(liveRes.deletedTags, ['discord-issue-attachments-old'])
})
