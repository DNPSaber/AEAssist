#!/usr/bin/env node
// 跨平台版 rules.ps1：一次输出某路径适用的全部目录规则（AGENTS.md 链，从根下一级到目标目录）。
import { execFileSync } from 'node:child_process'
import { existsSync, readFileSync, statSync } from 'node:fs'
import { dirname, join, relative, resolve, sep } from 'node:path'
import { fileURLToPath } from 'node:url'

const ROOT = resolve(dirname(fileURLToPath(import.meta.url)), '../..')

function listAllRules() {
  const output = execFileSync('git', ['ls-files', '*AGENTS.md'], {
    cwd: ROOT,
    encoding: 'utf8',
    stdio: ['ignore', 'pipe', 'pipe'],
  }).trim()
  const files = output ? output.split(/\r?\n/).filter(f => f && f !== 'AGENTS.md') : []
  for (const rel of files) {
    const abs = join(ROOT, rel)
    const content = readFileSync(abs, 'utf8')
    const firstLine = (content.split(/\r?\n/, 1)[0] ?? '').replace(/^#\s*/, '')
    const size = statSync(abs).size
    console.log(`${rel.padEnd(62)} ${String(size).padStart(6)}B  ${firstLine}`)
  }
}

function main() {
  const args = process.argv.slice(2)
  const listOnly = args.length === 0 || args.includes('--list') || args.includes('-List')
  if (listOnly) {
    listAllRules()
    return
  }

  const paths = args.filter(a => a !== '--list' && a !== '-List')
  const seen = new Set()
  const ordered = []
  const rootPrefix = ROOT.endsWith(sep) ? ROOT : ROOT + sep

  for (const input of paths) {
    const full = resolve(ROOT, input)
    if (full !== ROOT && !full.startsWith(rootPrefix)) {
      throw new Error(`outside repo: ${input}`)
    }
    let dir
    if (existsSync(full)) {
      dir = statSync(full).isDirectory() ? full : dirname(full)
    } else {
      dir = dirname(full)
    }
    const chain = []
    while (dir.length > ROOT.length) {
      const candidate = join(dir, 'AGENTS.md')
      if (existsSync(candidate)) chain.unshift(candidate)
      const parent = dirname(dir)
      if (parent === dir) break
      dir = parent
    }
    for (const file of chain) {
      const key = process.platform === 'win32' ? file.toLowerCase() : file
      if (!seen.has(key)) {
        seen.add(key)
        ordered.push(file)
      }
    }
  }

  if (ordered.length === 0) {
    console.log('no directory AGENTS.md applies (root AGENTS.md only).')
    return
  }

  for (const file of ordered) {
    const rel = relative(ROOT, file).split(sep).join('/')
    console.log(`===== ${rel} =====`)
    process.stdout.write(readFileSync(file, 'utf8'))
    console.log('')
  }
}

try {
  main()
} catch (err) {
  console.error(err.message)
  process.exitCode = 1
}
