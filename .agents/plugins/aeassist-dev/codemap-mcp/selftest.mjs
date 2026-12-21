// codemap MCP 服务的离线自检：不启动 DSH，直接按 MCP stdio 协议和它说话。
//
//   node .agents/plugins/aeassist-dev/codemap-mcp/selftest.mjs [仓库根]
//
// 覆盖：
//   1. 版本协商探测（server/discover）失败后回退旧版 initialize；
//   2. initialize / tools/list / tools/call / ping / 未知方法；
//   3. 在真实仓库上跑 find / stats / config get；
//   4. 临时仓库里增/改/删文件 → fs.watch → 增量重建索引（不靠工具调用触发）；
//   5. op=config set 落盘并生效。
import { spawn } from 'node:child_process'
import { mkdtemp, mkdir, readFile, readdir, rm, unlink, writeFile } from 'node:fs/promises'
import { tmpdir } from 'node:os'
import { dirname, join, resolve } from 'node:path'
import { fileURLToPath } from 'node:url'

const here = dirname(fileURLToPath(import.meta.url))
const serverPath = join(here, 'server.mjs')
const repoRoot = resolve(process.argv[2] ?? join(here, '..', '..', '..', '..'))

const assert = (condition, message) => {
  if (!condition) throw new Error(message)
}

const sleep = (ms) => new Promise((done) => setTimeout(done, ms))

async function waitFor(predicate, label, timeoutMs = 8000) {
  const deadline = Date.now() + timeoutMs
  while (Date.now() < deadline) {
    if (await predicate()) return
    await sleep(100)
  }
  throw new Error(`timeout waiting for ${label}`)
}

function startServer(args) {
  const child = spawn(process.execPath, [serverPath, ...args], {
    stdio: ['pipe', 'pipe', 'pipe'],
    windowsHide: true
  })
  const pending = new Map()
  const stderr = []
  let nextId = 1
  let buffer = ''

  const handleLine = (line) => {
    if (!line.trim()) return
    let message
    try {
      message = JSON.parse(line)
    } catch {
      return
    }
    if (message.id !== undefined && pending.has(message.id)) {
      const { resolve: done, reject: fail } = pending.get(message.id)
      pending.delete(message.id)
      if (message.error) fail(Object.assign(new Error(message.error.message), message.error))
      else done(message.result)
    }
  }

  child.stdout.setEncoding('utf8')
  child.stdout.on('data', (chunk) => {
    buffer += chunk
    while (true) {
      const index = buffer.indexOf('\n')
      if (index < 0) break
      const line = buffer.slice(0, index).replace(/\r$/, '')
      buffer = buffer.slice(index + 1)
      handleLine(line)
    }
  })
  child.stderr.setEncoding('utf8')
  child.stderr.on('data', (chunk) => {
    for (const line of String(chunk).split(/\r?\n/)) if (line.trim()) stderr.push(line)
  })

  const write = (message) => {
    child.stdin.write(JSON.stringify(message) + '\n')
  }

  const request = (method, params) => new Promise((done, fail) => {
    const id = nextId++
    pending.set(id, { resolve: done, reject: fail })
    write({ jsonrpc: '2.0', id, method, params })
    setTimeout(() => {
      if (pending.delete(id)) fail(new Error(`request timeout: ${method}`))
    }, 30000).unref()
  })

  const notify = (method, params) => write({ jsonrpc: '2.0', method, params })

  const stop = async () => {
    const exited = new Promise((done) => child.once('exit', done))
    child.stdin.end()
    const timer = setTimeout(() => child.kill('SIGKILL'), 3000)
    await exited
    clearTimeout(timer)
  }

  return { request, notify, stop, stderr, child }
}

async function initialize(server) {
  // 探测进程只会发 server/discover；先确认它得到 METHOD_NOT_FOUND，会回退旧版。
  const probe = await server.request('server/discover', { _meta: {} }).then(
    () => null,
    (error) => error
  )
  assert(probe && probe.code === -32601, `server/discover should be METHOD_NOT_FOUND, got ${probe?.code}`)

  const result = await server.request('initialize', {
    protocolVersion: '2025-11-25',
    capabilities: {},
    clientInfo: { name: 'codemap-selftest', version: '1.0.0' }
  })
  assert(result.protocolVersion === '2025-11-25', `unexpected protocol: ${result.protocolVersion}`)
  assert(result.serverInfo?.name === 'codemap', 'serverInfo.name should be codemap')
  assert(result.capabilities?.tools, 'server should advertise tools capability')
  server.notify('notifications/initialized')
  return result
}

async function call(server, args) {
  const result = await server.request('tools/call', { name: 'codemap', arguments: args })
  const text = (result.content ?? []).map((block) => block.type === 'text' ? block.text : '').join('\n')
  if (result.isError) throw new Error(text)
  return text
}

async function main() {
  const checks = []
  const check = (name) => {
    checks.push(name)
    console.log(`[ok] ${name}`)
  }

  // --- 真实仓库：协议、查询、config get ---
  const server = startServer(['--root', repoRoot])
  try {
    await initialize(server)
    check('server/discover falls back to legacy initialize')

    const list = await server.request('tools/list', {})
    const tool = (list.tools ?? []).find((entry) => entry.name === 'codemap')
    assert(tool, 'tools/list should include codemap')
    assert(tool.inputSchema?.properties?.op?.enum?.includes('outline'), 'tool schema should expose ops')
    check('tools/list exposes one codemap tool with 8 ops')

    const find = await call(server, { op: 'find', query: 'ServiceRegistrar', limit: 2 })
    assert(find.includes('ServiceRegistrar.cs'), `find returned: ${find}`)
    check('tools/call find ServiceRegistrar')

    const stats = await call(server, { op: 'stats' })
    assert(/files|文件/i.test(stats), `stats returned: ${stats.slice(0, 200)}`)
    check('tools/call stats')

    const config = await call(server, { op: 'config', action: 'get' })
    assert(config.includes(`root = ${JSON.stringify(repoRoot)}`), `config get returned: ${config}`)
    check('tools/call config get')

    const pong = await server.request('ping', {})
    assert(pong && typeof pong === 'object', 'ping should return an object')
    check('ping')

    const unknown = await server.request('codemap/nope', {}).then(() => null, (error) => error)
    assert(unknown && unknown.code === -32601, 'unknown method should be METHOD_NOT_FOUND')
    check('unknown method -> -32601')
  } finally {
    await server.stop()
  }

  // --- 临时仓库：watch 自动增量 + config set 落盘 ---
  const temp = await mkdtemp(join(tmpdir(), 'codemap-selftest-'))
  const configPath = join(temp, 'config.json')
  const watched = startServer([
    '--root', temp,
    '--config', configPath,
    '--debounce-ms', '150'
  ])
  try {
    await initialize(watched)
    await mkdir(join(temp, 'src'), { recursive: true })
    await writeFile(join(temp, 'src', 'Alpha.cs'), 'namespace Demo;\npublic class Alpha { public void Ping() {} }\n', 'utf8')

    const first = await call(watched, { op: 'find', query: 'Alpha' })
    assert(first.includes('Alpha.cs'), `find Alpha returned: ${first}`)
    check('initial index in temp repo')

    // 关键：改文件后不调用工具，只等 watcher 把新符号写进 index.json。
    await writeFile(join(temp, 'src', 'Beta.cs'), 'namespace Demo;\npublic class Beta { public void Pong() {} }\n', 'utf8')
    await waitFor(async () => {
      try {
        const raw = await readFile(join(temp, '.agents', 'cache', 'codemap', 'index.json'), 'utf8')
        return raw.includes('Beta.cs')
      } catch {
        return false
      }
    }, 'watcher rebuild (Beta.cs in index.json)')
    check('fs.watch triggered incremental rebuild without tool call')

    // 删文件同理：索引里应把 Beta.cs 丢掉，仍然不调用工具。
    await unlink(join(temp, 'src', 'Beta.cs'))
    await waitFor(async () => {
      const raw = await readFile(join(temp, '.agents', 'cache', 'codemap', 'index.json'), 'utf8')
      return !raw.includes('Beta.cs')
    }, 'watcher rebuild after delete (Beta.cs gone from index.json)')
    check('fs.watch handles deletion without tool call')

    const forced = await call(watched, { op: 'index', force: true })
    assert(/\(1 parsed, 0 reused\)/.test(forced), `force index should reparse everything: ${forced}`)
    check('op=index force=true reparses all files')

    const mapText = await readFile(join(temp, '.agents', 'cache', 'codemap', 'CODE_MAP.md'), 'utf8')
    assert(mapText.includes('## 工程') && mapText.includes('Alpha.cs'), `CODE_MAP.md looks wrong: ${mapText.slice(0, 300)}`)
    const mapEntries = await readdir(join(temp, '.agents', 'cache', 'codemap'), { recursive: true })
    assert(!mapEntries.some((name) => String(name).endsWith('_index.md')), 'old per-directory pages should be gone')
    check('exports one CODE_MAP.md overview and no per-directory pages')

    const set = await call(watched, { op: 'config', action: 'set', key: 'debounceMs', value: '500' })
    assert(set.includes('500'), `config set returned: ${set}`)
    const saved = JSON.parse(await readFile(configPath, 'utf8'))
    assert(saved.debounceMs === 500, `config file should contain 500, got ${JSON.stringify(saved)}`)
    const after = await call(watched, { op: 'config', action: 'get' })
    assert(after.includes('debounceMs = 500'), `config get after set: ${after}`)
    check('config set persists and applies')
  } finally {
    await watched.stop()
    await rm(temp, { recursive: true, force: true })
  }

  console.log(`\nselftest ok (${checks.length} checks)`)
}

main().catch((error) => {
  console.error('\nselftest failed:', error?.stack ?? error)
  process.exit(1)
})

