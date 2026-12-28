import { resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const GITHUB_API_VERSION = '2022-11-28'
const USER_AGENT = 'AEAssist4-release-cleanup'
const VERSION_TAG_RE = /^v(0|[1-9]\d{0,8})\.(0|[1-9]\d{0,8})\.(0|[1-9]\d{0,8})(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?$/

/**
 * 判断 Release 是否属于受保留数量（keep_count）约束的正式/预发布版本 Release。
 * 草稿（draft）与非版本标签（如 discord-issue-attachments）均不受控制、不会被删除。
 */
export function isManagedVersionRelease(release) {
  if (!release || release.draft) return false
  const tag = String(release.tag_name ?? '').trim()
  return VERSION_TAG_RE.test(tag)
}

function parseTimestamp(value) {
  const ms = Date.parse(value || '')
  return Number.isFinite(ms) ? ms : 0
}

function compareReleasesNewestFirst(a, b) {
  const pubDiff = parseTimestamp(b.published_at || b.created_at) - parseTimestamp(a.published_at || a.created_at)
  if (pubDiff !== 0) return pubDiff
  const createdDiff = parseTimestamp(b.created_at) - parseTimestamp(a.created_at)
  if (createdDiff !== 0) return createdDiff
  return (b.id ?? 0) - (a.id ?? 0)
}

/**
 * 从全部 Release 中筛选待保留与待删除的版本 Release。
 * 仅版本标签（vX.Y.Z*）参与 keepCount 计数与淘汰；draft 与非版本 Release 会被跳过并原样保留。
 */
export function selectReleasesForCleanup(allReleases, { keepCount = 3, latestReleaseId = null } = {}) {
  if (!Number.isInteger(keepCount) || keepCount < 1) {
    throw new Error(`Invalid keepCount "${keepCount}": expected a positive integer.`)
  }

  const drafts = []
  const unmanaged = []
  const managed = []

  for (const release of Array.isArray(allReleases) ? allReleases : []) {
    if (!release) continue
    if (release.draft) {
      drafts.push(release)
      continue
    }
    if (!isManagedVersionRelease(release)) {
      unmanaged.push(release)
      continue
    }
    managed.push(release)
  }

  managed.sort(compareReleasesNewestFirst)

  const keptIds = new Set()
  if (latestReleaseId !== null && managed.some(r => r.id === latestReleaseId)) {
    keptIds.add(latestReleaseId)
  }
  for (const release of managed) {
    if (keptIds.size >= keepCount) break
    keptIds.add(release.id)
  }

  const toKeep = managed.filter(r => keptIds.has(r.id))
  const toDelete = managed.filter(r => !keptIds.has(r.id))

  return {
    managed,
    toKeep,
    toDelete,
    draftsSkipped: drafts.length,
    unmanagedSkipped: unmanaged,
  }
}

function parseNextLink(linkHeader) {
  if (!linkHeader) return null
  for (const part of String(linkHeader).split(',')) {
    const match = /<([^>]+)>;\s*rel="next"/i.exec(part)
    if (match) return match[1]
  }
  return null
}

function sanitizeResponseExcerpt(text) {
  return String(text ?? '').replace(/\s+/g, ' ').trim().slice(0, 240)
}

export function createGitHubReleaseClient({ repository, token, fetchImpl = fetch }) {
  if (!repository || !String(repository).trim()) {
    throw new Error('Missing GitHub repository (owner/repo).')
  }
  if (!token || !String(token).trim()) {
    throw new Error('Missing GitHub token.')
  }

  const repo = String(repository).trim()
  const baseHeaders = {
    Accept: 'application/vnd.github+json',
    Authorization: `Bearer ${String(token).trim()}`,
    'X-GitHub-Api-Version': GITHUB_API_VERSION,
    'User-Agent': USER_AGENT,
  }

  async function request(url, { method = 'GET', allowNotFound = false } = {}) {
    const response = await fetchImpl(url, { method, headers: baseHeaders })
    if (allowNotFound && response.status === 404) return null
    if (!response.ok) {
      const excerpt = sanitizeResponseExcerpt(await response.text().catch(() => ''))
      throw new Error(`GitHub API ${method} ${url} failed: HTTP ${response.status}${excerpt ? ` - ${excerpt}` : ''}`)
    }
    if (response.status === 204) return true
    return response.json()
  }

  return {
    async listReleases() {
      const results = []
      let nextUrl = `https://api.github.com/repos/${repo}/releases?per_page=100`
      while (nextUrl) {
        const response = await fetchImpl(nextUrl, { method: 'GET', headers: baseHeaders })
        if (!response.ok) {
          const excerpt = sanitizeResponseExcerpt(await response.text().catch(() => ''))
          throw new Error(`GitHub API GET ${nextUrl} failed: HTTP ${response.status}${excerpt ? ` - ${excerpt}` : ''}`)
        }
        const page = await response.json()
        if (Array.isArray(page)) results.push(...page)
        nextUrl = parseNextLink(response.headers?.get?.('link'))
      }
      return results
    },

    async getLatestRelease() {
      return request(`https://api.github.com/repos/${repo}/releases/latest`, { allowNotFound: true })
    },

    async deleteRelease(releaseId) {
      const res = await request(`https://api.github.com/repos/${repo}/releases/${releaseId}`, {
        method: 'DELETE',
        allowNotFound: true,
      })
      return res !== null
    },
  }
}

export async function cleanupOldReleases({ client, keepCount = 3, dryRun = false, logger = console }) {
  const allReleases = await client.listReleases()
  const latest = await client.getLatestRelease()
  const latestReleaseId = latest?.id ?? null
  if (latestReleaseId === null) {
    logger.log('No latest stable release found (404); skipping latest protection.')
  }

  const selection = selectReleasesForCleanup(allReleases, { keepCount, latestReleaseId })

  logger.log(
    `Total releases: ${allReleases.length}, managed version releases: ${selection.managed.length}, `
      + `drafts skipped: ${selection.draftsSkipped}, unmanaged skipped: ${selection.unmanagedSkipped.length}`,
  )
  if (selection.unmanagedSkipped.length > 0) {
    logger.log(
      `Skipped non-version release(s) (preserved): ${selection.unmanagedSkipped.map(r => r.tag_name).join(', ')}`,
    )
  }
  logger.log(
    `Keeping ${selection.toKeep.length} version release(s): ${selection.toKeep.map(r => r.tag_name).join(', ') || '(none)'}`,
  )

  if (selection.toDelete.length === 0) {
    logger.log('No old version releases to delete. Git tags are preserved.')
    return { ...selection, deleted: [] }
  }

  const deleted = []
  for (const release of selection.toDelete) {
    if (dryRun) {
      logger.log(
        `[dry-run] Would delete release ${release.tag_name} (id=${release.id}, published_at=${release.published_at || release.created_at})`,
      )
      continue
    }
    const removed = await client.deleteRelease(release.id)
    if (removed) {
      deleted.push(release)
      logger.log(`Deleted release ${release.tag_name} (id=${release.id})`)
    } else {
      logger.log(`Release ${release.tag_name} (id=${release.id}) was already deleted.`)
    }
  }

  if (dryRun) {
    logger.log(`[dry-run] Preview complete: ${selection.toDelete.length} release(s) would be deleted. Git tags are preserved.`)
  } else {
    logger.log(`Cleanup complete: deleted ${deleted.length} release(s). Git tags are preserved.`)
  }

  return { ...selection, deleted }
}

function parseCliArgs(argv) {
  const args = { keepCount: '', dryRun: false }
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i]
    if (arg === '--dry-run') { args.dryRun = true; continue }
    if (arg === '--keep-count' || arg.startsWith('--keep-count=')) {
      args.keepCount = arg === '--keep-count' ? (argv[++i] ?? '') : arg.slice('--keep-count='.length)
      continue
    }
    throw new Error(`Unknown argument: ${arg}`)
  }
  return args
}

async function main() {
  const cli = parseCliArgs(process.argv.slice(2))
  const rawKeep = String(cli.keepCount || process.env.KEEP_COUNT || '3').trim()
  if (!/^[1-9]\d*$/.test(rawKeep)) {
    throw new Error(`Invalid KEEP_COUNT "${rawKeep}": expected a positive integer.`)
  }
  const keepCount = Number.parseInt(rawKeep, 10)
  const dryRun = cli.dryRun || String(process.env.DRY_RUN || 'false').toLowerCase() === 'true'
  const client = createGitHubReleaseClient({
    repository: process.env.GITHUB_REPOSITORY || '',
    token: process.env.GITHUB_TOKEN || '',
  })

  await cleanupOldReleases({ client, keepCount, dryRun })
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main().catch(error => {
    console.error(error instanceof Error ? error.message : String(error))
    process.exitCode = 1
  })
}
