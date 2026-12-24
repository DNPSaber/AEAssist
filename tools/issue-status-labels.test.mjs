import assert from 'node:assert/strict'
import fs from 'node:fs'
import os from 'node:os'
import path from 'node:path'
import { test } from 'node:test'
import {
  computeDesiredStatusLabels,
  createGitHubClient,
  handleStatusLabelEvent,
  inspectLinkedPrState,
  parseClosingIssueNumbers,
  readPrSignalFile,
  STATUS_LABELS,
  syncIssueStatusLabels,
} from './issue-status-labels.mjs'

function makeLogger() {
  const logs = []
  const warns = []
  return {
    logs,
    warns,
    log: msg => logs.push(msg),
    warn: msg => warns.push(msg),
  }
}

function makeFakeClient({
  issues = {},
  pullRequests = {},
  timelines = {},
  existingLabels = [],
  timelineError = null,
} = {}) {
  const calls = []
  const labelStore = new Set(existingLabels.map(l => l.toLowerCase()))

  const client = {
    calls,
    labelStore,
    async getIssue(issueNumber) {
      calls.push({ op: 'getIssue', issueNumber })
      const issue = issues[issueNumber]
      if (!issue) return null
      return {
        number: issueNumber,
        state: issue.state ?? 'open',
        assignees: (issue.assignees ?? []).map(login => ({ login })),
        labels: (issue.labels ?? []).map(name => ({ name })),
        ...(issue.pull_request ? { pull_request: issue.pull_request } : {}),
      }
    },
    async getPullRequest(prNumber) {
      calls.push({ op: 'getPullRequest', prNumber })
      const pr = pullRequests[prNumber]
      if (!pr) return null
      return {
        number: prNumber,
        state: pr.state ?? 'open',
        draft: Boolean(pr.draft),
        body: pr.body ?? '',
      }
    },
    async listIssueTimeline(issueNumber) {
      calls.push({ op: 'listIssueTimeline', issueNumber })
      if (timelineError) throw timelineError
      return timelines[issueNumber] ?? []
    },
    async getLabel(name) {
      calls.push({ op: 'getLabel', name })
      return labelStore.has(name.toLowerCase()) ? { name } : null
    },
    async createLabel(def) {
      calls.push({ op: 'createLabel', def })
      labelStore.add(def.name.toLowerCase())
      return def
    },
    async addLabels(issueNumber, labels) {
      calls.push({ op: 'addLabels', issueNumber, labels })
      const target = issues[issueNumber]
      target.labels = [...new Set([...(target.labels ?? []), ...labels])]
      return target.labels.map(name => ({ name }))
    },
    async removeLabel(issueNumber, labelName) {
      calls.push({ op: 'removeLabel', issueNumber, labelName })
      const target = issues[issueNumber]
      target.labels = (target.labels ?? []).filter(n => n !== labelName)
      return target.labels.map(name => ({ name }))
    },
  }

  return client
}

function crossRefPr({
  number,
  state = 'open',
  draft = false,
  body = '',
  repoFullName = 'AEAssistDev/AEAssist',
}) {
  return {
    event: 'cross-referenced',
    source: {
      issue: {
        number,
        state,
        draft,
        body,
        pull_request: { url: `https://api.github.com/repos/${repoFullName}/pulls/${number}` },
        repository: { full_name: repoFullName },
      },
    },
  }
}

test('parseClosingIssueNumbers parses GitHub closing keywords and ignores noise', () => {
  const body = [
    'Closes #180',
    'Fixes: #181, #182 and #180',
    'Resolves AEAssistDev/AEAssist#183',
    'Fixed https://github.com/AEAssistDev/AEAssist/issues/184',
    'Closes OtherOrg/OtherRepo#999',
    'Fixed https://github.com/OtherOrg/OtherRepo/issues/888',
    'Related to #101',
    'Refs #102',
    '<!-- Closes #200 -->',
    'Inline `Closes #201` ignored',
    '```',
    'Closes #202',
    '```',
    '~~~',
    'Fixes #203',
    '~~~',
  ].join('\n')

  assert.deepEqual(
    parseClosingIssueNumbers(body, 'AEAssistDev/AEAssist'),
    [180, 181, 182, 183, 184],
  )
  assert.deepEqual(parseClosingIssueNumbers('', 'AEAssistDev/AEAssist'), [])
})

test('computeDesiredStatusLabels handles full open/closed/assignee/PR matrix', () => {
  assert.deepEqual(
    computeDesiredStatusLabels({ state: 'closed', assignees: ['a'], hasOpenReadyPr: true, hasOpenDraftPr: true }),
    { inProgress: false, prOpen: false },
  )
  assert.deepEqual(
    computeDesiredStatusLabels({ state: 'open', assignees: [], hasOpenReadyPr: false, hasOpenDraftPr: false }),
    { inProgress: false, prOpen: false },
  )
  assert.deepEqual(
    computeDesiredStatusLabels({ state: 'open', assignees: ['alice'], hasOpenReadyPr: false, hasOpenDraftPr: false }),
    { inProgress: true, prOpen: false },
  )
  assert.deepEqual(
    computeDesiredStatusLabels({ state: 'open', assignees: [], hasOpenReadyPr: false, hasOpenDraftPr: true }),
    { inProgress: true, prOpen: false },
  )
  assert.deepEqual(
    computeDesiredStatusLabels({ state: 'open', assignees: [], hasOpenReadyPr: true, hasOpenDraftPr: false }),
    { inProgress: true, prOpen: true },
  )
})

test('inspectLinkedPrState detects ready and draft closing PRs while excluding specified PR and foreign repos', () => {
  const events = [
    crossRefPr({ number: 10, state: 'open', draft: false, body: 'Closes #50' }),
    crossRefPr({ number: 11, state: 'open', draft: true, body: 'Fixes #50' }),
    crossRefPr({ number: 12, state: 'open', draft: false, body: 'Related to #50' }),
    crossRefPr({ number: 13, state: 'closed', draft: false, body: 'Closes #50' }),
    crossRefPr({ number: 14, state: 'open', draft: false, body: 'Closes #50', repoFullName: 'Other/Repo' }),
  ]

  assert.deepEqual(
    inspectLinkedPrState(events, { issueNumber: 50, repoFullName: 'AEAssistDev/AEAssist' }),
    { hasOpenReadyPr: true, hasOpenDraftPr: true },
  )
  assert.deepEqual(
    inspectLinkedPrState(events, { issueNumber: 50, repoFullName: 'AEAssistDev/AEAssist', excludePrNumber: 10 }),
    { hasOpenReadyPr: false, hasOpenDraftPr: true },
  )
})

test('syncIssueStatusLabels creates missing labels, is idempotent, and avoids deleting on timeline failure', async () => {
  const issues = {
    1: { state: 'open', assignees: ['alice'], labels: ['bug'] },
  }
  const client = makeFakeClient({ issues, existingLabels: [] })
  const first = await syncIssueStatusLabels(1, client, { repoFullName: 'AEAssistDev/AEAssist', logger: makeLogger() })
  assert.deepEqual(first.added, [STATUS_LABELS.inProgress.name])
  assert.deepEqual(first.removed, [])
  assert.equal(client.calls.some(c => c.op === 'createLabel' && c.def.name === 'in-progress'), true)

  // Second run is a no-op with zero write calls.
  client.calls.length = 0
  const second = await syncIssueStatusLabels(1, client, { repoFullName: 'AEAssistDev/AEAssist', logger: makeLogger() })
  assert.deepEqual(second.added, [])
  assert.deepEqual(second.removed, [])
  assert.equal(client.calls.some(c => c.op === 'addLabels' || c.op === 'removeLabel' || c.op === 'createLabel'), false)

  // Timeline failure on open issue conservatively keeps existing labels.
  const failingClient = makeFakeClient({
    issues: { 2: { state: 'open', assignees: [], labels: ['in-progress', 'pr-open'] } },
    timelineError: new Error('HTTP 502'),
  })
  const logger = makeLogger()
  const third = await syncIssueStatusLabels(2, failingClient, { repoFullName: 'AEAssistDev/AEAssist', logger })
  assert.deepEqual(third.removed, [])
  assert.equal(logger.warns.length, 1)
})

test('handleStatusLabelEvent handles issues assigned, unassigned, closed, and reopened', async () => {
  const issues = {
    10: { state: 'open', assignees: ['alice'], labels: [] },
    11: { state: 'open', assignees: [], labels: ['in-progress', 'pr-open'] },
    12: { state: 'open', assignees: [], labels: ['in-progress', 'pr-open'] },
  }
  const timelines = {
    11: [crossRefPr({ number: 201, state: 'open', draft: false, body: 'Closes #11' })],
    12: [],
  }
  const client = makeFakeClient({ issues, timelines, existingLabels: ['in-progress', 'pr-open'] })

  await handleStatusLabelEvent('issues', { action: 'assigned', issue: { number: 10 } }, client, 'AEAssistDev/AEAssist', makeLogger())
  assert.deepEqual(issues[10].labels, ['in-progress'])

  await handleStatusLabelEvent('issues', { action: 'unassigned', issue: { number: 11 } }, client, 'AEAssistDev/AEAssist', makeLogger())
  assert.deepEqual(issues[11].labels, ['in-progress', 'pr-open'])

  await handleStatusLabelEvent('issues', { action: 'unassigned', issue: { number: 12 } }, client, 'AEAssistDev/AEAssist', makeLogger())
  assert.deepEqual(issues[12].labels, [])

  issues[11].state = 'closed'
  await handleStatusLabelEvent('issues', { action: 'closed', issue: { number: 11 } }, client, 'AEAssistDev/AEAssist', makeLogger())
  assert.deepEqual(issues[11].labels, [])

  issues[11].state = 'open'
  await handleStatusLabelEvent('issues', { action: 'reopened', issue: { number: 11 } }, client, 'AEAssistDev/AEAssist', makeLogger())
  assert.deepEqual(issues[11].labels, ['in-progress', 'pr-open'])
})

test('handleStatusLabelEvent handles pull_request_target lifecycle including draft, edit, and close', async () => {
  const issues = {
    10: { state: 'open', assignees: [], labels: [] },
    11: { state: 'open', assignees: [], labels: [] },
  }
  const timelines = {
    10: [],
    11: [],
  }
  const client = makeFakeClient({ issues, timelines, existingLabels: ['in-progress', 'pr-open'] })

  // Opened as Draft -> only in-progress
  await handleStatusLabelEvent('pull_request_target', {
    action: 'opened',
    pull_request: { number: 300, state: 'open', draft: true, body: 'Closes #10' },
  }, client, 'AEAssistDev/AEAssist', makeLogger())
  assert.deepEqual(issues[10].labels, ['in-progress'])

  // Ready for review -> adds pr-open
  await handleStatusLabelEvent('pull_request_target', {
    action: 'ready_for_review',
    pull_request: { number: 300, state: 'open', draft: false, body: 'Closes #10' },
  }, client, 'AEAssistDev/AEAssist', makeLogger())
  assert.deepEqual(issues[10].labels, ['in-progress', 'pr-open'])

  // Converted back to draft -> removes pr-open, keeps in-progress
  await handleStatusLabelEvent('pull_request_target', {
    action: 'converted_to_draft',
    pull_request: { number: 300, state: 'open', draft: true, body: 'Closes #10' },
  }, client, 'AEAssistDev/AEAssist', makeLogger())
  assert.deepEqual(issues[10].labels, ['in-progress'])

  // Edited body from #10 to #11 -> clears #10, adds #11
  await handleStatusLabelEvent('pull_request_target', {
    action: 'edited',
    pull_request: { number: 300, state: 'open', draft: false, body: 'Closes #11' },
    changes: { body: { from: 'Closes #10' } },
  }, client, 'AEAssistDev/AEAssist', makeLogger())
  assert.deepEqual(issues[10].labels, [])
  assert.deepEqual(issues[11].labels, ['in-progress', 'pr-open'])

  // Closed PR #300 when another open Ready PR #301 also closes #11 -> keeps both labels
  timelines[11].push(crossRefPr({ number: 301, state: 'open', draft: false, body: 'Fixes #11' }))
  await handleStatusLabelEvent('pull_request_target', {
    action: 'closed',
    pull_request: { number: 300, state: 'closed', draft: false, body: 'Closes #11' },
  }, client, 'AEAssistDev/AEAssist', makeLogger())
  assert.deepEqual(issues[11].labels, ['in-progress', 'pr-open'])

  // Closed PR #301 with no other PRs -> clears both labels
  timelines[11].length = 0
  await handleStatusLabelEvent('pull_request_target', {
    action: 'closed',
    pull_request: { number: 301, state: 'closed', draft: false, body: 'Fixes #11' },
  }, client, 'AEAssistDev/AEAssist', makeLogger())
  assert.deepEqual(issues[11].labels, [])
})

test('handleStatusLabelEvent handles workflow_run lifecycle via authoritative getPullRequest', async () => {
  const issues = {
    20: { state: 'open', assignees: [], labels: [] },
    21: { state: 'open', assignees: [], labels: [] },
  }
  const pullRequests = {
    400: { state: 'open', draft: true, body: 'Closes #20' },
  }
  const timelines = { 20: [], 21: [] }
  const client = makeFakeClient({ issues, pullRequests, timelines, existingLabels: ['in-progress', 'pr-open'] })
  const runPayload = { workflow_run: { conclusion: 'success', pull_requests: [] } }

  // Opened as Draft -> only in-progress
  await handleStatusLabelEvent('workflow_run', runPayload, client, 'AEAssistDev/AEAssist', makeLogger(), {
    prSignal: { prNumber: 400, action: 'opened', prevBody: null },
  })
  assert.deepEqual(issues[20].labels, ['in-progress'])
  assert.equal(client.calls.some(c => c.op === 'getPullRequest' && c.prNumber === 400), true)

  // Ready for review -> adds pr-open
  pullRequests[400].draft = false
  await handleStatusLabelEvent('workflow_run', runPayload, client, 'AEAssistDev/AEAssist', makeLogger(), {
    prSignal: { prNumber: 400, action: 'ready_for_review', prevBody: null },
  })
  assert.deepEqual(issues[20].labels, ['in-progress', 'pr-open'])

  // Converted back to draft -> removes pr-open, keeps in-progress
  pullRequests[400].draft = true
  await handleStatusLabelEvent('workflow_run', runPayload, client, 'AEAssistDev/AEAssist', makeLogger(), {
    prSignal: { prNumber: 400, action: 'converted_to_draft', prevBody: null },
  })
  assert.deepEqual(issues[20].labels, ['in-progress'])

  // Edited body from #20 to #21 -> clears #20, adds #21
  pullRequests[400].draft = false
  pullRequests[400].body = 'Closes #21'
  await handleStatusLabelEvent('workflow_run', runPayload, client, 'AEAssistDev/AEAssist', makeLogger(), {
    prSignal: { prNumber: 400, action: 'edited', prevBody: 'Closes #20' },
  })
  assert.deepEqual(issues[20].labels, [])
  assert.deepEqual(issues[21].labels, ['in-progress', 'pr-open'])

  // Closed PR -> clears #21
  pullRequests[400].state = 'closed'
  await handleStatusLabelEvent('workflow_run', runPayload, client, 'AEAssistDev/AEAssist', makeLogger(), {
    prSignal: { prNumber: 400, action: 'closed', prevBody: null },
  })
  assert.deepEqual(issues[21].labels, [])
})

test('handleStatusLabelEvent handles workflow_run fallback and safe skips', async () => {
  const issues = { 30: { state: 'open', assignees: [], labels: [] } }
  const pullRequests = { 500: { state: 'open', draft: false, body: 'Fixes #30' } }
  const client = makeFakeClient({ issues, pullRequests, existingLabels: ['in-progress', 'pr-open'] })

  // No prSignal -> falls back to workflow_run.pull_requests[0].number
  const fallbackRes = await handleStatusLabelEvent('workflow_run', {
    workflow_run: { conclusion: 'success', pull_requests: [{ number: 500 }] },
  }, client, 'AEAssistDev/AEAssist', makeLogger())
  assert.equal(fallbackRes.prNumber, 500)
  assert.deepEqual(issues[30].labels, ['in-progress', 'pr-open'])

  // Trigger not success -> skipped
  client.calls.length = 0
  const failedTrigger = await handleStatusLabelEvent('workflow_run', {
    workflow_run: { conclusion: 'failure', pull_requests: [{ number: 500 }] },
  }, client, 'AEAssistDev/AEAssist', makeLogger(), { prSignal: { prNumber: 500, action: 'opened' } })
  assert.equal(failedTrigger.skipped, true)
  assert.equal(failedTrigger.reason, 'trigger_not_success')
  assert.equal(client.calls.length, 0)

  // Missing PR number -> skipped
  const missingPr = await handleStatusLabelEvent('workflow_run', {
    workflow_run: { conclusion: 'success', pull_requests: [] },
  }, client, 'AEAssistDev/AEAssist', makeLogger(), { prSignal: { prNumber: 0, action: 'opened' } })
  assert.equal(missingPr.skipped, true)
  assert.equal(missingPr.reason, 'missing_pr_number')

  // PR not found -> skipped
  const notFound = await handleStatusLabelEvent('workflow_run', {
    workflow_run: { conclusion: 'success', pull_requests: [{ number: 999 }] },
  }, client, 'AEAssistDev/AEAssist', makeLogger())
  assert.equal(notFound.skipped, true)
  assert.equal(notFound.reason, 'pr_not_found')
})

test('readPrSignalFile handles valid, missing, and invalid JSON files', () => {
  const tmpDir = fs.mkdtempSync(path.join(os.tmpdir(), 'ae4-pr-signal-'))
  try {
    const validPath = path.join(tmpDir, 'signal.json')
    fs.writeFileSync(validPath, JSON.stringify({ prNumber: 123, action: 'edited', prevBody: 'Closes #1' }), 'utf8')
    assert.deepEqual(readPrSignalFile(validPath), { prNumber: 123, action: 'edited', prevBody: 'Closes #1' })

    assert.equal(readPrSignalFile(path.join(tmpDir, 'missing.json')), null)
    assert.equal(readPrSignalFile(''), null)

    const badPath = path.join(tmpDir, 'bad.json')
    fs.writeFileSync(badPath, '{not json', 'utf8')
    const logger = makeLogger()
    assert.equal(readPrSignalFile(badPath, logger), null)
    assert.equal(logger.warns.length, 1)
  } finally {
    fs.rmSync(tmpDir, { recursive: true, force: true })
  }
})

test('createGitHubClient handles label 404, already_exists 422, pull 404, and timeline pagination', async () => {
  const requests = []
  const client = createGitHubClient({
    token: 't',
    owner: 'AEAssistDev',
    repo: 'AEAssist',
    async fetchImpl(url, init) {
      requests.push({ method: init.method, url, body: init.body })
      if (init.method === 'GET' && url.includes('/pulls/')) {
        return { ok: false, status: 404, text: async () => '' }
      }
      if (init.method === 'GET' && url.includes('/labels/')) {
        return { ok: false, status: 404, text: async () => '' }
      }
      if (init.method === 'POST' && url.endsWith('/AEAssist/labels')) {
        return { ok: false, status: 422, text: async () => '{"errors":[{"code":"already_exists"}]}' }
      }
      if (init.method === 'DELETE' && url.includes('/labels/')) {
        return { ok: false, status: 404, text: async () => '' }
      }
      if (init.method === 'GET' && url.includes('/timeline?')) {
        return {
          ok: true,
          status: 200,
          text: async () => JSON.stringify([{ event: 'cross-referenced' }]),
        }
      }
      return { ok: true, status: 200, text: async () => JSON.stringify([]) }
    },
  })

  assert.equal(await client.getPullRequest(999), null)
  assert.equal(await client.getLabel('in-progress'), null)
  assert.equal(await client.createLabel(STATUS_LABELS.inProgress), null)
  assert.equal(await client.removeLabel(10, 'in-progress'), null)
  await client.addLabels(10, ['in-progress'])
  const timeline = await client.listIssueTimeline(10)
  assert.equal(timeline.length, 1)
  assert.equal(requests.length, 6)
})
