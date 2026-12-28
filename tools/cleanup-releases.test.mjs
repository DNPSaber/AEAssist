import assert from 'node:assert/strict'
import { test } from 'node:test'
import {
  cleanupOldReleases,
  isManagedVersionRelease,
  selectReleasesForCleanup,
} from './cleanup-releases.mjs'

function makeLogger() {
  const logs = []
  return { logs, log: msg => logs.push(msg) }
}

function rel(id, tag, publishedAt, { draft = false, prerelease = false } = {}) {
  return {
    id,
    tag_name: tag,
    draft,
    prerelease,
    published_at: publishedAt,
    created_at: publishedAt,
  }
}

test('isManagedVersionRelease includes semver v-tags and excludes drafts and non-version tags', () => {
  assert.equal(isManagedVersionRelease(rel(1, 'v1.7.0', '2026-12-27T18:00:00Z')), true)
  assert.equal(isManagedVersionRelease(rel(2, 'v1.8.0-rc.1', '2026-12-28T18:00:00Z', { prerelease: true })), true)
  assert.equal(isManagedVersionRelease(rel(3, 'v1.9.0+build.1', '2026-12-29T18:00:00Z')), true)
  assert.equal(isManagedVersionRelease(rel(4, 'v1.7.0', '2026-12-27T18:00:00Z', { draft: true })), false)
  assert.equal(isManagedVersionRelease(rel(5, 'discord-issue-attachments', '2026-12-28T16:27:27Z', { prerelease: true })), false)
  assert.equal(isManagedVersionRelease(rel(6, 'discord-issue-attachments-123', '2026-12-28T16:27:27Z', { prerelease: true })), false)
  assert.equal(isManagedVersionRelease(rel(7, '1.7.0', '2026-12-27T18:00:00Z')), false)
  assert.equal(isManagedVersionRelease(rel(8, 'nightly', '2026-12-27T18:00:00Z')), false)
})

test('selectReleasesForCleanup ignores discord-issue-attachments whether newest or oldest', () => {
  const newestAttachments = [
    rel(10, 'discord-issue-attachments', '2026-12-29T00:00:00Z', { prerelease: true }),
    rel(4, 'v1.7.0', '2026-12-28T00:00:00Z'),
    rel(3, 'v1.6.1', '2026-12-27T00:00:00Z'),
    rel(2, 'v1.6.0', '2026-12-26T00:00:00Z'),
    rel(1, 'v1.5.0', '2026-12-25T00:00:00Z'),
  ]
  const s1 = selectReleasesForCleanup(newestAttachments, { keepCount: 3, latestReleaseId: 4 })
  assert.deepEqual(s1.toKeep.map(r => r.tag_name), ['v1.7.0', 'v1.6.1', 'v1.6.0'])
  assert.deepEqual(s1.toDelete.map(r => r.tag_name), ['v1.5.0'])
  assert.deepEqual(s1.unmanagedSkipped.map(r => r.tag_name), ['discord-issue-attachments'])

  const oldestAttachments = [
    rel(4, 'v1.7.0', '2026-12-28T00:00:00Z'),
    rel(3, 'v1.6.1', '2026-12-27T00:00:00Z'),
    rel(2, 'v1.6.0', '2026-12-26T00:00:00Z'),
    rel(1, 'v1.5.0', '2026-12-25T00:00:00Z'),
    rel(99, 'discord-issue-attachments', '2025-01-01T00:00:00Z', { prerelease: true }),
  ]
  const s2 = selectReleasesForCleanup(oldestAttachments, { keepCount: 3, latestReleaseId: 4 })
  assert.deepEqual(s2.toKeep.map(r => r.tag_name), ['v1.7.0', 'v1.6.1', 'v1.6.0'])
  assert.deepEqual(s2.toDelete.map(r => r.tag_name), ['v1.5.0'])
  assert.deepEqual(s2.unmanagedSkipped.map(r => r.tag_name), ['discord-issue-attachments'])
})

test('selectReleasesForCleanup protects latest stable release when newer prereleases exist', () => {
  const releases = [
    rel(6, 'v1.8.0-rc.3', '2026-12-30T00:00:00Z', { prerelease: true }),
    rel(5, 'v1.8.0-rc.2', '2026-12-29T00:00:00Z', { prerelease: true }),
    rel(4, 'v1.8.0-rc.1', '2026-12-28T00:00:00Z', { prerelease: true }),
    rel(3, 'v1.7.0', '2026-12-27T00:00:00Z'),
    rel(2, 'v1.6.1', '2026-12-26T00:00:00Z'),
    rel(1, 'v1.9.0-draft', '2026-12-31T00:00:00Z', { draft: true }),
    rel(9, 'discord-issue-attachments', '2026-12-31T00:00:00Z', { prerelease: true }),
  ]
  const result = selectReleasesForCleanup(releases, { keepCount: 3, latestReleaseId: 3 })
  assert.deepEqual(result.toKeep.map(r => r.tag_name), ['v1.8.0-rc.3', 'v1.8.0-rc.2', 'v1.7.0'])
  assert.deepEqual(result.toDelete.map(r => r.tag_name), ['v1.8.0-rc.1', 'v1.6.1'])
  assert.equal(result.draftsSkipped, 1)
  assert.deepEqual(result.unmanagedSkipped.map(r => r.tag_name), ['discord-issue-attachments'])
})

test('selectReleasesForCleanup rejects invalid keepCount', () => {
  assert.throws(() => selectReleasesForCleanup([], { keepCount: 0 }), /Invalid keepCount/)
  assert.throws(() => selectReleasesForCleanup([], { keepCount: -1 }), /Invalid keepCount/)
  assert.throws(() => selectReleasesForCleanup([], { keepCount: 1.5 }), /Invalid keepCount/)
})

test('cleanupOldReleases deletes only old version releases and respects dryRun', async () => {
  const releases = [
    rel(10, 'discord-issue-attachments', '2026-12-29T00:00:00Z', { prerelease: true }),
    rel(4, 'v1.7.0', '2026-12-28T00:00:00Z'),
    rel(3, 'v1.6.1', '2026-12-27T00:00:00Z'),
    rel(2, 'v1.6.0', '2026-12-26T00:00:00Z'),
    rel(1, 'v1.5.0', '2026-12-25T00:00:00Z'),
  ]
  const deletedIds = []
  const client = {
    async listReleases() { return releases },
    async getLatestRelease() { return releases[1] },
    async deleteRelease(id) { deletedIds.push(id); return true },
  }

  const dryLogger = makeLogger()
  const dryOutcome = await cleanupOldReleases({ client, keepCount: 3, dryRun: true, logger: dryLogger })
  assert.equal(deletedIds.length, 0)
  assert.equal(dryOutcome.deleted.length, 0)
  assert.deepEqual(dryOutcome.toDelete.map(r => r.tag_name), ['v1.5.0'])
  assert.ok(dryLogger.logs.some(l => l.includes('discord-issue-attachments')))

  const liveLogger = makeLogger()
  const liveOutcome = await cleanupOldReleases({ client, keepCount: 3, dryRun: false, logger: liveLogger })
  assert.deepEqual(deletedIds, [1])
  assert.deepEqual(liveOutcome.deleted.map(r => r.tag_name), ['v1.5.0'])
})
