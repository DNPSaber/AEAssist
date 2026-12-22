#!/usr/bin/env python3
"""Whole-repo reachability + member dead-code analysis, per project.

Builds one lexical identifier graph over all .cs files. For each project, roots
are: files declaring types referenced from OUTSIDE that project, plus explicit
reflection/generator entry points. Then computes file-level reachability.

Also reports, for each project, members whose identifier occurs only once in the
whole repo (declaration only).

Usage: python whole_repo.py --root . --index .agents/cache/codemap/index.json --out .tmp/refactor/whole
"""
from __future__ import annotations

import argparse
import json
import os
import re
from collections import Counter, defaultdict

TYPE_KINDS = {"class", "interface", "struct", "record", "enum", "delegate"}
MEMBER_KINDS = {"method", "field", "property", "enumMember"}
EXCLUDE_DIRS = {
    ".git", ".dsh", ".agents", ".tmp", "obj", "bin", "Output", "artifacts", "packages",
    "node_modules", ".vs", "TestResults",
}
EXCLUDE_SUFFIX = (".AssemblyAttributes.cs", ".AssemblyInfo.cs", ".g.cs", ".generated.cs")
IDENT = re.compile(r"\b([A-Za-z_][A-Za-z0-9_]*)\b")


def excluded(rel: str) -> bool:
    parts = rel.replace("\\", "/").split("/")
    if any(p in EXCLUDE_DIRS for p in parts[:-1]):
        return True
    return parts[-1].endswith(EXCLUDE_SUFFIX)


def strip_cs(src: str) -> str:
    out = []
    i, n = 0, len(src)
    while i < n:
        c = src[i]
        if c == "/" and i + 1 < n and src[i + 1] == "/":
            j = src.find("\n", i)
            if j == -1:
                break
            out.append("\n")
            i = j + 1
            continue
        if c == "/" and i + 1 < n and src[i + 1] == "*":
            j = src.find("*/", i + 2)
            end = n if j == -1 else j + 2
            out.append("\n" * src.count("\n", i, end))
            i = end
            continue
        if c == "@" and i + 1 < n and src[i + 1] == '"':
            i += 2
            while i < n:
                if src[i] == '"':
                    if i + 1 < n and src[i + 1] == '"':
                        i += 2
                        continue
                    i += 1
                    break
                i += 1
            out.append(" ")
            continue
        if c == '"' and src[i:i + 3] == '"""':
            j = src.find('"""', i + 3)
            i = n if j == -1 else j + 3
            out.append(" ")
            continue
        if c in ('"', "'"):
            q = c
            i += 1
            while i < n:
                if src[i] == "\\":
                    i += 2
                    continue
                if src[i] == q:
                    i += 1
                    break
                i += 1
            out.append(" ")
            continue
        out.append(c)
        i += 1
    return "".join(out)


def read_text(p: str) -> str:
    try:
        with open(p, "r", encoding="utf-8-sig", errors="replace") as f:
            return f.read()
    except OSError:
        return ""


def project_of(rel: str) -> str:
    parts = rel.split("/")
    if parts[0] == "acr" and len(parts) >= 3 and parts[1] in ("src", "test", "tools"):
        return "/".join(parts[:3])
    if parts[0] in ("src", "test", "tools") and len(parts) >= 2:
        return parts[0] + "/" + parts[1]
    return parts[0]


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument("--root", required=True)
    ap.add_argument("--index", required=True)
    ap.add_argument("--out", required=True)
    args = ap.parse_args()
    root = os.path.abspath(args.root)
    os.makedirs(args.out, exist_ok=True)

    with open(args.index, "r", encoding="utf-8") as f:
        files = json.load(f).get("files", {})

    # collect all cs files on disk
    all_files = []
    for d, dn, fn in os.walk(root):
        dn[:] = [x for x in dn if x not in EXCLUDE_DIRS]
        for f in fn:
            if not f.lower().endswith(".cs"):
                continue
            full = os.path.join(d, f)
            rel = os.path.relpath(full, root).replace("\\", "/")
            if excluded(rel):
                continue
            all_files.append(rel)
    all_set = set(all_files)

    tokens: dict[str, Counter] = {}
    for rel in all_files:
        tokens[rel] = Counter(IDENT.findall(strip_cs(read_text(os.path.join(root, rel)))))
    totals: Counter = Counter()
    for c in tokens.values():
        totals.update(c)

    # declared types: name -> set of files
    declared: dict[str, set[str]] = defaultdict(set)
    type_by_file: dict[str, list[str]] = defaultdict(list)
    members: list[dict] = []
    for rel, info in files.items():
        rel = rel.replace("\\", "/")
        if not rel.endswith(".cs") or excluded(rel):
            continue
        for sym in info.get("s", []):
            name = (sym.get("n") or "").split("<")[0].split("(")[0].strip()
            if not re.fullmatch(r"[A-Za-z_][A-Za-z0-9_]*", name or ""):
                continue
            if sym.get("k") in TYPE_KINDS:
                declared[name].add(rel)
                type_by_file[rel].append(name)
            elif sym.get("k") in MEMBER_KINDS:
                members.append({"file": rel, "line": sym.get("s"), "kind": sym["k"],
                                "name": name, "sig": sym.get("sig", "")})

    # edges: file A -> files declaring types mentioned in A
    edges: dict[str, set[str]] = defaultdict(set)
    for rel, counter in tokens.items():
        for name in counter:
            for decl in declared.get(name, ()):
                if decl != rel:
                    edges[rel].add(decl)

    # ---- file-level reachability per project ----
    projects = sorted({project_of(r) for r in all_files})
    summary = []
    details = []
    for proj in projects:
        pfx = proj + "/"
        in_proj = {r for r in all_files if r.startswith(pfx)}
        if not in_proj:
            continue
        # roots: files in project declaring a type referenced by a file OUTSIDE the project
        roots = set()
        for r in sorted(in_proj):
            for t in type_by_file.get(r, ()):
                # does any outside file mention this type name?
                for outside, counter in tokens.items():
                    if outside.startswith(pfx):
                        continue
                    if counter.get(t, 0) > 0:
                        roots.add(r)
                        break
                else:
                    continue
                break
        # explicit reflection / generator / entry roots
        for r in in_proj:
            base = r.rsplit("/", 1)[-1]
            if (base in ("Program.cs", "CoreEntry.cs", "Plugin.cs", "AssemblyInfo.cs",
                         "App.cs", "ServiceRegistrar.cs", "ModuleManager.cs")
                    or "Generator" in base or "Analyzer" in base
                    or base.endswith("PackageEntry.cs") or base.endswith("RotationEntry.cs")
                    or base.endswith("Attribute.cs")):
                roots.add(r)
        # any file with [Service]/[Module]/[DiagnosticAnalyzer]/[Generator] attribute
        for r in in_proj:
            src = read_text(os.path.join(root, r))
            if re.search(r"\[(?:Service|Module|DiagnosticAnalyzer|Generator|Export)\b", src):
                roots.add(r)
            if "IDalamudPlugin" in src or "IFrameworkUpdate" in src:
                roots.add(r)

        # closure
        seen = set(roots)
        stack = list(roots)
        while stack:
            cur = stack.pop()
            for nxt in edges.get(cur, ()):
                if nxt in in_proj and nxt not in seen:
                    seen.add(nxt)
                    stack.append(nxt)
        unreachable = sorted(in_proj - seen)
        summary.append((proj, len(in_proj), len(roots), len(seen), len(unreachable)))
        details.append((proj, roots, unreachable))

    lines = ["# 全仓文件级可达性（词法级、保守）", "",
             "> 根 = 本项目内声明的类型被项目外 .cs 引用的文件 ∪ 显式反射/生成器/特性入口。",
             "> 同名类型连到所有声明处（闭包偏大）；测试工程的引用也算「项目外」。",
             "> 反射/字符串/源生成器/JSON 引用不在图里；最终以 dotnet build 零错误为准。", "",
             "| 工程 | 文件 | 根 | 可达 | 不可达候选 |", "|---|---:|---:|---:|---:|"]
    for p, n, r, s, u in summary:
        lines.append(f"| `{p}` | {n} | {r} | {s} | **{u}** |")
    lines.append("")
    for p, roots, unreachable in details:
        lines.append(f"## `{p}` — 不可达 {len(unreachable)}")
        lines.append("")
        lines.append(f"根文件 {len(roots)} 个：" + "、".join(f"`{x}`" for x in sorted(roots)[:12])
                     + ("…" if len(roots) > 12 else ""))
        lines.append("")
        for r in unreachable:
            lines.append(f"- `{r}`")
        lines.append("")
    with open(os.path.join(args.out, "reach.md"), "w", encoding="utf-8") as f:
        f.write("\n".join(lines) + "\n")

    # ---- member dead (whole repo) ----
    dead: list[dict] = []
    for m in members:
        name = m["name"]
        own = tokens.get(m["file"], Counter()).get(name, 0)
        outside = totals.get(name, 0) - own
        if outside <= 0 and own <= 1:
            m["own"] = own
            m["outside"] = outside
            dead.append(m)
    dead.sort(key=lambda m: (m["file"], m["line"] or 0))
    by_proj: dict[str, list[dict]] = defaultdict(list)
    for m in dead:
        by_proj[project_of(m["file"])].append(m)
    ml = ["# 全仓成员级真死候选（own<=1 且 outside<=0）", "",
          f"- 成员总数 {len(members)}；真死候选 **{len(dead)}**。", "",
          "> 接口实现 / 反射 / 字符串 / 源生成器引用不在统计内；public 成员可能是对外 ABI。", ""]
    for p in sorted(by_proj):
        ml.append(f"## `{p}` — {len(by_proj[p])}")
        ml.append("")
        for m in by_proj[p]:
            vis = "public" if "public " in m["sig"] else ("internal" if "internal " in m["sig"] else "private/protected")
            ml.append(f"- `{m['file']}:{m['line']}` [{m['kind']}/{vis}] `{m['name']}` — `{m['sig'][:130]}`")
        ml.append("")
    with open(os.path.join(args.out, "member_dead.md"), "w", encoding="utf-8") as f:
        f.write("\n".join(ml) + "\n")

    print("projects:", len(projects))
    for p, n, r, s, u in summary:
        print(f"  {p:<58} files={n:>4} roots={r:>3} reachable={s:>4} UNREACHABLE={u:>4}")
    print("member dead candidates:", len(dead))
    for p in sorted(by_proj, key=lambda x: -len(by_proj[x])):
        print(f"  {p:<58} {len(by_proj[p]):>4}")


if __name__ == "__main__":
    main()
