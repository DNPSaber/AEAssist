import { existsSync, readFileSync } from 'node:fs'
import { resolve } from 'node:path'
import { fileURLToPath } from 'node:url'
import { containsChinese } from './commit-policy.mjs'
import { formatMarkdown, generate, parseVersion } from './generate-release-notes.mjs'

const defaultRepoRoot = fileURLToPath(new URL('../', import.meta.url))
const DEFAULT_MAX_LENGTH = 2000

const defaultSleep = ms => new Promise(resolvePromise => setTimeout(resolvePromise, ms))

function parseFenceOpen(line) {
  const match = /^ {0,3}(`{3,}|~{3,})/.exec(line)
  if (!match) return null
  return { char: match[1][0], count: match[1].length, openLine: line }
}

function isFenceClose(line, fence) {
  if (!fence) return false
  const regex = new RegExp(`^ {0,3}${fence.char}{${fence.count},}\\s*$`)
  return regex.test(line)
}

function splitOversizedLine(line, budget) {
  if (budget <= 0) return [line]
  const parts = []
  let remaining = line
  const breakChars = new Set([' ', '\t', '。', '；', '，', '、', '！', '？', '.', ';', ','])

  while (remaining.length > budget) {
    const codePoints = Array.from(remaining)
    let len = 0
    let fitCount = 0
    let preferredBreak = -1

    for (let i = 0; i < codePoints.length; i++) {
      const ch = codePoints[i]
      if (len + ch.length > budget) break
      len += ch.length
      fitCount = i + 1
      if (breakChars.has(ch)) preferredBreak = i + 1
    }

    // Prefer breaking at a punctuation/whitespace boundary when it sits in the second half.
    const splitAt = preferredBreak > Math.floor(fitCount * 0.4)
      ? preferredBreak
      : Math.max(1, fitCount)

    const piece = codePoints.slice(0, splitAt).join('').replace(/[ \t]+$/, '')
    const rest = codePoints.slice(splitAt).join('').replace(/^[ \t]+/, '')
    if (piece.length > 0) parts.push(piece)
    remaining = rest
  }

  if (remaining.length > 0) parts.push(remaining)
  return parts
}

function stripTrailingBlankLines(lines) {
  let end = lines.length
  while (end > 0 && lines[end - 1].trim() === '') end--
  return lines.slice(0, end)
}

function stripLeadingBlankLines(lines) {
  let start = 0
  while (start < lines.length && lines[start].trim() === '') start++
  return lines.slice(start)
}

/**
 * Splits markdown text into Discord-safe chunks, strictly <= maxLength UTF-16 code units each.
 * Preserves line boundaries, prevents orphaned headings at chunk tails, keeps fenced code blocks
 * balanced across splits, and slices oversized single lines on Unicode code-point boundaries.
 */
export function splitDiscordMessage(text, maxLength = DEFAULT_MAX_LENGTH) {
  if (!Number.isInteger(maxLength) || maxLength < 16) {
    throw new Error(`Invalid maxLength (${maxLength}): expected an integer >= 16`)
  }
  const normalized = String(text ?? '').replaceAll('\r\n', '\n').replaceAll('\r', '\n').trim()
  if (!normalized) return []
  if (normalized.length <= maxLength) return [normalized]

  const lines = normalized.split('\n')
  const chunks = []
  let current = []
  let openFence = null

  const joinLines = list => list.join('\n')
  const closingFenceLine = () => (openFence ? openFence.char.repeat(openFence.count) : null)

  const currentLengthWith = (candidateLines, extraClosingFence = null) => {
    const parts = extraClosingFence ? [...candidateLines, extraClosingFence] : candidateLines
    return joinLines(parts).length
  }

  const flushCurrent = (reopenFence = false) => {
    let body = stripTrailingBlankLines(current)
    if (body.length > 0) {
      if (openFence && !isFenceClose(body[body.length - 1], openFence)) {
        const closeLine = closingFenceLine()
        if (closeLine && currentLengthWith(body, closeLine) <= maxLength) {
          body = [...body, closeLine]
        }
      }
      const textOut = joinLines(body).trim()
      if (textOut.length > 0) chunks.push(textOut)
    }
    current = reopenFence && openFence ? [openFence.openLine] : []
  }

  for (let i = 0; i < lines.length; i++) {
    const line = lines[i]

    // Avoid leading blank lines at the very start of a new chunk.
    if (current.length === 0 && line.trim() === '') continue

    // Orphan heading guard: keep a heading together with its first following non-empty line.
    if (!openFence && current.length > 0 && /^#{1,6}\s/.test(line)) {
      let nextIdx = i + 1
      while (nextIdx < lines.length && lines[nextIdx].trim() === '') nextIdx++
      if (nextIdx < lines.length) {
        const lookahead = [...current, ...lines.slice(i, nextIdx + 1)]
        if (joinLines(lookahead).length > maxLength) {
          flushCurrent(false)
        }
      }
    }

    const fenceReserve = openFence && !isFenceClose(line, openFence)
      ? 1 + closingFenceLine().length
      : 0

    if (current.length > 0 && currentLengthWith([...current, line]) + fenceReserve > maxLength) {
      flushCurrent(Boolean(openFence))
    }

    // Re-check after flush in case this single line still exceeds the empty-chunk budget.
    const available = maxLength - (current.length > 0 ? joinLines(current).length + 1 : 0) - fenceReserve
    if (line.length > available) {
      // Reserve full chunk budget for an oversized line.
      if (current.length > (openFence ? 1 : 0)) {
        flushCurrent(Boolean(openFence))
      }
      const lineBudget = Math.max(
        1,
        maxLength - (current.length > 0 ? joinLines(current).length + 1 : 0) - fenceReserve,
      )
      const pieces = splitOversizedLine(line, lineBudget)
      for (let p = 0; p < pieces.length; p++) {
        const piece = pieces[p]
        const needReserve = openFence ? 1 + closingFenceLine().length : 0
        if (current.length > 0 && joinLines([...current, piece]).length + needReserve > maxLength) {
          flushCurrent(Boolean(openFence))
        }
        current.push(piece)
        if (p < pieces.length - 1) {
          flushCurrent(Boolean(openFence))
        }
      }
    } else {
      current.push(line)
    }

    // Update code-fence state after adding the line (lines inside oversized split keep fence state).
    if (!openFence) {
      const opened = parseFenceOpen(line)
      if (opened) openFence = opened
    } else if (isFenceClose(line, openFence)) {
      openFence = null
    }
  }

  flushCurrent(false)

  // Final safety pass: ensure no trailing/leading blank lines and strict length bound.
  const finalChunks = []
  for (const chunk of chunks) {
    const cleaned = stripTrailingBlankLines(stripLeadingBlankLines(chunk.split('\n'))).join('\n').trim()
    if (!cleaned) continue
    if (cleaned.length <= maxLength) {
      finalChunks.push(cleaned)
    } else {
      for (const piece of splitOversizedLine(cleaned, maxLength)) {
        if (piece.trim()) finalChunks.push(piece)
      }
    }
  }
  return finalChunks
}

export function buildChannelMessage({ lang, tag, version, releaseUrl, releaseBody, notes }) {
  if (lang !== 'zh' && lang !== 'en') {
    throw new Error(`Unsupported channel language: ${lang}`)
  }
  const trimmedBody = typeof releaseBody === 'string' ? releaseBody.trim() : ''
  let content = ''

  if (lang === 'zh') {
    if (trimmedBody) {
      content = trimmedBody
    } else if (version) {
      content = formatMarkdown(version, notes ?? [], 'zh').trim()
    } else {
      content = `## AEAssist4 ${tag || ''} 更新日志`.replace(/\s+/g, ' ').trim()
    }
  } else {
    if (version && notes !== undefined) {
      content = formatMarkdown(version, notes, 'en').trim()
    } else if (trimmedBody && !containsChinese(trimmedBody)) {
      content = trimmedBody
    } else if (version) {
      content = formatMarkdown(version, [], 'en').trim()
    } else {
      content = `${`## AEAssist4 ${tag || ''} Release Notes`.replace(/\s+/g, ' ').trim()}\n\nRoutine maintenance and internal improvements.`
    }
  }

  const trimmedUrl = typeof releaseUrl === 'string' ? releaseUrl.trim() : ''
  if (trimmedUrl && !content.includes(trimmedUrl)) {
    const footer = lang === 'en'
      ? `🔗 [View GitHub Release](<${trimmedUrl}>)`
      : `🔗 [查看 GitHub Release](<${trimmedUrl}>)`
    content = `${content}\n\n${footer}`
  }

  return content
}

export function withWaitQuery(webhookUrl) {
  const parsed = new URL(webhookUrl)
  parsed.searchParams.set('wait', 'true')
  return parsed.toString()
}

function sanitizeResponseExcerpt(text) {
  return String(text ?? '').replace(/\s+/g, ' ').trim().slice(0, 240)
}

export async function sendWebhookMessages({
  webhookUrl,
  chunks,
  channelLabel,
  dryRun = false,
  fetchImpl = fetch,
  sleepImpl = defaultSleep,
  delayMs = 500,
  logger = console,
}) {
  if (!chunks.length) {
    logger.log(`[${channelLabel}] No content to send; skipping.`)
    return { sent: 0, chunks: 0, dryRun }
  }

  if (dryRun) {
    logger.log(`[${channelLabel}] [dry-run] Would send ${chunks.length} message(s):`)
    for (let i = 0; i < chunks.length; i++) {
      const chunk = chunks[i]
      logger.log(`[${channelLabel}] [dry-run] --- chunk ${i + 1}/${chunks.length} (${chunk.length} chars) ---`)
      logger.log(chunk)
    }
    return { sent: 0, chunks: chunks.length, dryRun: true }
  }

  if (!webhookUrl || !String(webhookUrl).trim()) {
    throw new Error(`[${channelLabel}] Missing webhook URL.`)
  }

  const targetUrl = withWaitQuery(String(webhookUrl).trim())
  let sent = 0

  for (let i = 0; i < chunks.length; i++) {
    const chunk = chunks[i]
    let rateLimitRetries = 0
    let serverRetries = 0

    while (true) {
      const response = await fetchImpl(targetUrl, {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({
          content: chunk,
          allowed_mentions: { parse: [] },
        }),
      })

      if (response.ok) {
        sent += 1
        logger.log(`[${channelLabel}] Sent chunk ${i + 1}/${chunks.length} (${chunk.length} chars).`)
        break
      }

      const rawBody = await response.text().catch(() => '')

      if (response.status === 429 && rateLimitRetries < 3) {
        rateLimitRetries += 1
        let retryAfterSec = 1
        try {
          const parsed = JSON.parse(rawBody)
          if (typeof parsed?.retry_after === 'number' && Number.isFinite(parsed.retry_after)) {
            retryAfterSec = parsed.retry_after
          }
        } catch {
          const headerVal = Number.parseFloat(response.headers?.get?.('Retry-After') ?? '')
          if (Number.isFinite(headerVal)) retryAfterSec = headerVal
        }
        const waitMs = Math.max(0, Math.ceil(retryAfterSec * 1000) + 100)
        logger.warn(`[${channelLabel}] Rate limited (429) on chunk ${i + 1}/${chunks.length}; retrying in ${waitMs}ms (${rateLimitRetries}/3).`)
        await sleepImpl(waitMs)
        continue
      }

      if (response.status >= 500 && response.status < 600 && serverRetries < 2) {
        serverRetries += 1
        const waitMs = 1000 * serverRetries
        logger.warn(`[${channelLabel}] Discord server error (${response.status}) on chunk ${i + 1}/${chunks.length}; retrying in ${waitMs}ms (${serverRetries}/2).`)
        await sleepImpl(waitMs)
        continue
      }

      const excerpt = sanitizeResponseExcerpt(rawBody)
      throw new Error(
        `[${channelLabel}] Discord webhook failed on chunk ${i + 1}/${chunks.length}: HTTP ${response.status}${excerpt ? ` - ${excerpt}` : ''}`,
      )
    }

    if (i < chunks.length - 1 && delayMs > 0) {
      await sleepImpl(delayMs)
    }
  }

  return { sent, chunks: chunks.length, dryRun: false }
}

function tryExtractVersionFromTag(tag) {
  if (!tag) return null
  const normalized = String(tag).trim().replace(/^v/i, '')
  try {
    parseVersion(normalized)
    return normalized
  } catch {
    return null
  }
}

export function isVersionReleaseTag(tag) {
  const trimmed = String(tag ?? '').trim()
  if (!/^v/i.test(trimmed)) return false
  return tryExtractVersionFromTag(trimmed) !== null
}

export function shouldNotifyRelease({ tag = '', draft = false, prerelease = false } = {}) {
  if (draft) return { eligible: false, reason: 'draft' }
  if (prerelease) return { eligible: false, reason: 'prerelease' }
  if (!isVersionReleaseTag(tag)) return { eligible: false, reason: 'non-version-tag' }
  return { eligible: true, reason: null }
}

function loadNotesForVersion(repoRoot, version, logger = console) {
  if (!version) return undefined
  const seedPath = resolve(repoRoot, 'tools/release-notes.seed.json')
  const versionPath = resolve(repoRoot, 'version.json')
  if (!existsSync(seedPath) || !existsSync(versionPath)) {
    logger.warn('Release notes seed or version.json missing; falling back to release body.')
    return undefined
  }
  const seed = JSON.parse(readFileSync(seedPath, 'utf8').replace(/^\uFEFF/, ''))
  const releases = generate(repoRoot, 'version.json', seed, false, { explicitVersion: version })
  return releases[version] ?? []
}

function resolveTargetChannels(channels) {
  const mode = String(channels || 'both').trim().toLowerCase()
  if (mode === 'both') return ['zh', 'en']
  if (mode === 'zh') return ['zh']
  if (mode === 'en') return ['en']
  throw new Error(`Invalid channels value "${channels}": expected "both", "zh", or "en".`)
}

export async function notifyRelease({
  repoRoot = defaultRepoRoot,
  tag = '',
  draft = false,
  prerelease = false,
  releaseUrl = '',
  releaseBody = '',
  channels = 'both',
  webhooks = {},
  dryRun = false,
  maxLength = DEFAULT_MAX_LENGTH,
  fetchImpl = fetch,
  sleepImpl = defaultSleep,
  delayMs = 500,
  logger = console,
}) {
  const eligibility = shouldNotifyRelease({ tag, draft, prerelease })
  if (!eligibility.eligible) {
    logger.log(`Release "${tag || '(empty)'}" is not eligible for Discord notification (${eligibility.reason}); skipping.`)
    return { results: [], skipped: true, reason: eligibility.reason, failures: [] }
  }

  const targetChannels = resolveTargetChannels(channels)
  const configuredChannels = targetChannels.filter(lang => Boolean(String(webhooks?.[lang] ?? '').trim()))

  if (!dryRun && configuredChannels.length === 0) {
    logger.warn(`No Discord webhook configured for target channel(s) [${targetChannels.join(', ')}]; skipping notification.`)
    return { results: [], skipped: true, failures: [] }
  }

  const version = tryExtractVersionFromTag(tag)
  let notes
  if (version) {
    notes = loadNotesForVersion(repoRoot, version, logger)
  }

  const results = []
  const failures = []

  for (const lang of targetChannels) {
    const channelLabel = lang === 'zh' ? 'zh-CN' : 'en-US'
    const webhookUrl = String(webhooks?.[lang] ?? '').trim()

    if (!dryRun && !webhookUrl) {
      logger.log(`[${channelLabel}] Webhook not configured; skipping.`)
      continue
    }

    try {
      const message = buildChannelMessage({
        lang,
        tag: tag || (version ? `v${version}` : ''),
        version,
        releaseUrl,
        releaseBody,
        notes,
      })
      const chunks = splitDiscordMessage(message, maxLength)
      const outcome = await sendWebhookMessages({
        webhookUrl,
        chunks,
        channelLabel,
        dryRun,
        fetchImpl,
        sleepImpl,
        delayMs,
        logger,
      })
      results.push({ lang, channelLabel, ...outcome })
    } catch (err) {
      const message = err instanceof Error ? err.message : String(err)
      logger.error(`[${channelLabel}] Failed to notify Discord: ${message}`)
      failures.push({ lang, channelLabel, error: message })
    }
  }

  return { results, skipped: false, failures }
}

function parseCliArgs(argv) {
  const args = {
    tag: '',
    channels: '',
    dryRun: false,
    maxLength: DEFAULT_MAX_LENGTH,
    releaseUrl: '',
  }
  for (let i = 0; i < argv.length; i++) {
    const arg = argv[i]
    if (arg === '--dry-run') { args.dryRun = true; continue }
    if (arg === '--tag' || arg.startsWith('--tag=')) {
      args.tag = arg === '--tag' ? (argv[++i] ?? '') : arg.slice('--tag='.length)
      continue
    }
    if (arg === '--channels' || arg.startsWith('--channels=')) {
      args.channels = arg === '--channels' ? (argv[++i] ?? '') : arg.slice('--channels='.length)
      continue
    }
    if (arg === '--release-url' || arg.startsWith('--release-url=')) {
      args.releaseUrl = arg === '--release-url' ? (argv[++i] ?? '') : arg.slice('--release-url='.length)
      continue
    }
    if (arg === '--max-length' || arg.startsWith('--max-length=')) {
      const raw = arg === '--max-length' ? argv[++i] : arg.slice('--max-length='.length)
      const parsed = Number.parseInt(String(raw), 10)
      if (!Number.isInteger(parsed) || parsed < 16) {
        throw new Error(`Invalid --max-length value "${raw}": expected an integer >= 16.`)
      }
      args.maxLength = parsed
      continue
    }
    throw new Error(`Unknown argument: ${arg}`)
  }
  return args
}

async function fetchReleaseFromGitHubApi({ repository, token, tag }) {
  const endpoint = tag
    ? `https://api.github.com/repos/${repository}/releases/tags/${encodeURIComponent(tag)}`
    : `https://api.github.com/repos/${repository}/releases/latest`
  const response = await fetch(endpoint, {
    headers: {
      Accept: 'application/vnd.github+json',
      Authorization: `Bearer ${token}`,
      'X-GitHub-Api-Version': '2022-11-28',
      'User-Agent': 'AEAssist4-release-notifier',
    },
  })
  if (!response.ok) {
    const body = sanitizeResponseExcerpt(await response.text().catch(() => ''))
    throw new Error(`GitHub API request failed for release metadata: HTTP ${response.status}${body ? ` - ${body}` : ''}`)
  }
  return response.json()
}

async function main() {
  const cli = parseCliArgs(process.argv.slice(2))
  const eventName = process.env.GITHUB_EVENT_NAME || ''
  const eventPath = process.env.GITHUB_EVENT_PATH || ''
  const dryRun = cli.dryRun || String(process.env.DRY_RUN || 'false').toLowerCase() === 'true'
  const channels = cli.channels || process.env.INPUT_CHANNELS || 'both'

  let tag = cli.tag || process.env.INPUT_TAG || ''
  let draft = false
  let prerelease = false
  let releaseUrl = cli.releaseUrl || ''
  let releaseBody = ''

  if (eventName === 'release' && eventPath && existsSync(eventPath)) {
    const event = JSON.parse(readFileSync(eventPath, 'utf8'))
    const release = event?.release
    if (!release) throw new Error('Missing release payload in GITHUB_EVENT_PATH.')
    tag = tag || release.tag_name || ''
    draft = Boolean(release.draft)
    prerelease = Boolean(release.prerelease)
    releaseUrl = releaseUrl || release.html_url || ''
    releaseBody = release.body || ''
  } else {
    const token = process.env.GITHUB_TOKEN || ''
    const repository = process.env.GITHUB_REPOSITORY || ''
    if (token && repository) {
      const release = await fetchReleaseFromGitHubApi({ repository, token, tag })
      tag = release.tag_name || tag
      draft = Boolean(release.draft)
      prerelease = Boolean(release.prerelease)
      releaseUrl = releaseUrl || release.html_url || ''
      releaseBody = release.body || ''
    } else if (!tag) {
      throw new Error('Provide --tag <tag> or set GITHUB_TOKEN and GITHUB_REPOSITORY to fetch the latest release.')
    }
  }

  const eligibility = shouldNotifyRelease({ tag, draft, prerelease })
  if (!eligibility.eligible) {
    console.log(`Release "${tag || '(empty)'}" is not eligible for Discord notification (${eligibility.reason}); skipping.`)
    return
  }

  const outcome = await notifyRelease({
    repoRoot: defaultRepoRoot,
    tag,
    draft,
    prerelease,
    releaseUrl,
    releaseBody,
    channels,
    webhooks: {
      zh: process.env.DISCORD_WEBHOOK_ZH || '',
      en: process.env.DISCORD_WEBHOOK_EN || '',
    },
    dryRun,
    maxLength: cli.maxLength,
  })

  if (outcome.failures.length > 0) {
    process.exitCode = 1
  }
}

if (process.argv[1] && resolve(process.argv[1]) === fileURLToPath(import.meta.url)) {
  main().catch(error => {
    console.error(error instanceof Error ? error.message : String(error))
    process.exitCode = 1
  })
}
