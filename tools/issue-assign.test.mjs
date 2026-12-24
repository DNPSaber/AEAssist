import assert from 'node:assert/strict'
import { test } from 'node:test'
import {
  createGitHubClient,
  handleIssueCommentEvent,
  parseIssueCommand,
} from './issue-assign.mjs'

function makePayload({
  number = 42,
  commentId = 1001,
  body = '/assign',
  actor = 'alice',
  userType = 'User',
  isPullRequest = false,
  snapshotAssignees = [],
  snapshotState = 'open',
} = {}) {
  const issue = {
    number,
    state: snapshotState,
    assignees: snapshotAssignees.map(login => ({ login })),
  }
  if (isPullRequest) {
    issue.pull_request = { url: 'https://api.github.com/repos/o/r/pulls/42' }
  }
  return {
    issue,
    comment: {
      id: commentId,
      body,
      user: { login: actor, type: userType },
    },
  }
}

function makeFakeClient({
  liveState = 'open',
  liveAssignees = [],
  liveIsPullRequest = false,
  addResult = null,
  reactionError = null,
} = {}) {
  const calls = []
  const client = {
    calls,
    async getIssue(issueNumber) {
      calls.push({ op: 'getIssue', issueNumber })
      const issue = {
        number: issueNumber,
        state: liveState,
        assignees: liveAssignees.map(login => ({ login })),
      }
      if (liveIsPullRequest) {
        issue.pull_request = { url: `https://api.github.com/repos/o/r/pulls/${issueNumber}` }
      }
      return issue
    },
    async addAssignees(issueNumber, assignees) {
      calls.push({ op: 'addAssignees', issueNumber, assignees })
      if (addResult !== null) return addResult
      return { assignees: [...liveAssignees, ...assignees].map(login => ({ login })) }
    },
    async removeAssignees(issueNumber, assignees) {
      calls.push({ op: 'removeAssignees', issueNumber, assignees })
      const removeSet = new Set(assignees.map(a => a.toLowerCase()))
      return {
        assignees: liveAssignees
          .filter(login => !removeSet.has(login.toLowerCase()))
          .map(login => ({ login })),
      }
    },
    async createComment(issueNumber, body) {
      calls.push({ op: 'createComment', issueNumber, body })
      return { id: 2001, body }
    },
    async createCommentReaction(commentId, content) {
      calls.push({ op: 'createCommentReaction', commentId, content })
      if (reactionError) throw reactionError
      return { id: 3001, content }
    },
  }
  return client
}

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

test('parseIssueCommand parses standalone commands, rejects extra args, and ignores prose', () => {
  assert.deepEqual(parseIssueCommand('/assign'), { kind: 'assign' })
  assert.deepEqual(parseIssueCommand('  /ASSIGN\r\n'), { kind: 'assign' })
  assert.deepEqual(parseIssueCommand('/unassign'), { kind: 'unassign' })
  assert.deepEqual(parseIssueCommand('\n  /UnAssign  \n'), { kind: 'unassign' })

  assert.deepEqual(parseIssueCommand('/assign @bob'), { kind: 'invalid_args', command: 'assign' })
  assert.deepEqual(parseIssueCommand('/unassign bob'), { kind: 'invalid_args', command: 'unassign' })

  assert.equal(parseIssueCommand(''), null)
  assert.equal(parseIssueCommand('   '), null)
  assert.equal(parseIssueCommand('你可以评论 /assign 来认领'), null)
  assert.equal(parseIssueCommand('/assign\n我想顺便问一下进度'), null)
  assert.equal(parseIssueCommand('/assign-me'), null)
})

test('handleIssueCommentEvent assigns open unassigned issue and verifies response', async () => {
  const client = makeFakeClient({ liveState: 'open', liveAssignees: [] })
  const result = await handleIssueCommentEvent(makePayload({ actor: 'alice', body: '/assign' }), client, makeLogger())

  assert.deepEqual(result, { action: 'assigned', assignee: 'alice' })
  assert.deepEqual(
    client.calls.map(c => c.op),
    ['getIssue', 'addAssignees', 'createCommentReaction', 'createComment'],
  )
  assert.deepEqual(client.calls[1].assignees, ['alice'])
  assert.equal(client.calls[2].content, 'rocket')
  assert.match(client.calls[3].body, /@alice/)
  assert.match(client.calls[3].body, /\/unassign/)
})

test('handleIssueCommentEvent uses live issue state to prevent concurrent double assign', async () => {
  // Event snapshot claims empty assignees, while live API already has alice.
  const client = makeFakeClient({ liveState: 'open', liveAssignees: ['alice'] })
  const payload = makePayload({ actor: 'bob', body: '/assign', snapshotAssignees: [] })
  const result = await handleIssueCommentEvent(payload, client, makeLogger())

  assert.deepEqual(result, { action: 'already_assigned', assignees: ['alice'] })
  assert.deepEqual(client.calls.map(c => c.op), ['getIssue', 'createComment'])
  assert.match(client.calls[1].body, /@alice/)
  assert.doesNotMatch(client.calls[1].body, /#\d+/)
})

test('handleIssueCommentEvent handles duplicate self-assign with reaction and message', async () => {
  const client = makeFakeClient({ liveState: 'open', liveAssignees: ['Alice'] })
  const result = await handleIssueCommentEvent(makePayload({ actor: 'alice', body: '/assign' }), client, makeLogger())

  assert.deepEqual(result, { action: 'already_self', assignee: 'Alice' })
  assert.deepEqual(client.calls.map(c => c.op), ['getIssue', 'createCommentReaction', 'createComment'])
  assert.equal(client.calls[1].content, '+1')
  assert.match(client.calls[2].body, /@Alice/)
})

test('handleIssueCommentEvent reports failure when addAssignees returns without applying user', async () => {
  const logger = makeLogger()
  const client = makeFakeClient({
    liveState: 'open',
    liveAssignees: [],
    addResult: { assignees: [] },
  })
  const result = await handleIssueCommentEvent(makePayload({ actor: 'alice', body: '/assign' }), client, logger)

  assert.deepEqual(result, { action: 'assign_failed', assignee: 'alice' })
  assert.equal(logger.warns.length, 1)
  assert.equal(client.calls.some(c => c.op === 'createCommentReaction'), false)
  assert.match(client.calls.at(-1).body, /无法自动将本 Issue 指派给 @alice/)
})

test('handleIssueCommentEvent refuses /assign and /unassign on closed issues', async () => {
  const assignClient = makeFakeClient({ liveState: 'closed', liveAssignees: [] })
  const assignRes = await handleIssueCommentEvent(makePayload({ actor: 'alice', body: '/assign' }), assignClient, makeLogger())
  assert.deepEqual(assignRes, { action: 'closed' })
  assert.deepEqual(assignClient.calls.map(c => c.op), ['getIssue', 'createComment'])

  const unassignClient = makeFakeClient({ liveState: 'closed', liveAssignees: ['alice'] })
  const unassignRes = await handleIssueCommentEvent(makePayload({ actor: 'alice', body: '/unassign' }), unassignClient, makeLogger())
  assert.deepEqual(unassignRes, { action: 'closed' })
  assert.deepEqual(unassignClient.calls.map(c => c.op), ['getIssue', 'createComment'])
})

test('handleIssueCommentEvent unassigns only the commenting user with case-insensitive match', async () => {
  const client = makeFakeClient({ liveState: 'open', liveAssignees: ['Alice', 'bob'] })
  const result = await handleIssueCommentEvent(makePayload({ actor: 'alice', body: '/unassign' }), client, makeLogger())

  assert.deepEqual(result, { action: 'unassigned', assignee: 'Alice' })
  assert.deepEqual(client.calls.map(c => c.op), ['getIssue', 'removeAssignees', 'createCommentReaction', 'createComment'])
  assert.deepEqual(client.calls[1].assignees, ['Alice'])
  assert.match(client.calls[3].body, /@Alice/)
})

test('handleIssueCommentEvent rejects /unassign when unassigned or owned by someone else', async () => {
  const emptyClient = makeFakeClient({ liveState: 'open', liveAssignees: [] })
  const emptyRes = await handleIssueCommentEvent(makePayload({ actor: 'alice', body: '/unassign' }), emptyClient, makeLogger())
  assert.deepEqual(emptyRes, { action: 'not_assigned' })
  assert.deepEqual(emptyClient.calls.map(c => c.op), ['getIssue', 'createComment'])

  const otherClient = makeFakeClient({ liveState: 'open', liveAssignees: ['bob'] })
  const otherRes = await handleIssueCommentEvent(makePayload({ actor: 'alice', body: '/unassign' }), otherClient, makeLogger())
  assert.deepEqual(otherRes, { action: 'cannot_unassign_other', assignees: ['bob'] })
  assert.deepEqual(otherClient.calls.map(c => c.op), ['getIssue', 'createComment'])
  assert.match(otherClient.calls[1].body, /@bob/)
})

test('handleIssueCommentEvent rejects arguments attempting to assign or unassign others', async () => {
  const client = makeFakeClient({ liveState: 'open', liveAssignees: ['bob'] })
  const result = await handleIssueCommentEvent(makePayload({ actor: 'alice', body: '/assign @charlie' }), client, makeLogger())

  assert.deepEqual(result, { action: 'invalid_args' })
  assert.deepEqual(client.calls.map(c => c.op), ['getIssue', 'createComment'])
  assert.match(client.calls[1].body, /不支持代替他人认领或移除他人/)
})

test('handleIssueCommentEvent ignores PR comments, bots, and prose with zero API calls', async () => {
  const client = makeFakeClient()
  assert.deepEqual(await handleIssueCommentEvent(makePayload({ isPullRequest: true }), client, makeLogger()), { action: 'ignored' })
  assert.deepEqual(await handleIssueCommentEvent(makePayload({ userType: 'Bot' }), client, makeLogger()), { action: 'ignored' })
  assert.deepEqual(await handleIssueCommentEvent(makePayload({ body: '讨论一下 /assign 机制' }), client, makeLogger()), { action: 'ignored' })
  assert.equal(client.calls.length, 0)

  const prFromLiveClient = makeFakeClient({ liveIsPullRequest: true })
  assert.deepEqual(await handleIssueCommentEvent(makePayload({ body: '/assign' }), prFromLiveClient, makeLogger()), { action: 'ignored' })
  assert.deepEqual(prFromLiveClient.calls.map(c => c.op), ['getIssue'])
})

test('handleIssueCommentEvent continues when reaction call fails', async () => {
  const logger = makeLogger()
  const client = makeFakeClient({
    liveState: 'open',
    liveAssignees: [],
    reactionError: new Error('HTTP 403'),
  })
  const result = await handleIssueCommentEvent(makePayload({ actor: 'alice', body: '/assign' }), client, logger)

  assert.deepEqual(result, { action: 'assigned', assignee: 'alice' })
  assert.equal(logger.warns.length, 1)
  assert.equal(client.calls.some(c => c.op === 'createComment'), true)
})

test('createGitHubClient sends expected REST requests and throws on non-2xx responses', async () => {
  const requests = []
  const client = createGitHubClient({
    token: 'test-token',
    apiBaseUrl: 'https://api.github.com/',
    owner: 'AEAssistDev',
    repo: 'AEAssist',
    async fetchImpl(url, init) {
      requests.push({ url, init })
      return {
        ok: true,
        status: 200,
        text: async () => JSON.stringify({ ok: true }),
      }
    },
  })

  await client.getIssue(180)
  await client.addAssignees(180, ['alice'])
  await client.removeAssignees(180, ['alice'])
  await client.createComment(180, 'hello')
  await client.createCommentReaction(999, 'rocket')

  assert.equal(requests.length, 5)
  assert.equal(requests[0].init.method, 'GET')
  assert.equal(requests[0].url, 'https://api.github.com/repos/AEAssistDev/AEAssist/issues/180')
  assert.equal(requests[0].init.headers.Authorization, 'Bearer test-token')
  assert.equal(requests[1].init.method, 'POST')
  assert.equal(requests[1].url, 'https://api.github.com/repos/AEAssistDev/AEAssist/issues/180/assignees')
  assert.deepEqual(JSON.parse(requests[1].init.body), { assignees: ['alice'] })
  assert.equal(requests[2].init.method, 'DELETE')
  assert.equal(requests[2].url, 'https://api.github.com/repos/AEAssistDev/AEAssist/issues/180/assignees')
  assert.deepEqual(JSON.parse(requests[2].init.body), { assignees: ['alice'] })
  assert.equal(requests[3].init.method, 'POST')
  assert.equal(requests[3].url, 'https://api.github.com/repos/AEAssistDev/AEAssist/issues/180/comments')
  assert.equal(requests[4].url, 'https://api.github.com/repos/AEAssistDev/AEAssist/issues/comments/999/reactions')

  const failingClient = createGitHubClient({
    token: 'test-token',
    owner: 'AEAssistDev',
    repo: 'AEAssist',
    async fetchImpl() {
      return {
        ok: false,
        status: 422,
        text: async () => '{"message":"Validation Failed"}',
      }
    },
  })
  await assert.rejects(() => failingClient.addAssignees(180, ['alice']), /HTTP 422/)
})

test('handleIssueCommentEvent syncs in-progress label on assign and unassign', async () => {
  function makeLabelAwareClient({ initialAssignees = [], initialLabels = [], timeline = [] } = {}) {
    let currentAssignees = [...initialAssignees]
    let currentLabels = [...initialLabels]
    const labelStore = new Set(['in-progress'])
    const calls = []
    return {
      calls,
      getLabels: () => currentLabels,
      async getIssue(issueNumber) {
        calls.push({ op: 'getIssue', issueNumber })
        return {
          number: issueNumber,
          state: 'open',
          assignees: currentAssignees.map(login => ({ login })),
          labels: currentLabels.map(name => ({ name })),
        }
      },
      async addAssignees(issueNumber, assignees) {
        calls.push({ op: 'addAssignees', issueNumber, assignees })
        currentAssignees = [...new Set([...currentAssignees, ...assignees])]
        return { assignees: currentAssignees.map(login => ({ login })) }
      },
      async removeAssignees(issueNumber, assignees) {
        calls.push({ op: 'removeAssignees', issueNumber, assignees })
        const drop = new Set(assignees.map(a => a.toLowerCase()))
        currentAssignees = currentAssignees.filter(l => !drop.has(l.toLowerCase()))
        return { assignees: currentAssignees.map(login => ({ login })) }
      },
      async listIssueTimeline() {
        calls.push({ op: 'listIssueTimeline' })
        return timeline
      },
      async getLabel(name) {
        return labelStore.has(name.toLowerCase()) ? { name } : null
      },
      async createLabel(def) {
        labelStore.add(def.name.toLowerCase())
        return def
      },
      async addLabels(issueNumber, labels) {
        calls.push({ op: 'addLabels', issueNumber, labels })
        currentLabels = [...new Set([...currentLabels, ...labels])]
        return currentLabels.map(name => ({ name }))
      },
      async removeLabel(issueNumber, labelName) {
        calls.push({ op: 'removeLabel', issueNumber, labelName })
        currentLabels = currentLabels.filter(n => n !== labelName)
        return currentLabels.map(name => ({ name }))
      },
      async createComment() { return { id: 1 } },
      async createCommentReaction() { return { id: 2 } },
    }
  }

  // /assign adds in-progress
  const assignClient = makeLabelAwareClient()
  await handleIssueCommentEvent(
    makePayload({ actor: 'alice', body: '/assign' }),
    assignClient,
    makeLogger(),
    { repoFullName: 'AEAssistDev/AEAssist' },
  )
  assert.deepEqual(assignClient.getLabels(), ['in-progress'])

  // /unassign with no open PR removes in-progress
  const unassignEmptyClient = makeLabelAwareClient({
    initialAssignees: ['alice'],
    initialLabels: ['in-progress'],
    timeline: [],
  })
  await handleIssueCommentEvent(
    makePayload({ actor: 'alice', body: '/unassign' }),
    unassignEmptyClient,
    makeLogger(),
    { repoFullName: 'AEAssistDev/AEAssist' },
  )
  assert.deepEqual(unassignEmptyClient.getLabels(), [])

  // /unassign with an open linked PR keeps in-progress and adds pr-open
  const unassignWithPrClient = makeLabelAwareClient({
    initialAssignees: ['alice'],
    initialLabels: ['in-progress'],
    timeline: [{
      event: 'cross-referenced',
      source: {
        issue: {
          number: 99,
          state: 'open',
          draft: false,
          body: 'Closes #42',
          pull_request: { url: 'https://api.github.com/repos/AEAssistDev/AEAssist/pulls/99' },
          repository: { full_name: 'AEAssistDev/AEAssist' },
        },
      },
    }],
  })
  await handleIssueCommentEvent(
    makePayload({ actor: 'alice', body: '/unassign' }),
    unassignWithPrClient,
    makeLogger(),
    { repoFullName: 'AEAssistDev/AEAssist' },
  )
  assert.deepEqual(unassignWithPrClient.getLabels(), ['in-progress', 'pr-open'])
})
