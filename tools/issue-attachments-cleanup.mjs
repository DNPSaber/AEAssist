import { existsSync, readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const GITHUB_API_VERSION = '2022-11-28'
const USER_AGENT = 'AEAssist4-issue-attachments-cleanup'
const DEFAULT_GRACE_PERIOD_MS = 15 * 60 * 1000
const DEFAULT_MAX_COMMENT_FETCHES = 50

export const ATTACHMENT_TAG_BASE = 'discord-issue-attachments'
const ATTACHMENT_TAG_SUFFIX_RE = /^discord-issue-attachments-[A-Za-z0-9._-]+$/
const RELEASE_DOWNLOAD_URL_RE = /https?:\/\/github\.com\/([A-Za-z0-9_.-]+\/[A-Za-z0-9_.-]+)\/releases\/download\/([^/\s"'<>()[\]，。；！？、]+)\/([^\s"'<>()[\]，。；！？、]+)/gi

/**
 * 判断标签是否属于 Discord Issue 附件存储用的 Release Tag。
 * 严格限定为 `discord-issue-attachments` 或 `discord-issue-attachments-*`，绝不匹配版本 Tag。
 */
export function isAttachmentStorageTag(tag) {
  const trimmed = String(tag ?? '').trim()
  if (trimmed === ATTACHMENT_TAG_BASE) return true
  return ATTACHMENT_TAG_SUFFIX_RE.test(trimmed)
}

function safeDecodeURIComponent(value) {
  try {
    return decodeURIComponent(value)
  } catch {
    return value
  }
}

function stripTrailingUrlPunctuation(raw) {
  const withoutFragmentOrQuery = String(raw ?? '').split(/[?#]/, 1)[0]
  return withoutFragmentOrQuery.replace(/[.,;:!?]+$/, '')
}

function mergeRefMap(target, source) {
  for (const [tag, refs] of source.entries()) {
    let bucket = target.get(tag)
    if (!bucket) {
      bucket = new Set()
      target.set(tag, bucket)
    }
    for (const ref of refs) bucket.add(ref)
  }
  return target
}

/**
 * 从文本（或文本数组，如 Issue 正文与评论）中提取本仓库附件 Release 的引用。
 * 返回 Map<decodedTag, Set<assetNameOrDecodedName>>。
 */
export function extractAttachmentRefs(texts, repoFullName = '') {
  const list = Array.isArray(texts) ? texts : [texts]
  const targetRepo = String(repoFullName ?? '').trim().toLowerCase()
  const refs = new Map()

  for (const text of list) {
    if (!text) continue
    const content = String(text)
    RELEASE_DOWNLOAD_URL_RE.lastIndex = 0
    let match
    while ((match = RELEASE_DOWNLOAD_URL_RE.exec(content)) !== null) {
      const urlRepo = match[1].toLowerCase()
      if (targetRepo && urlRepo !== targetRepo) continue

      const rawTag = match[2]
      const decodedTag = safeDecodeURIComponent(rawTag)
      if (!isAttachmentStorageTag(decodedTag)) continue

      const rawAsset = stripTrailingUrlPunctuation(match[3])
      if (!rawAsset) continue
      const decodedAsset = safeDecodeURIComponent(rawAsset)

      let bucket = refs.get(decodedTag)
      if (!bucket) {
        bucket = new Set()
        refs.set(decodedTag, bucket)
      }
      bucket.add(rawAsset)
      bucket.add(decodedAsset)
    }
  }

  return refs
}

/**
 * 判断 Release Asset 是否命中引用集合（兼容原始名、URI 解码名及下载链接末段）。
 */
export function assetMatchesRefs(asset, refSet) {
  if (!asset || !refSet || refSet.size === 0) return false

  const candidates = new Set()
  if (typeof asset.name === 'string' && asset.name) {
    candidates.add(asset.name)
    candidates.add(safeDecodeURIComponent(asset.name))
  }
  if (typeof asset.browser_download_url === 'string' && asset.browser_download_url) {
    const cleanUrl = stripTrailingUrlPunctuation(asset.browser_download_url)
    const slashIdx = cleanUrl.lastIndexOf('/')
    if (slashIdx >= 0 && slashIdx < cleanUrl.length - 1) {
      const tail = cleanUrl.slice(slashIdx + 1)
      candidates.add(tail)
      candidates.add(safeDecodeURIComponent(tail))
    }
  }

  for (const candidate of candidates) {
    if (refSet.has(candidate)) return true
  }
  return false
}

/**
 * 收集所有开放 Issue（含评论）中仍在引用的附件，防止误删仍被其他开放 Issue 使用的资产。
 */
export async function collectOpenIssueAttachmentRefs({
  client,
  repoFullName = '',
  excludeIssueNumber = null,
  maxCommentFetches = DEFAULT_MAX_COMMENT_FETCHES,
}) {
  const openIssues = await client.listOpenIssues()
  const refs = new Map()
  let commentFetches = 0

  for (const item of Array.isArray(openIssues) ? openIssues : []) {
    if (!item || item.pull_request) continue
    if (excludeIssueNumber !== null && item.number === excludeIssueNumber) continue

    if (item.body) {
      mergeRefMap(refs, extractAttachmentRefs(item.body, repoFullName))
    }

    if ((item.comments ?? 0) > 0 && commentFetches < maxCommentFetches) {
      commentFetches += 1
      const comments = await client.listIssueComments(item.number)
      if (Array.isArray(comments) && comments.length > 0) {
        mergeRefMap(refs, extractAttachmentRefs(comments.map(c => c?.body ?? ''), repoFullName))
      }
    }
  }

  return refs
}

async function deleteEmptyReleaseAndTag({ client, tag, release, dryRun, logger, result }) {
  if (dryRun) {
    logger.log(`[dry-run] Would delete empty release "${tag}" and git tag "refs/tags/${tag}".`)
    result.deletedReleases.push(tag)
    result.deletedTags.push(tag)
    return
  }

  if (release?.id != null) {
    const removedRelease = await client.deleteRelease(release.id)
    if (removedRelease) {
      result.deletedReleases.push(tag)
      logger.log(`Deleted empty release "${tag}" (id=${release.id}).`)
    }
  }

  const removedTag = await client.deleteGitTag(tag)
  if (removedTag) {
    result.deletedTags.push(tag)
    logger.log(`Deleted git tag "refs/tags/${tag}".`)
  }
}

/**
 * 清理指定已关闭/已删除 Issue 关联的附件资产。
 * 若资产仍被其他开放 Issue 引用则跳过；删除资产后重新查询 Release，仅在剩余资产为 0 时删除 Release 与 Git Tag。
 */
export async function cleanupAttachmentsForIssue({
  client,
  repoFullName = '',
  issue,
  issueComments = [],
  dryRun = false,
  logger = console,
}) {
  const result = {
    skipped: false,
    reason: null,
    deletedAssets: [],
    skippedProtectedAssets: [],
    deletedReleases: [],
    deletedTags: [],
  }

  const texts = [
    issue?.body ?? '',
    ...(Array.isArray(issueComments) ? issueComments.map(c => c?.body ?? '') : []),
  ]
  const issueRefs = extractAttachmentRefs(texts, repoFullName)
  if (issueRefs.size === 0) {
    logger.log(`Issue #${issue?.number ?? '?'} has no attachment storage URLs; skipping.`)
    return { ...result, skipped: true, reason: 'no-attachments' }
  }

  const protectedRefs = await collectOpenIssueAttachmentRefs({
    client,
    repoFullName,
    excludeIssueNumber: issue?.number ?? null,
  })

  for (const [tag, targetRefs] of issueRefs.entries()) {
    const release = await client.getReleaseByTag(tag)
    if (!release) {
      logger.log(`Release "${tag}" not found (404); checking for orphaned git tag.`)
      if (dryRun) {
        logger.log(`[dry-run] Would delete orphaned git tag "refs/tags/${tag}" if it exists.`)
      } else {
        const removedTag = await client.deleteGitTag(tag)
        if (removedTag) {
          result.deletedTags.push(tag)
          logger.log(`Deleted orphaned git tag "refs/tags/${tag}".`)
        }
      }
      continue
    }

    const assets = Array.isArray(release.assets) ? release.assets : []
    const tagProtected = protectedRefs.get(tag) ?? new Set()
    const matchedToDelete = []

    for (const asset of assets) {
      if (!assetMatchesRefs(asset, targetRefs)) continue
      if (assetMatchesRefs(asset, tagProtected)) {
        result.skippedProtectedAssets.push({ tag, id: asset.id, name: asset.name })
        logger.log(`Skipping asset "${asset.name}" (id=${asset.id}) in "${tag}": still referenced by another open issue.`)
        continue
      }
      matchedToDelete.push(asset)
    }

    for (const asset of matchedToDelete) {
      if (dryRun) {
        logger.log(`[dry-run] Would delete asset "${asset.name}" (id=${asset.id}) from "${tag}".`)
        result.deletedAssets.push({ tag, id: asset.id, name: asset.name })
        continue
      }
      const deleted = await client.deleteReleaseAsset(asset.id)
      if (deleted) {
        result.deletedAssets.push({ tag, id: asset.id, name: asset.name })
        logger.log(`Deleted asset "${asset.name}" (id=${asset.id}) from "${tag}".`)
      } else {
        logger.log(`Asset "${asset.name}" (id=${asset.id}) in "${tag}" was already deleted.`)
      }
    }

    let remainingCount
    let releaseForDeletion = release
    if (dryRun) {
      remainingCount = Math.max(0, assets.length - matchedToDelete.length)
    } else {
      const freshRelease = await client.getReleaseByTag(tag)
      if (!freshRelease) {
        releaseForDeletion = null
        remainingCount = 0
      } else {
        releaseForDeletion = freshRelease
        remainingCount = Array.isArray(freshRelease.assets) ? freshRelease.assets.length : 0
      }
    }

    if (remainingCount === 0) {
      await deleteEmptyReleaseAndTag({
        client,
        tag,
        release: releaseForDeletion,
        dryRun,
        logger,
        result,
      })
    } else {
      logger.log(`Release "${tag}" still has ${remainingCount} asset(s); keeping release and git tag.`)
    }
  }

  return result
}

/**
 * 兜底巡检所有附件存储 Release，清理超过宽限期且不再被任何开放 Issue 引用的孤儿资产与空 Release/Tag。
 */
export async function sweepOrphanedAttachments({
  client,
  repoFullName = '',
  dryRun = false,
  gracePeriodMs = DEFAULT_GRACE_PERIOD_MS,
  nowMs = Date.now(),
  logger = console,
}) {
  const result = {
    deletedAssets: [],
    skippedProtectedAssets: [],
    skippedGraceAssets: [],
    deletedReleases: [],
    deletedTags: [],
  }

  const allReleases = await client.listReleases()
  const attachmentReleases = (Array.isArray(allReleases) ? allReleases : [])
    .filter(r => r && isAttachmentStorageTag(r.tag_name))

  if (attachmentReleases.length === 0) {
    logger.log('No attachment storage releases found; nothing to sweep.')
    return result
  }

  const protectedRefs = await collectOpenIssueAttachmentRefs({
    client,
    repoFullName,
    excludeIssueNumber: null,
  })

  for (const releaseSummary of attachmentReleases) {
    const tag = String(releaseSummary.tag_name).trim()
    const release = (await client.getReleaseByTag(tag)) ?? releaseSummary
    const assets = Array.isArray(release.assets) ? release.assets : []
    const tagProtected = protectedRefs.get(tag) ?? new Set()
    const toDelete = []

    for (const asset of assets) {
      if (assetMatchesRefs(asset, tagProtected)) {
        result.skippedProtectedAssets.push({ tag, id: asset.id, name: asset.name })
        continue
      }
      const createdMs = Date.parse(asset.created_at || release.created_at || '')
      if (Number.isFinite(createdMs) && nowMs - createdMs < gracePeriodMs) {
        result.skippedGraceAssets.push({ tag, id: asset.id, name: asset.name })
        logger.log(`Skipping recent unreferenced asset "${asset.name}" (id=${asset.id}) in "${tag}" within grace period.`)
        continue
      }
      toDelete.push(asset)
    }

    for (const asset of toDelete) {
      if (dryRun) {
        logger.log(`[dry-run] Would delete orphaned asset "${asset.name}" (id=${asset.id}) from "${tag}".`)
        result.deletedAssets.push({ tag, id: asset.id, name: asset.name })
        continue
      }
      const deleted = await client.deleteReleaseAsset(asset.id)
      if (deleted) {
        result.deletedAssets.push({ tag, id: asset.id, name: asset.name })
        logger.log(`Deleted orphaned asset "${asset.name}" (id=${asset.id}) from "${tag}".`)
      }
    }

    let remainingCount
    let releaseForDeletion = release
    if (dryRun) {
      remainingCount = Math.max(0, assets.length - toDelete.length)
    } else {
      const freshRelease = await client.getReleaseByTag(tag)
      if (!freshRelease) {
        releaseForDeletion = null
        remainingCount = 0
      } else {
        releaseForDeletion = freshRelease
        remainingCount = Array.isArray(freshRelease.assets) ? freshRelease.assets.length : 0
      }
    }

    if (remainingCount === 0) {
      await deleteEmptyReleaseAndTag({
        client,
        tag,
        release: releaseForDeletion,
        dryRun,
        logger,
        result,
      })
    } else {
      logger.log(`Release "${tag}" still has ${remainingCount} asset(s); keeping release and git tag.`)
    }
  }

  return result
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

export function createGitHubAttachmentClient({ repository, token, fetchImpl = fetch }) {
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

  async function requestJson(url, { method = 'GET', allowNotFound = false } = {}) {
    const response = await fetchImpl(url, { method, headers: baseHeaders })
    if (allowNotFound && response.status === 404) return null
    if (!response.ok) {
      const excerpt = sanitizeResponseExcerpt(await response.text().catch(() => ''))
      throw new Error(`GitHub API ${method} ${url} failed: HTTP ${response.status}${excerpt ? ` - ${excerpt}` : ''}`)
    }
    if (response.status === 204) return true
    return response.json()
  }

  async function paginate(initialUrl) {
    const results = []
    let nextUrl = initialUrl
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
  }

  return {
    async listOpenIssues() {
      const items = await paginate(`https://api.github.com/repos/${repo}/issues?state=open&per_page=100`)
      return items.filter(item => item && !item.pull_request)
    },

    async getIssue(issueNumber) {
      return requestJson(`https://api.github.com/repos/${repo}/issues/${issueNumber}`)
    },

    async listIssueComments(issueNumber) {
      return paginate(`https://api.github.com/repos/${repo}/issues/${issueNumber}/comments?per_page=100`)
    },

    async listReleases() {
      return paginate(`https://api.github.com/repos/${repo}/releases?per_page=100`)
    },

    async getReleaseByTag(tag) {
      return requestJson(`https://api.github.com/repos/${repo}/releases/tags/${encodeURIComponent(tag)}`, {
        allowNotFound: true,
      })
    },

    async deleteReleaseAsset(assetId) {
      const res = await requestJson(`https://api.github.com/repos/${repo}/releases/assets/${assetId}`, {
        method: 'DELETE',
        allowNotFound: true,
      })
      return res !== null
    },

    async deleteRelease(releaseId) {
      const res = await requestJson(`https://api.github.com/repos/${repo}/releases/${releaseId}`, {
        method: 'DELETE',
        allowNotFound: true,
      })
      return res !== null
    },

    async deleteGitTag(tag) {
      const url = `https://api.github.com/repos/${repo}/git/refs/tags/${encodeURIComponent(tag)}`
      const response = await fetchImpl(url, { method: 'DELETE', headers: baseHeaders })
      if (response.status === 404) return false
      if (response.status === 422) {
        const text = await response.text().catch(() => '')
        if (/reference does not exist/i.test(text)) return false
        const excerpt = sanitizeResponseExcerpt(text)
        throw new Error(`GitHub API DELETE ${url} failed: HTTP 422${excerpt ? ` - ${excerpt}` : ''}`)
      }
      if (!response.ok) {
        const excerpt = sanitizeResponseExcerpt(await response.text().catch(() => ''))
        throw new Error(`GitHub API DELETE ${url} failed: HTTP ${response.status}${excerpt ? ` - ${excerpt}` : ''}`)
      }
      return true
    },
  }
}

function parseCliArgs(argv) {
  const args = { issue: '', dryRun: false }
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i]
    if (arg === '--dry-run') { args.dryRun = true; continue }
    if (arg === '--issue' || arg.startsWith('--issue=')) {
      args.issue = arg === '--issue' ? (argv[++i] ?? '') : arg.slice('--issue='.length)
      continue
    }
    throw new Error(`Unknown argument: ${arg}`)
  }
  return args
}

async function main() {
  const cli = parseCliArgs(process.argv.slice(2))
  const eventName = process.env.GITHUB_EVENT_NAME || ''
  const eventPath = process.env.GITHUB_EVENT_PATH || ''
  const repository = process.env.GITHUB_REPOSITORY || ''
  const token = process.env.GITHUB_TOKEN || ''
  const dryRun = cli.dryRun || String(process.env.DRY_RUN || 'false').toLowerCase() === 'true'
  const rawIssueNumber = String(cli.issue || process.env.INPUT_ISSUE_NUMBER || '').trim()

  const client = createGitHubAttachmentClient({ repository, token })

  if (eventName === 'issues' && eventPath && existsSync(eventPath)) {
    const event = JSON.parse(readFileSync(eventPath, 'utf8'))
    const issue = event?.issue
    if (!issue) throw new Error('Missing issue payload in GITHUB_EVENT_PATH.')
    if (issue.pull_request) {
      console.log(`#${issue.number} is a pull request; skipping attachment cleanup.`)
      return
    }
    let issueComments = []
    if (event.action !== 'deleted' && (issue.comments ?? 0) > 0) {
      issueComments = await client.listIssueComments(issue.number)
    }
    const summary = await cleanupAttachmentsForIssue({
      client,
      repoFullName: repository,
      issue,
      issueComments,
      dryRun,
    })
    console.log(`issue-attachments-cleanup result: ${JSON.stringify(summary)}`)
    return
  }

  if (rawIssueNumber) {
    if (!/^[1-9]\d*$/.test(rawIssueNumber)) {
      throw new Error(`Invalid issue number "${rawIssueNumber}": expected a positive integer.`)
    }
    const issueNumber = Number.parseInt(rawIssueNumber, 10)
    const issue = await client.getIssue(issueNumber)
    if (issue.pull_request) {
      throw new Error(`#${issueNumber} is a pull request, not an issue.`)
    }
    if (issue.state === 'open') {
      console.log(`Issue #${issueNumber} is still open; skipping attachment cleanup.`)
      return
    }
    const issueComments = (issue.comments ?? 0) > 0
      ? await client.listIssueComments(issueNumber)
      : []
    const summary = await cleanupAttachmentsForIssue({
      client,
      repoFullName: repository,
      issue,
      issueComments,
      dryRun,
    })
    console.log(`issue-attachments-cleanup result: ${JSON.stringify(summary)}`)
    return
  }

  const summary = await sweepOrphanedAttachments({
    client,
    repoFullName: repository,
    dryRun,
  })
  console.log(`issue-attachments-sweep result: ${JSON.stringify(summary)}`)
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main().catch(error => {
    console.error(error instanceof Error ? error.message : String(error))
    process.exitCode = 1
  })
}
