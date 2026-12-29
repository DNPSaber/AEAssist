#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""旧轴（AEAssist3 CloudTriggerline）离线静态审计。

只读两份外部导出 JSON：云时间轴元数据与 LinkData（base64 包裹的旧轴文档）。
输出聚合摘要，不写回仓库原始数据，不复制旧轴正文、技能显示名或人名；只保留
数字 actionId、文档哈希与结构统计。运行本工具不会执行旧轴里的任何脚本。

用法（仓库根）::

    python acr/config/timelines/tools/audit-legacy.py \
        --meta D:/export/AEAssist3.CloudTriggerline.json \
        --links D:/export/AEAssist3.CloudTriggerlineLinkData.json \
        --out artifacts/strategy/legacy.json

统计口径：
- 一旦节点 ``Enable`` 为 false，整棵子树都不计入节点/条件/动作/敌读条锚点。
- 敌读条锚点取 ``TriggerCondEnemyCastSpell.RegexNameOrId``，与同 ``territoryId``
  的新轴 ``schedule.phaseGraph.phases[].events[]`` 按 ``actionId`` 字符串或
  ``name`` 精确比对：0 个事件为 none，1 个为 unique，多个为 many。
- 含正则元字符（``|``、``[]`` 等）的模式是复合模式，单列为 composite，
  不参与上面三分类；它们不是单个 actionId，不能直接落到新轴锚点。
- ``wipe`` 树没有显式标记时按 token 扫描单列；``StopWhenDead`` 分支另计。
"""

from __future__ import annotations

import argparse
import base64
import binascii
import collections
import hashlib
import json
import os
import re
import sys

SCHEMA_VERSION = 1
TOOL_NAME = "audit-legacy"
TOOL_VERSION = 1

DEFAULT_TERRITORIES = (1308, 1321, 1323, 1325, 1327, 1362, 1363)
DEFAULT_ENCOUNTERS = os.path.join("data", "packs", "_official", "duties")

# 复合模式判定：出现任一正则元字符即视为“不是单个 id/name”。
COMPOSITE_RE = re.compile(r"[|\[\]()\\*+?^$.{}]")

# wipe 树：显式 wipe/灭团/重开 标记。
WIPE_TOKENS = ("wipe", "团灭", "灭团", "重开")
# 数据里没有显式 wipe 标记时，死亡重置分支是最接近的结构信号，单列而不混入。
DEATH_RESET_TOKENS = ("死亡重置", "死后重置")

# 这些字段可能带正文或人名，只用于泄漏自检，绝不写入输出。
TEXT_FIELDS = ("DisplayName", "Remark", "Tag", "Name", "Note", "Script", "RegexValue", "RegexNameOrId")

LEAK_MIN_LEN = 6
LEAK_SAMPLE = 20000
# byType 的键是文档里的 $type 类名（含作者自定义动作类），属于「类型」统计的结构标识，
# 不是正文；作者写在 Remark/标题里的人名与描述已单独纳入泄露检查。
LEAK_EXCLUDED_SECTIONS = ("byType",)

PLAN_EXPECTATIONS = {
    "documents": 166,
    "nodesEnabled": 35806,
    "conditions": 11157,
    "actions": 10237,
    "enemyCastConds": 5090,
    "compositeOccurrences": 221,
    "unique": 1373,
    "many": 3059,
    "none": 437,
}


def _short_type(raw):
    """``AEAssist....TreeCondNode, AEAssist`` -> ``TreeCondNode``。"""
    if not isinstance(raw, str) or not raw:
        return "TYPELESS"
    return raw.split(",")[0].split(".")[-1] or "TYPELESS"


def _sha256_bytes(data):
    return hashlib.sha256(data).hexdigest()


def _sha256_file(path):
    digest = hashlib.sha256()
    with open(path, "rb") as handle:
        for chunk in iter(lambda: handle.read(1024 * 1024), b""):
            digest.update(chunk)
    return digest.hexdigest()


def _anchor_hash(text):
    return _sha256_bytes(text.encode("utf-8"))[:16]


def _decode_origin(link_row):
    """解出 LinkData 里 base64 包裹的旧轴文档。

    返回 ``(raw_bytes, document, error_code)``；成功时 error_code 为 None。
    """
    try:
        payload = link_row["OriginData"]["$binary"]["base64"]
    except (KeyError, TypeError):
        return None, None, "MISSING_ORIGIN"
    try:
        raw = base64.b64decode(payload)
    except (binascii.Error, ValueError, TypeError):
        return None, None, "BASE64_DECODE"
    try:
        text = raw.decode("utf-8-sig")
    except UnicodeDecodeError:
        return raw, None, "UTF8_DECODE"
    try:
        return raw, json.loads(text), None
    except json.JSONDecodeError:
        return raw, None, "JSON_DECODE"


def _iter_nodes(root):
    """深度优先遍历，产出 ``(node, depth, enabled)``；禁用节点不展开子树。"""
    stack = [(root, 0, True)]
    while stack:
        node, depth, inherited = stack.pop()
        if not isinstance(node, dict):
            continue
        enabled = inherited and bool(node.get("Enable", True))
        yield node, depth, enabled
        if not enabled:
            continue
        children = node.get("Childs") or node.get("Children") or []
        for child in reversed(children):
            stack.append((child, depth + 1, enabled))


def _subtree_counts(node):
    """统计某节点子树（按启用继承）的节点/动作/敌读条数。"""
    nodes = actions = casts = 0
    for item, _depth, enabled in _iter_nodes(node):
        if not enabled:
            continue
        nodes += 1
        actions += len(item.get("TriggerActions") or [])
        for cond in item.get("TriggerConds") or []:
            if isinstance(cond, dict) and _short_type(cond.get("$type")) == "TriggerCondEnemyCastSpell":
                casts += 1
    return {"enabledNodes": nodes, "actions": actions, "enemyCastConds": casts}


class Dataset:
    """选中的旧轴文档集合及来源侧统计。"""

    def __init__(self, meta_path, links_path, territories, max_doc_refs):
        self.meta_path = meta_path
        self.links_path = links_path
        self.territories = set(territories)
        self.max_doc_refs = max_doc_refs
        self.errors = collections.Counter()
        self.warnings = collections.Counter()
        self.sensitive = set()
        self.documents = []
        self._load()

    def add_sensitive(self, value):
        if isinstance(value, str) and len(value) >= LEAK_MIN_LEN:
            self.sensitive.add(value)

    def _load(self):
        with open(self.meta_path, encoding="utf-8-sig") as handle:
            meta_rows = json.load(handle)
        with open(self.links_path, encoding="utf-8-sig") as handle:
            link_rows = json.load(handle)

        meta_by_id = {}
        duplicate_meta_ids = 0
        for row in meta_rows:
            if not isinstance(row, dict) or not row.get("_id"):
                self.errors["META_ROW_INVALID"] += 1
                continue
            if row["_id"] in meta_by_id:
                duplicate_meta_ids += 1
                continue
            meta_by_id[row["_id"]] = row

        link_by_id = {}
        duplicate_link_ids = 0
        for row in link_rows:
            if not isinstance(row, dict) or not row.get("_id"):
                self.errors["LINK_ROW_INVALID"] += 1
                continue
            if row["_id"] in link_by_id:
                duplicate_link_ids += 1
                continue
            link_by_id[row["_id"]] = row

        self.meta_rows = len(meta_rows)
        self.link_rows = len(link_rows)
        self.meta_by_id = meta_by_id
        self.link_by_id = link_by_id
        self.duplicate_meta_ids = duplicate_meta_ids
        self.duplicate_link_ids = duplicate_link_ids
        self.meta_without_link = 0
        self.duplicate_content = 0
        self.duplicate_guid = 0
        self.dropped_documents = 0
        self.non_v6 = 0
        self.job_mismatch = 0

        selected = [
            row for row in meta_by_id.values() if row.get("TerrId") in self.territories
        ]
        selected.sort(key=lambda row: (row.get("TerrId"), row.get("_id")))
        self.selected_meta = len(selected)

        seen_content = {}
        seen_guid = {}
        for meta in selected:
            doc_id = meta["_id"]
            self.add_sensitive(meta.get("Title"))
            self.add_sensitive(meta.get("Author"))
            link = link_by_id.get(doc_id)
            if link is None:
                self.meta_without_link += 1
                self.errors["META_WITHOUT_LINK"] += 1
                continue
            raw, doc, error = _decode_origin(link)
            if error:
                self.errors[error] += 1
                continue
            if not isinstance(doc, dict) or not isinstance(doc.get("TreeRoot"), dict):
                self.errors["MISSING_TREE_ROOT"] += 1
                continue
            content_hash = _sha256_bytes(raw)
            if content_hash in seen_content:
                self.duplicate_content += 1
                self.dropped_documents += 1
                continue
            guid = doc.get("GUID")
            if guid:
                if guid in seen_guid:
                    self.duplicate_guid += 1
                    self.dropped_documents += 1
                    continue
                seen_guid[guid] = doc_id
            seen_content[content_hash] = doc_id
            if doc.get("ConfigVersion") != 6:
                self.non_v6 += 1
                self.warnings["NON_V6_CONFIG"] += 1
            target_job = doc.get("TargetJob", 0)
            if meta.get("Jobs") not in (None, target_job):
                self.job_mismatch += 1
                self.warnings["JOB_MISMATCH"] += 1
            self.add_sensitive(doc.get("Name"))
            self.add_sensitive(doc.get("Note"))
            self.documents.append(
                {
                    "docId": doc_id,
                    "territoryId": meta.get("TerrId"),
                    "jobId": target_job if isinstance(target_job, int) else 0,
                    "configVersion": doc.get("ConfigVersion"),
                    "originSha256": content_hash,
                    "guid": guid,
                    "document": doc,
                }
            )

        self.orphan_links = len([doc_id for doc_id in link_by_id if doc_id not in meta_by_id])


def build_event_index(encounters_dir):
    """读新轴 events，按 territoryId 建 actionId/name 计数索引。"""
    index = {}
    files = []
    anomalies = collections.Counter()
    for root, _dirs, names in os.walk(encounters_dir):
        is_timeline_dir = os.path.basename(root) == "timeline"
        for name in sorted(names):
            if not ((is_timeline_dir and name == "encounter.json") or name.endswith(".encounter.json")):
                continue
            path = os.path.join(root, name)
            files.append(name)
            with open(path, encoding="utf-8-sig") as handle:
                encounter = json.load(handle)
            territory = encounter.get("territoryId")
            if not isinstance(territory, int):
                anomalies["ENCOUNTER_NO_TERRITORY"] += 1
                continue
            slot = index.setdefault(
                territory, {"ids": collections.Counter(), "names": collections.Counter(), "events": 0}
            )
            phase_graph = (encounter.get("schedule") or {}).get("phaseGraph") or {}
            seen_ids = set()
            for phase in phase_graph.get("phases") or []:
                for event in phase.get("events") or []:
                    if not isinstance(event, dict):
                        anomalies["EVENT_NOT_OBJECT"] += 1
                        continue
                    if "actionId" not in event or "name" not in event:
                        anomalies["EVENT_MISSING_FIELD"] += 1
                        continue
                    event_id = event.get("id")
                    if event_id:
                        if event_id in seen_ids:
                            anomalies["DUPLICATE_EVENT_ID"] += 1
                        seen_ids.add(event_id)
                    slot["ids"][str(event["actionId"])] += 1
                    if event.get("name"):
                        slot["names"][event["name"]] += 1
                    slot["events"] += 1
    return index, files, anomalies


def _match_count(pattern, slot):
    if not slot:
        return 0
    return slot["ids"].get(pattern, 0) + slot["names"].get(pattern, 0)


def _text_values(node):
    for field in TEXT_FIELDS:
        value = node.get(field)
        if isinstance(value, str):
            yield field, value


class Audit:
    """聚合一次审计的全部计数。"""

    def __init__(self, dataset, event_index, event_files, event_anomalies, territory_ids):
        self.dataset = dataset
        self.event_index = event_index
        self.event_files = event_files
        self.event_anomalies = event_anomalies
        self.territory_ids = sorted(territory_ids)
        self.by_territory = {territory: self._territory_row(territory) for territory in self.territory_ids}
        self.by_job = collections.defaultdict(self._job_row)
        self.by_territory_job = collections.defaultdict(self._territory_job_row)
        self.node_types = collections.Counter()
        self.cond_types = collections.Counter()
        self.action_types = collections.Counter()
        self.gap_index = {}
        self.many_index = {}
        self.composite_index = {}
        self.group_index = {}
        self.wipe_docs = {}
        self.death_reset_branches = []
        self.death_stop = {"count": 0, "byTerritory": collections.Counter()}
        self.nodes_all = 0
        self.nodes_enabled = 0
        self.conditions = 0
        self.actions = 0
        self.casts = 0
        self.patterns = set()
        self._run()

    @staticmethod
    def _territory_row(territory):
        return {
            "territoryId": territory,
            "documents": 0,
            "nodesEnabled": 0,
            "conditions": 0,
            "actions": 0,
            "enemyCastConds": 0,
            "composite": 0,
            "unique": 0,
            "many": 0,
            "none": 0,
            "locatableGapOccurrences": 0,
            "ambiguousIdOccurrences": 0,
        }

    @staticmethod
    def _job_row():
        return {"documents": 0, "nodesEnabled": 0, "conditions": 0, "actions": 0}

    @staticmethod
    def _territory_job_row():
        return {
            "documents": 0,
            "nodesEnabled": 0,
            "conditions": 0,
            "actions": 0,
            "gaps": 0,
            "ambiguous": 0,
        }

    def _run(self):
        for entry in self.dataset.documents:
            self._audit_document(entry)

    def _audit_document(self, entry):
        doc = entry["document"]
        territory = entry["territoryId"]
        job = entry["jobId"]
        doc_id = entry["docId"]
        row = self.by_territory.setdefault(territory, self._territory_row(territory))
        job_row = self.by_job[job]
        tj_row = self.by_territory_job[(territory, job)]
        if territory not in self.event_index:
            self.dataset.warnings["MISSING_ENCOUNTER"] += 1

        row["documents"] += 1
        job_row["documents"] += 1
        tj_row["documents"] += 1

        local_nodes = local_conds = local_actions = 0
        cast_patterns = []
        node_ids = collections.Counter()
        seen_wipe = any(token in str(value or '').lower() for value in (
            self.dataset.meta_by_id[doc_id].get('Title'), doc.get('Name'), doc.get('Note')) for token in WIPE_TOKENS)
        death_reset_nodes = []

        for node, depth, enabled in _iter_nodes(doc["TreeRoot"]):
            self.nodes_all += 1
            if not isinstance(node.get("Enable", True), bool):
                self.dataset.warnings["ENABLE_NOT_BOOL"] += 1
            node_id = node.get("Id")
            if node_id is not None:
                node_ids[node_id] += 1
            if not enabled:
                continue
            local_nodes += 1
            node_type = "ROOT" if depth == 0 and not node.get("$type") else _short_type(node.get("$type"))
            self.node_types[node_type] += 1

            for _field, value in _text_values(node):
                self.dataset.add_sensitive(value)
                lowered = value.lower()
                if any(token in lowered for token in WIPE_TOKENS):
                    seen_wipe = True
                if any(token in value for token in DEATH_RESET_TOKENS):
                    if not death_reset_nodes or death_reset_nodes[-1][0] is not node:
                        death_reset_nodes.append((node, depth, node_type))

            if node.get("StopWhenDead") is True:
                self.death_stop["count"] += 1
                self.death_stop["byTerritory"][territory] += 1

            for cond in node.get("TriggerConds") or []:
                if not isinstance(cond, dict):
                    self.dataset.errors["COND_NOT_OBJECT"] += 1
                    continue
                cond_type = _short_type(cond.get("$type"))
                self.cond_types[cond_type] += 1
                local_conds += 1
                for _field, value in _text_values(cond):
                    self.dataset.add_sensitive(value)
                    lowered = value.lower()
                    if any(token in lowered for token in WIPE_TOKENS):
                        seen_wipe = True
                if cond_type == "TriggerCondEnemyCastSpell":
                    pattern = cond.get("RegexNameOrId")
                    if not isinstance(pattern, str) or not pattern:
                        self.dataset.errors["ENEMY_CAST_WITHOUT_PATTERN"] += 1
                        continue
                    if pattern != pattern.strip():
                        self.dataset.warnings["PATTERN_WHITESPACE"] += 1
                    cast_patterns.append(pattern)

            for action in node.get("TriggerActions") or []:
                if not isinstance(action, dict):
                    self.dataset.errors["ACTION_NOT_OBJECT"] += 1
                    continue
                self.action_types[_short_type(action.get("$type"))] += 1
                local_actions += 1
                for _field, value in _text_values(action):
                    self.dataset.add_sensitive(value)

        for node_id, count in node_ids.items():
            if count > 1:
                self.dataset.warnings["DUPLICATE_NODE_ID"] += count - 1

        for pattern in cast_patterns:
            self._classify_pattern(pattern, territory, job, doc_id)

        row["nodesEnabled"] += local_nodes
        row["conditions"] += local_conds
        row["actions"] += local_actions
        row["enemyCastConds"] += len(cast_patterns)
        job_row["nodesEnabled"] += local_nodes
        job_row["conditions"] += local_conds
        job_row["actions"] += local_actions
        tj_row["nodesEnabled"] += local_nodes
        tj_row["conditions"] += local_conds
        tj_row["actions"] += local_actions
        self.nodes_enabled += local_nodes
        self.conditions += local_conds
        self.actions += local_actions
        self.casts += len(cast_patterns)

        if seen_wipe:
            self.wipe_docs[doc_id] = {"territoryId": territory, "jobId": job}
        for node, depth, node_type in death_reset_nodes:
            counts = _subtree_counts(node)
            self.death_reset_branches.append(
                {"territoryId": territory, "docId": doc_id, "nodeType": node_type, "depth": depth, **counts}
            )

    def _classify_pattern(self, pattern, territory, job, doc_id):
        self.patterns.add(pattern)
        row = self.by_territory[territory]
        tj_row = self.by_territory_job[(territory, job)]
        if COMPOSITE_RE.search(pattern):
            item = self.composite_index.setdefault((territory, pattern), {"occurrences": 0, "docs": set()})
            item["occurrences"] += 1
            item["docs"].add(doc_id)
            row["composite"] += 1
            self._group(territory, job, "composite", _anchor_hash(pattern))
            return
        matches = _match_count(pattern, self.event_index.get(territory))
        if matches == 0:
            item = self.gap_index.setdefault((territory, pattern), {"occurrences": 0, "docs": set()})
            item["occurrences"] += 1
            item["docs"].add(doc_id)
            row["none"] += 1
            tj_row["gaps"] += 1
            if pattern.isdigit():
                row["locatableGapOccurrences"] += 1
                self._group(territory, job, "gap-id", int(pattern))
            else:
                self._group(territory, job, "gap-name", _anchor_hash(pattern))
        elif matches == 1:
            row["unique"] += 1
        else:
            item = self.many_index.setdefault(
                (territory, pattern), {"occurrences": 0, "docs": set(), "matches": matches}
            )
            item["occurrences"] += 1
            item["docs"].add(doc_id)
            item["matches"] = matches
            row["many"] += 1
            tj_row["ambiguous"] += 1
            if pattern.isdigit():
                row["ambiguousIdOccurrences"] += 1
                self._group(territory, job, "multi-id", int(pattern))
            else:
                self._group(territory, job, "multi-name", _anchor_hash(pattern))

    def _group(self, territory, job, kind, anchor):
        item = self.group_index.setdefault((territory, job, kind), {"occurrences": 0, "anchors": set()})
        item["occurrences"] += 1
        if len(item["anchors"]) < 4:
            item["anchors"].add(anchor)


def _doc_refs(docs, limit):
    return sorted(docs)[:limit]


def _gap_rows(audit, numeric):
    rows = []
    for (territory, pattern), item in sorted(
        audit.gap_index.items(), key=lambda pair: (pair[0][0], pair[0][1])
    ):
        if pattern.isdigit() != numeric:
            continue
        entry = {
            "territoryId": territory,
            "occurrences": item["occurrences"],
            "docCount": len(item["docs"]),
            "docIds": _doc_refs(item["docs"], audit.dataset.max_doc_refs),
        }
        if numeric:
            entry["actionId"] = int(pattern)
        else:
            entry["anchorSha256"] = _anchor_hash(pattern)
        rows.append(entry)
    return rows


def _many_rows(audit, numeric):
    rows = []
    for (territory, pattern), item in sorted(
        audit.many_index.items(), key=lambda pair: (pair[0][0], pair[0][1])
    ):
        if pattern.isdigit() != numeric:
            continue
        entry = {
            "territoryId": territory,
            "occurrences": item["occurrences"],
            "matchCount": item["matches"],
            "docCount": len(item["docs"]),
            "docIds": _doc_refs(item["docs"], audit.dataset.max_doc_refs),
        }
        if numeric:
            entry["actionId"] = int(pattern)
        else:
            entry["anchorSha256"] = _anchor_hash(pattern)
        rows.append(entry)
    return rows


def _composite_rows(audit):
    rows = []
    for (territory, pattern), item in sorted(
        audit.composite_index.items(), key=lambda pair: (pair[0][0], pair[0][1])
    ):
        atoms = [part for part in pattern.split("|") if part]
        rows.append(
            {
                "territoryId": territory,
                "patternSha256": _anchor_hash(pattern),
                "atomCount": len(atoms),
                "numericAtoms": sum(1 for part in atoms if part.isdigit()),
                "nameAtoms": sum(1 for part in atoms if not part.isdigit()),
                "occurrences": item["occurrences"],
                "docCount": len(item["docs"]),
                "docIds": _doc_refs(item["docs"], audit.dataset.max_doc_refs),
            }
        )
    return rows


def _group_rows(audit):
    rows = []
    for (territory, job, kind), item in sorted(audit.group_index.items()):
        anchors = sorted(item["anchors"], key=lambda value: (isinstance(value, str), str(value)))
        rows.append(
            {
                "territoryId": territory,
                "jobId": job,
                "kind": kind,
                "occurrences": item["occurrences"],
                "sampleAnchors": anchors,
            }
        )
    return rows


def _top(rows, limit):
    return sorted(rows, key=lambda row: (-row["occurrences"], row["territoryId"], str(row.get("actionId"))))[
        :limit
    ]


def _check_leak(payload_text, sensitive):
    checked = 0
    violations = 0
    values = sorted(sensitive)
    if len(values) > LEAK_SAMPLE:
        stride = max(1, len(values) // LEAK_SAMPLE)
        values = values[::stride][:LEAK_SAMPLE]
    for value in values:
        checked += 1
        if value in payload_text:
            violations += 1
    return {"valuesChecked": checked, "violations": violations}


def _event_names(event_index):
    names = set()
    for slot in event_index.values():
        names.update(slot["names"].keys())
    return {name for name in names if len(name) >= LEAK_MIN_LEN}


def build_report(args):
    territories = args.territory or list(DEFAULT_TERRITORIES)
    dataset = Dataset(args.meta, args.links, territories, args.max_doc_refs)
    encounters_dir = args.encounters
    if not os.path.isabs(encounters_dir):
        encounters_dir = os.path.join(args.repo_root, encounters_dir)
    event_index, event_files, event_anomalies = build_event_index(encounters_dir)
    audit = Audit(dataset, event_index, event_files, event_anomalies, territories)

    unique = sum(row["unique"] for row in audit.by_territory.values())
    many = sum(row["many"] for row in audit.by_territory.values())
    none = sum(row["none"] for row in audit.by_territory.values())
    composite = sum(row["composite"] for row in audit.by_territory.values())
    distinct_patterns = len(audit.patterns)

    locatable_gaps = _gap_rows(audit, True)
    name_gaps = _gap_rows(audit, False)
    multi_ids = _many_rows(audit, True)
    multi_names = _many_rows(audit, False)
    composites = _composite_rows(audit)

    actual = {
        "documents": len(dataset.documents),
        "nodesEnabled": audit.nodes_enabled,
        "conditions": audit.conditions,
        "actions": audit.actions,
        "enemyCastConds": audit.casts,
        "compositeOccurrences": composite,
        "unique": unique,
        "many": many,
        "none": none,
    }
    reproduction = {}
    if not args.no_verify_expectations and set(territories) == set(DEFAULT_TERRITORIES):
        reproduction = {
            key: {"expected": expected, "actual": actual[key], "ok": actual[key] == expected}
            for key, expected in PLAN_EXPECTATIONS.items()
        }

    error_counts = dict(sorted(dataset.errors.items()))
    warning_counts = dict(sorted(dataset.warnings.items()))
    warning_counts["ROOT_WITHOUT_TYPE"] = sum(
        1 for entry in dataset.documents if not entry["document"]["TreeRoot"].get("$type")
    )
    warning_counts["ORPHAN_LINK"] = dataset.orphan_links
    warning_counts["DUPLICATE_CONTENT"] = dataset.duplicate_content
    warning_counts["DUPLICATE_GUID"] = dataset.duplicate_guid
    warning_counts["DUPLICATE_META_ID"] = dataset.duplicate_meta_ids
    warning_counts["DUPLICATE_LINK_ID"] = dataset.duplicate_link_ids
    warning_counts["DUPLICATE_EVENT_ID"] = event_anomalies.get("DUPLICATE_EVENT_ID", 0)
    warning_counts["EVENT_MISSING_FIELD"] = event_anomalies.get("EVENT_MISSING_FIELD", 0)
    warning_counts["ENCOUNTER_NO_TERRITORY"] = event_anomalies.get("ENCOUNTER_NO_TERRITORY", 0)

    report = {
        "schemaVersion": SCHEMA_VERSION,
        "tool": {"name": TOOL_NAME, "version": TOOL_VERSION},
        "invocation": {
            "metaFile": os.path.basename(args.meta),
            "linksFile": os.path.basename(args.links),
            "encountersDir": os.path.basename(encounters_dir.rstrip("\\/")),
            "territories": sorted(territories),
            "maxDocRefs": args.max_doc_refs,
            "top": args.top,
        },
        "sources": {
            "meta": {
                "file": os.path.basename(args.meta),
                "sha256": _sha256_file(args.meta),
                "rows": dataset.meta_rows,
            },
            "links": {
                "file": os.path.basename(args.links),
                "sha256": _sha256_file(args.links),
                "rows": dataset.link_rows,
            },
            "selection": {
                "territoryIds": sorted(territories),
                "metaRows": dataset.selected_meta,
                "documents": len(dataset.documents),
            },
            "dedupe": {
                "key": "originSha256",
                "duplicateMetaIds": dataset.duplicate_meta_ids,
                "duplicateLinkIds": dataset.duplicate_link_ids,
                "duplicateContent": dataset.duplicate_content,
                "duplicateGuid": dataset.duplicate_guid,
                "droppedDocuments": dataset.dropped_documents,
            },
            "missing": {
                "metaWithoutLink": dataset.meta_without_link,
                "linkWithoutMeta": dataset.orphan_links,
                "documentsWithoutEncounter": sum(
                    1 for entry in dataset.documents if entry["territoryId"] not in event_index
                ),
            },
            "encounters": {
                "files": len(event_files),
                "territories": len(event_index),
                "distinctActionIds": sum(len(slot["ids"]) for slot in event_index.values()),
                "distinctNames": sum(len(slot["names"]) for slot in event_index.values()),
            },
        },
        "totals": {
            "documents": len(dataset.documents),
            "nodes": {
                "all": audit.nodes_all,
                "enabled": audit.nodes_enabled,
                "disabled": audit.nodes_all - audit.nodes_enabled,
            },
            "conditions": audit.conditions,
            "actions": audit.actions,
            "enemyCasts": {
                "conditions": audit.casts,
                "distinctPatterns": distinct_patterns,
                "composite": {"occurrences": composite, "distinct": len(audit.composite_index)},
                "match": {"unique": unique, "many": many, "none": none, "compared": unique + many + none},
            },
            "nonV6Documents": dataset.non_v6,
        },
        "reproduction": reproduction,
        "byTerritory": [audit.by_territory[territory] for territory in sorted(audit.by_territory)],
        "byJob": [dict(jobId=job, **audit.by_job[job]) for job in sorted(audit.by_job)],
        "byTerritoryJob": [
            dict(territoryId=territory, jobId=job, **row)
            for (territory, job), row in sorted(audit.by_territory_job.items())
        ],
        "byType": {
            "node": dict(sorted(audit.node_types.items())),
            "condition": dict(sorted(audit.cond_types.items())),
            "action": dict(sorted(audit.action_types.items())),
        },
        "anchorAudit": {
            "scope": "same territory: legacy RegexNameOrId vs new-axis event actionId string or name, exact match",
            "locatableGaps": locatable_gaps,
            "nameOnlyGaps": name_gaps,
            "ambiguities": {
                "multiEventIds": multi_ids,
                "multiEventNames": multi_names,
                "composites": composites,
            },
            "groups": _group_rows(audit),
            "samples": {
                "locatableGaps": _top(locatable_gaps, args.top),
                "multiEventIds": _top(multi_ids, args.top),
                "nameOnlyGaps": _top(name_gaps, args.top),
                "composites": _top(composites, args.top),
            },
        },
        "wipeTrees": {
            "rule": (
                "explicit wipe/restart marker in enabled node text fields or document title/name/note; "
                "death-reset branches and StopWhenDead branches are listed separately"
            ),
            "tokenClasses": {"wipe": list(WIPE_TOKENS), "deathReset": list(DEATH_RESET_TOKENS)},
            "explicitWipeTrees": [
                {"docId": doc_id, **info} for doc_id, info in sorted(audit.wipe_docs.items())
            ],
            "deathResetBranches": sorted(
                audit.death_reset_branches,
                key=lambda row: (row["territoryId"], row["docId"], row["depth"], row["nodeType"]),
            ),
            "deathStopBranches": {
                "count": audit.death_stop["count"],
                "byTerritory": dict(sorted(audit.death_stop["byTerritory"].items())),
            },
        },
        "errors": {"counts": error_counts, "total": sum(error_counts.values())},
        "warnings": {"counts": warning_counts, "total": sum(warning_counts.values())},
        "privacy": {
            "freeTextCopied": False,
            "excludedFromLeakScan": list(LEAK_EXCLUDED_SECTIONS),
            "note": "byType keys are document $type class names and may be author-defined; they are structural "
            "identifiers required for the type breakdown. Titles, authors, document names, notes, node "
            "display names, remarks, scripts and pattern text are never copied.",
            "minLeakLength": LEAK_MIN_LEN,
        },
    }

    checks = [
        {"id": "documents", "ok": len(dataset.documents) > 0, "actual": len(dataset.documents)},
        {
            "id": "nodes_split",
            "ok": audit.nodes_enabled <= audit.nodes_all,
            "enabled": audit.nodes_enabled,
            "all": audit.nodes_all,
        },
        {
            "id": "cast_buckets",
            "ok": unique + many + none + composite == audit.casts,
            "classified": unique + many + none + composite,
            "conditions": audit.casts,
        },
        {"id": "decode_errors", "ok": sum(dataset.errors.values()) == 0, "total": sum(dataset.errors.values())},
        {
            "id": "expectations",
            "ok": not reproduction or all(item["ok"] for item in reproduction.values()),
            "checked": bool(reproduction),
        },
    ]

    scan_text = _leak_scan_text(report)
    leak = _check_leak(scan_text, dataset.sensitive | _event_names(event_index))
    checks.append(
        {
            "id": "no_text_leak",
            "ok": leak["violations"] == 0,
            "valuesChecked": leak["valuesChecked"],
            "excludedSections": list(LEAK_EXCLUDED_SECTIONS),
        }
    )
    report["checks"] = checks
    report["ok"] = all(check["ok"] for check in checks)
    payload = json.dumps(report, ensure_ascii=False, sort_keys=True, indent=2)
    return report, payload


def _leak_scan_text(report):
    """泄露检查扫描的载荷文本：排除 byType 的结构化类型名。"""
    trimmed = dict(report)
    for section in LEAK_EXCLUDED_SECTIONS:
        trimmed[section] = {}
    return json.dumps(trimmed, ensure_ascii=False, sort_keys=True, indent=2)


def parse_args(argv):
    parser = argparse.ArgumentParser(description="Offline static audit of AEAssist3 CloudTriggerline data.")
    parser.add_argument("--meta", required=True, help="CloudTriggerline.json (metadata export)")
    parser.add_argument("--links", required=True, help="CloudTriggerlineLinkData.json (base64 documents)")
    parser.add_argument("--encounters", default=DEFAULT_ENCOUNTERS, help="new-axis encounter directory")
    parser.add_argument("--repo-root", default=".", help="base directory for relative --encounters")
    parser.add_argument("--territory", type=int, action="append", help="territoryId to audit (repeatable)")
    parser.add_argument("--out", default=os.path.join("artifacts", "strategy", "legacy.json"))
    parser.add_argument("--top", type=int, default=20, help="sample rows per anchor kind")
    parser.add_argument("--max-doc-refs", type=int, default=3, help="doc ids kept per anchor")
    parser.add_argument("--no-verify-expectations", action="store_true", help="skip plan number comparison")
    parser.add_argument("--quiet", action="store_true", help="do not print the summary line")
    return parser.parse_args(argv)


def main(argv=None):
    args = parse_args(argv)
    if os.path.realpath(args.out) in (os.path.realpath(args.meta), os.path.realpath(args.links)):
        raise ValueError('Output must not overwrite an input.')
    report, payload = build_report(args)
    out_dir = os.path.dirname(os.path.abspath(args.out))
    os.makedirs(out_dir, exist_ok=True)
    with open(args.out, "w", encoding="utf-8", newline="\n") as handle:
        handle.write(payload)
        handle.write("\n")
    if not args.quiet:
        totals = report["totals"]
        match = totals["enemyCasts"]["match"]
        print(
            "documents={documents} nodes={nodes} conditions={conditions} actions={actions} "
            "enemyCasts={casts} unique={unique} many={many} none={none} composite={composite} "
            "ok={ok} -> {out}".format(
                documents=totals["documents"],
                nodes=totals["nodes"]["enabled"],
                conditions=totals["conditions"],
                actions=totals["actions"],
                casts=totals["enemyCasts"]["conditions"],
                unique=match["unique"],
                many=match["many"],
                none=match["none"],
                composite=totals["enemyCasts"]["composite"]["occurrences"],
                ok=report["ok"],
                out=args.out,
            )
        )
    return 0 if report["ok"] else 2


if __name__ == "__main__":
    sys.exit(main())
