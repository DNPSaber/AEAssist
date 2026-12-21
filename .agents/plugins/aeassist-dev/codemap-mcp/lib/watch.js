/**
 * watch — 索引的自动刷新：`fs.watch` 收变动 → 防抖 → 增量重建索引 → 重写分级地图。
 *
 * 所有重建都排在同一条 Promise 链上：文件事件、工具调用、配置变更不会同时改索引。
 * 变动事件只置脏并排一次防抖；重建期间再来的事件会在本轮结束后补一轮。
 */
import { watch as fsWatch } from 'node:fs'
import { join, resolve } from 'node:path'
import { ensureIndex, lastStats, DEFAULT_CACHE } from './indexer.js'
import { exportCodeMap } from './export.js'

/** 与 indexer 的忽略名单一致；另外把临时文件后缀挡掉。 */
const IGNORED = /(^|[\\/])(\.git|\.github|\.vs|\.idea|bin|obj|node_modules|Output|artifacts|\.superpowers|\.dsh|\.agents|\.claude|\.tmp|packages)([\\/]|$)/i
const TEMP_SUFFIX = /(\.tmp|\.swp|~|\.crswap|\.#)/i

/**
 * @param {object} options
 * @param {() => object} options.getConfig 当前配置（每次重建前重新取）
 * @param {(level: string, message: string) => void} [options.log] 日志出口（MCP 服务走 stderr）
 */
export function createIndexer({ getConfig, log = () => {} }) {
  let disposed = false
  let watchers = []
  let watchTargets = []
  let timer = null
  let chain = Promise.resolve()
  let buildingRoot = ''
  let eventSeq = 0
  const state = { root: '', builtAt: 0, dirty: true, stats: null, exported: false }

  const clearTimer = () => {
    if (timer) {
      clearTimeout(timer)
      timer = null
    }
  }

  const closeWatcher = () => {
    for (const handle of watchers) {
      try { handle.close() } catch { /* ignore */ }
    }
    watchers = []
    watchTargets = []
  }

  async function build(root, reason, force = false) {
    if (disposed) return
    const c = getConfig()
    const seq = eventSeq
    const started = Date.now()
    const previous = state.stats
    state.dirty = false
    if (force) state.exported = false
    try {
      const index = await ensureIndex(root, {
        cachePath: join(root, DEFAULT_CACHE),
        maxAgeMs: 0,
        force
      })
      const stats = lastStats()
      state.root = root
      state.builtAt = Date.now()
      state.stats = stats
      // 没变就不重写地图；force 视为“变了”，文件数变化也算（删文件时 parsed 可能为 0）。
      const changed = force || stats.parsed > 0 || (previous !== null && previous.files !== stats.files)
      let map = ''
      if (!disposed && c.autoExport && root === c.root && (changed || !state.exported)) {
        try {
          const out = resolve(root, c.exportDir)
          const result = await exportCodeMap(
            index,
            out,
            '本页由 codemap MCP 服务在文件变动后自动重写，不要手改。'
          )
          state.exported = true
          map = ` map=CODE_MAP.md/${result.lines}L`
        } catch (error) {
          state.exported = false
          log('warn', `export failed: ${error?.message ?? error}`)
        }
      }
      if (changed || map || reason === 'startup' || reason === 'reconfigure') {
        log('info',
          `rebuild (${reason}) files=${stats.files} parsed=${stats.parsed} reused=${stats.reused} ` +
          `symbols=${stats.symbols} ms=${Date.now() - started}${map}`)
      }
    } catch (error) {
      state.dirty = true
      log('warn', `rebuild failed (${reason}): ${error?.stack ?? error}`)
    } finally {
      // 重建期间又收到事件：本轮结果可能少了那几个文件，补一轮。
      if (!disposed && eventSeq !== seq) {
        state.dirty = true
        schedule('during-build')
      }
    }
  }

  /** 排一次重建；调用方可以 await 它完成。force=true 会重解析全部文件并重写地图。 */
  function refresh(reason, root = getConfig().root, { force = false } = {}) {
    if (disposed) return chain
    clearTimer()
    buildingRoot = root
    const run = chain.then(() => build(root, reason, force), () => build(root, reason, force))
    chain = run.catch(() => {})
    return run.finally(() => {
      if (buildingRoot === root) buildingRoot = ''
    })
  }

  function schedule(reason) {
    if (disposed) return
    clearTimer()
    const { debounceMs } = getConfig()
    timer = setTimeout(() => {
      timer = null
      if (!disposed) refresh(reason, getConfig().root)
    }, debounceMs)
    timer.unref?.()
  }

  function onEvent(eventType, filename) {
    if (disposed) return
    const name = filename ? String(filename).replace(/\\/g, '/') : ''
    if (name && (IGNORED.test(name) || TEMP_SUFFIX.test(name))) return
    eventSeq++
    state.dirty = true
    schedule(`${eventType}:${name || '?'}`)
  }

  function startWatcher(c) {
    closeWatcher()
    const targets = c.dirs.length > 0 ? c.dirs.map((dir) => resolve(c.root, dir)) : [c.root]
    for (const target of targets) {
      try {
        const handle = fsWatch(target, { recursive: true }, onEvent)
        handle.on('error', (error) => log('warn', `watch error on ${target}: ${error?.message ?? error}`))
        watchers.push(handle)
        watchTargets.push(target)
      } catch (error) {
        log('warn', `cannot watch ${target}: ${error?.message ?? error}`)
      }
    }
    if (watchTargets.length > 0) {
      log('info', `watching ${watchTargets.join(', ')} (debounce ${c.debounceMs}ms)`)
    }
  }

  return {
    /** 启动自动刷新；watch=true 时立刻对齐全量一次（补上停机期间的改动）。 */
    start() {
      if (disposed) return
      const c = getConfig()
      if (!c.watch) {
        log('info', 'watch disabled; index refreshes on demand')
        return
      }
      startWatcher(c)
      // 不阻塞 initialize：重建在后台跑。
      void refresh('startup', c.root)
    },

    /** 配置变更后重挂监听并重建（root / dirs / debounce / export 都可能变了）。 */
    reconfigure() {
      if (disposed) return
      closeWatcher()
      clearTimer()
      state.dirty = true
      state.exported = false
      const c = getConfig()
      if (!c.watch) {
        log('info', 'watch disabled; index refreshes on demand')
        return
      }
      startWatcher(c)
      void refresh('reconfigure', c.root)
    },

    /**
     * 工具调用前确保索引够新：脏（watcher 已看到改动）或超过 maxAge 就重建。
     * 正在为同一个 root 重建时直接等它，不重复排。
     */
    async ensureFresh(root = getConfig().root, maxAgeMs = getConfig().maxAgeMs) {
      if (disposed) return
      if (buildingRoot === root) await chain
      if (state.root === root && !state.dirty && Date.now() - state.builtAt <= maxAgeMs) return
      await refresh(state.dirty ? 'dirty' : 'stale', root)
    },

    /** `op=index` 用：force=true 全量重解析 + 重写地图；否则只做一次增量校验。 */
    rebuild({ force = false, root = getConfig().root, reason = force ? 'force' : 'index' } = {}) {
      return refresh(reason, root, { force })
    },

    stop() {
      disposed = true
      clearTimer()
      closeWatcher()
    },

    status() {
      return { ...state }
    }
  }
}
