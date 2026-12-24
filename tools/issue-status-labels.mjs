import fs from 'node:fs'
import path from 'node:path'
import { fileURLToPath } from 'node:url'

const GITHUB_API_VERSION = '2022-11-28'
const USER_AGENT = 'aeassist-issue-automation'
const MAX_TIMELINE_PAGES = 5

/**
 * 状态自动流转标签定义。
 */
export const STATUS_LABELS = Object.freeze({
  inProgress: Object.freeze({
    name: 'in-progress',
    color: 'fbca04',
    description: 'Someone is actively working on this issue',
  }),
  prOpen: Object.freeze({
    name: 'pr-open',
    color: '1d76db',
    description: 'An open pull request is linked to this issue',
  }),
})

function stripCodeAndComments(markdown) {
  return String(markdown ?? '')
    .replace(/<!--[\s\S]*?-->/g, ' ')
    .replace(/```[\s\S]*?```/g, ' ')
    .replace(/~~~[\s\S]*?~~~/g, ' ')
    .replace(/`[^`\r\n]*`/g, ' ')
}

/**
 * 解析 PR 正文中的 GitHub 关闭关键词（Closes / Fixes / Resolves 等）关联的本仓 Issue 编号。
 * 自动忽略代码块、行内代码、HTML 注释及跨仓引用；`Related to` / `Refs` 不收录。
 */
export function parseClosingIssueNumbers(body, repoFullName = '') {
  const cleaned = stripCodeAndComments(body)
  if (!cleaned) return []

  const targetRepo = String(repoFullName ?? '').trim().toLowerCase()
  const result = new Set()

  const clauseRe = /\b(?:close|closes|closed|fix|fixes|fixed|resolve|resolves|resolved)\b:?[ \t]+([^\r\n;]+)/gi
  const refRe = /(?:https?:\/\/github\.com\/([A-Za-z0-9_.-]+\/[A-Za-z0-9_.-]+)\/issues\/(\d+)\b|(?:([A-Za-z0-9_.-]+\/[A-Za-z0-9_.-]+))?#(\d+)\b)/gi

  let clauseMatch
  while ((clauseMatch = clauseRe.exec(cleaned)) !== null) {
    const clause = clauseMatch[1]
    refRe.lastIndex = 0
    let refMatch
    while ((refMatch = refRe.exec(clause)) !== null) {
      const refRepo = (refMatch[1] ?? refMatch[3] ?? '').toLowerCase()
      const numText = refMatch[2] ?? refMatch[4]
      const issueNumber = Number.parseInt(numText, 10)
      if (!Number.isInteger(issueNumber) || issueNumber <= 0) continue
      if (refRepo && targetRepo && refRepo !== targetRepo) continue
      result.add(issueNumber)
    }
  }

  return [...result].sort((a, b) => a - b)
}

/**
 * 根据 Issue 实时状态与关联开放 PR 计算期望的状态标签集合。
 */
export function computeDesiredStatusLabels({
  state,
  assignees = [],
  hasOpenReadyPr = false,
  hasOpenDraftPr = false,
}) {
  if (state !== 'open') {
    return { inProgress: false, prOpen: false }
  }
  const hasAssignee = Array.isArray(assignees) && assignees.length > 0
  const ready = Boolean(hasOpenReadyPr)
  const draft = Boolean(hasOpenDraftPr)
  return {
    inProgress: hasAssignee || ready || draft,
    prOpen: ready,
  }
}

function extractRepoFullName(sourceIssue) {
  if (sourceIssue?.repository?.full_name) {
    return String(sourceIssue.repository.full_name).toLowerCase()
  }
  const repoUrl = String(sourceIssue?.repository_url ?? '')
  const m = repoUrl.match(/\/repos\/([^/]+\/[^/]+)\/?$/i)
  return m ? m[1].toLowerCase() : ''
}

/**
 * 从 Issue timeline 事件中统计除 excludePrNumber 外的开放关联 PR（仅计 closing 关键字引用）。
 */
export function inspectLinkedPrState(
  timelineEvents,
  { issueNumber, repoFullName = '', excludePrNumber = null } = {},
) {
  const targetRepo = String(repoFullName ?? '').trim().toLowerCase()
  let hasOpenReadyPr = false
  let hasOpenDraftPr = false

  if (!Array.isArray(timelineEvents)) {
    return { hasOpenReadyPr, hasOpenDraftPr }
  }

  for (const ev of timelineEvents) {
    if (ev?.event !== 'cross-referenced') continue
    const src = ev.source?.issue
    if (!src?.pull_request || src.state !== 'open') continue
    if (excludePrNumber !== null && src.number === excludePrNumber) continue

    const srcRepo = extractRepoFullName(src)
    if (targetRepo && srcRepo && srcRepo !== targetRepo) continue

    const linked = parseClosingIssueNumbers(src.body, repoFullName)
    if (!linked.includes(issueNumber)) continue

    if (src.draft === true) hasOpenDraftPr = true
    else hasOpenReadyPr = true

    if (hasOpenReadyPr && hasOpenDraftPr) break
  }

  return { hasOpenReadyPr, hasOpenDraftPr }
}

function isAlreadyExistsError(err) {
  return err?.status === 422 && /already_exists/i.test(String(err.responseBody ?? err.message ?? ''))
}

/**
 * 创建轻量 GitHub REST API 客户端（零第三方依赖），供认领与状态标签脚本共用。
 */
export function createGitHubClient({
  token,
  apiBaseUrl = 'https://api.github.com',
  owner,
  repo,
  fetchImpl = fetch,
}) {
  if (!token) throw new Error('Missing GITHUB_TOKEN.')
  if (!owner || !repo) throw new Error(`Invalid repository owner/repo: "${owner}/${repo}".`)

  const base = apiBaseUrl.replace(/\/+$/, '')
  const repoPrefix = `${base}/repos/${encodeURIComponent(owner)}/${encodeURIComponent(repo)}`

  async function request(method, url, body, { allowNotFound = false } = {}) {
    const headers = {
      Accept: 'application/vnd.github+json',
      Authorization: `Bearer ${token}`,
      'X-GitHub-Api-Version': GITHUB_API_VERSION,
      'User-Agent': USER_AGENT,
    }
    const init = { method, headers }
    if (body !== undefined) {
      headers['Content-Type'] = 'application/json'
      init.body = JSON.stringify(body)
    }

    const res = await fetchImpl(url, init)
    if (allowNotFound && res.status === 404) {
      return null
    }
    const text = await res.text()
    if (!res.ok) {
      const snippet = text.length > 300 ? `${text.slice(0, 300)}...` : text
      const err = new Error(`GitHub API ${method} ${url} failed with HTTP ${res.status}: ${snippet}`)
      err.status = res.status
      err.responseBody = text
      throw err
    }
    return text ? JSON.parse(text) : null
  }

  return {
    getIssue: issueNumber => request('GET', `${repoPrefix}/issues/${issueNumber}`),
    getPullRequest: prNumber =>
      request('GET', `${repoPrefix}/pulls/${prNumber}`, undefined, { allowNotFound: true }),
    addAssignees: (issueNumber, assignees) =>
      request('POST', `${repoPrefix}/issues/${issueNumber}/assignees`, { assignees }),
    removeAssignees: (issueNumber, assignees) =>
      request('DELETE', `${repoPrefix}/issues/${issueNumber}/assignees`, { assignees }),
    createComment: (issueNumber, body) =>
      request('POST', `${repoPrefix}/issues/${issueNumber}/comments`, { body }),
    createCommentReaction: (commentId, content) =>
      request('POST', `${repoPrefix}/issues/comments/${commentId}/reactions`, { content }),
    getLabel: name =>
      request('GET', `${repoPrefix}/labels/${encodeURIComponent(name)}`, undefined, { allowNotFound: true }),
    createLabel: async ({ name, color, description }) => {
      try {
        return await request('POST', `${repoPrefix}/labels`, { name, color, description })
      } catch (err) {
        if (isAlreadyExistsError(err)) return null
        throw err
      }
    },
    addLabels: (issueNumber, labels) =>
      request('POST', `${repoPrefix}/issues/${issueNumber}/labels`, { labels }),
    removeLabel: (issueNumber, labelName) =>
      request(
        'DELETE',
        `${repoPrefix}/issues/${issueNumber}/labels/${encodeURIComponent(labelName)}`,
        undefined,
        { allowNotFound: true },
      ),
    listIssueTimeline: async issueNumber => {
      const events = []
      for (let page = 1; page <= MAX_TIMELINE_PAGES; page++) {
        const chunk = await request(
          'GET',
          `${repoPrefix}/issues/${issueNumber}/timeline?per_page=100&page=${page}`,
        )
        if (!Array.isArray(chunk) || chunk.length === 0) break
        events.push(...chunk)
        if (chunk.length < 100) break
      }
      return events
    },
  }
}

async function ensureLabelExists(client, def) {
  const existing = await client.getLabel(def.name)
  if (existing) return
  await client.createLabel(def)
}

/**
 * 同步单个 Issue 的 `in-progress` 与 `pr-open` 状态标签（幂等；缺失标签会自动创建）。
 */
export async function syncIssueStatusLabels(
  issueNumber,
  client,
  {
    repoFullName = '',
    knownPr = null,
    excludePrNumber = null,
    issueSnapshot = null,
    logger = console,
  } = {},
) {
  const issue = issueSnapshot ?? await client.getIssue(issueNumber)
  if (!issue || issue.pull_request) {
    return { issueNumber, skipped: true }
  }

  let hasOpenReadyPr = false
  let hasOpenDraftPr = false
  let timelineFailed = false

  if (issue.state === 'open') {
    if (knownPr && knownPr.state === 'open') {
      if (knownPr.draft) hasOpenDraftPr = true
      else hasOpenReadyPr = true
    }

    // 已知有开放 Ready PR 时，两个标签均已确定为开启，无需再拉 timeline。
    if (!hasOpenReadyPr && typeof client.listIssueTimeline === 'function') {
      try {
        const timeline = await client.listIssueTimeline(issueNumber)
        const fromTimeline = inspectLinkedPrState(timeline, {
          issueNumber,
          repoFullName,
          excludePrNumber: knownPr?.number ?? excludePrNumber,
        })
        hasOpenReadyPr = hasOpenReadyPr || fromTimeline.hasOpenReadyPr
        hasOpenDraftPr = hasOpenDraftPr || fromTimeline.hasOpenDraftPr
      } catch (err) {
        timelineFailed = true
        logger.warn?.(`Failed to load timeline for issue ${issueNumber}: ${err?.message ?? err}`)
      }
    }
  }

  const desired = computeDesiredStatusLabels({
    state: issue.state,
    assignees: issue.assignees ?? [],
    hasOpenReadyPr,
    hasOpenDraftPr,
  })

  const currentLabels = Array.isArray(issue.labels)
    ? issue.labels.map(label => (typeof label === 'string' ? label : label?.name)).filter(Boolean)
    : []
  const currentByLower = new Map(currentLabels.map(name => [name.toLowerCase(), name]))

  const managed = [
    { def: STATUS_LABELS.inProgress, want: desired.inProgress },
    { def: STATUS_LABELS.prOpen, want: desired.prOpen },
  ]

  const toAddDefs = []
  const toRemoveNames = []

  for (const { def, want } of managed) {
    const existingName = currentByLower.get(def.name.toLowerCase())
    if (want && !existingName) {
      toAddDefs.push(def)
    } else if (!want && existingName) {
      // 拉取 timeline 失败且 Issue 仍开放时保守跳过删除，防止误删仍在进行的标签。
      if (timelineFailed && issue.state === 'open') continue
      toRemoveNames.push(existingName)
    }
  }

  const added = []
  if (toAddDefs.length > 0) {
    for (const def of toAddDefs) {
      await ensureLabelExists(client, def)
    }
    const names = toAddDefs.map(def => def.name)
    await client.addLabels(issueNumber, names)
    added.push(...names)
  }

  const removed = []
  for (const name of toRemoveNames) {
    await client.removeLabel(issueNumber, name)
    removed.push(name)
  }

  return { issueNumber, added, removed, desired }
}

/**
 * 读取零权限触发器上传的 PR 信号文件；缺失或解析失败时返回 null。
 */
export function readPrSignalFile(signalPath, logger = console) {
  if (!signalPath || !fs.existsSync(signalPath)) return null
  try {
    const parsed = JSON.parse(fs.readFileSync(signalPath, 'utf8'))
    return parsed && typeof parsed === 'object' ? parsed : null
  } catch (err) {
    logger.warn?.(`Failed to read PR signal file "${signalPath}": ${err?.message ?? err}`)
    return null
  }
}

/**
 * 处理 `issues`、`pull_request` / `pull_request_target` 与 `workflow_run` 事件并同步相关 Issue 的状态标签。
 */
export async function handleStatusLabelEvent(
  eventName,
  payload,
  client,
  repoFullName = '',
  logger = console,
  options = {},
) {
  if (eventName === 'issues') {
    const issue = payload?.issue
    if (!issue || issue.pull_request || !issue.number) {
      return { event: eventName, results: [] }
    }
    const res = await syncIssueStatusLabels(issue.number, client, { repoFullName, logger })
    return { event: eventName, results: [res] }
  }

  if (eventName === 'workflow_run') {
    const conclusion = payload?.workflow_run?.conclusion
    if (conclusion && conclusion !== 'success') {
      return { event: eventName, skipped: true, reason: 'trigger_not_success', results: [] }
    }

    const signal = options?.prSignal ?? null
    const signalPrNumber = signal?.prNumber
    const fallbackPrNumber = payload?.workflow_run?.pull_requests?.[0]?.number
    const prNumber = Number.isInteger(signalPrNumber) && signalPrNumber > 0
      ? signalPrNumber
      : Number.isInteger(fallbackPrNumber) && fallbackPrNumber > 0
        ? fallbackPrNumber
        : null
    if (!prNumber) {
      return { event: eventName, skipped: true, reason: 'missing_pr_number', results: [] }
    }

    const pr = await client.getPullRequest(prNumber)
    if (!pr) {
      return { event: eventName, skipped: true, reason: 'pr_not_found', results: [] }
    }

    const action = typeof signal?.action === 'string' ? signal.action : ''
    const prevBody = action === 'edited' && typeof signal?.prevBody === 'string'
      ? signal.prevBody
      : ''
    const syntheticPayload = {
      action,
      pull_request: pr,
      changes: action === 'edited' ? { body: { from: prevBody } } : undefined,
    }
    const synced = await handleStatusLabelEvent('pull_request', syntheticPayload, client, repoFullName, logger)
    return { event: eventName, prNumber, results: synced.results }
  }

  if (eventName === 'pull_request' || eventName === 'pull_request_target') {
    const pr = payload?.pull_request
    if (!pr || !pr.number) {
      return { event: eventName, results: [] }
    }

    const currIssues = parseClosingIssueNumbers(pr.body, repoFullName)
    const prevIssues = payload.action === 'edited'
      ? parseClosingIssueNumbers(payload.changes?.body?.from, repoFullName)
      : []

    const targetIssues = [...new Set([...currIssues, ...prevIssues])].sort((a, b) => a - b)
    const currSet = new Set(currIssues)
    const results = []

    for (const issueNumber of targetIssues) {
      const stillLinkedOpen = currSet.has(issueNumber) && pr.state === 'open'
      const knownPr = stillLinkedOpen
        ? { number: pr.number, state: 'open', draft: Boolean(pr.draft) }
        : null
      const excludePrNumber = stillLinkedOpen ? null : pr.number
      const res = await syncIssueStatusLabels(issueNumber, client, {
        repoFullName,
        knownPr,
        excludePrNumber,
        logger,
      })
      results.push(res)
    }

    return { event: eventName, results }
  }

  return { event: eventName, results: [] }
}

/**
 * CLI 入口：由 GitHub Actions 在 Issue 或 PR 生命周期事件中调用。
 */
export async function main(env = process.env, logger = console) {
  const eventName = env.GITHUB_EVENT_NAME ?? ''
  const eventPath = env.GITHUB_EVENT_PATH
  const repository = env.GITHUB_REPOSITORY ?? ''
  const token = env.GITHUB_TOKEN ?? ''
  const apiBaseUrl = env.GITHUB_API_URL || 'https://api.github.com'

  if (!eventPath) throw new Error('Missing GITHUB_EVENT_PATH.')
  const [owner, repo] = repository.split('/')
  if (!owner || !repo) throw new Error(`Invalid GITHUB_REPOSITORY: "${repository}".`)

  const payload = JSON.parse(fs.readFileSync(eventPath, 'utf8'))
  const client = createGitHubClient({ token, apiBaseUrl, owner, repo })
  const prSignal = eventName === 'workflow_run'
    ? readPrSignalFile(env.PR_SIGNAL_PATH, logger)
    : null
  const result = await handleStatusLabelEvent(eventName, payload, client, repository, logger, { prSignal })
  logger.log?.(`issue-status-labels result: ${JSON.stringify(result)}`)
  return result
}

const isDirectRun = process.argv[1]
  && path.resolve(process.argv[1]) === fileURLToPath(import.meta.url)

if (isDirectRun) {
  main().catch(err => {
    console.error(err?.stack ?? err)
    process.exitCode = 1
  })
}
