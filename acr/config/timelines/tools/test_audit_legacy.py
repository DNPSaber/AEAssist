#!/usr/bin/env python3
# -*- coding: utf-8 -*-
"""audit-legacy.py 的离线自测：合成旧轴/新轴夹具，不依赖外部导出数据。

运行::

    python acr/config/timelines/tools/test_audit_legacy.py -v
"""

from __future__ import annotations

import base64
import importlib.util
import json
import os
import tempfile
import unittest

HERE = os.path.dirname(os.path.abspath(__file__))
TOOL_PATH = os.path.join(HERE, "audit-legacy.py")
TERRITORY = 9999


def load_tool():
    spec = importlib.util.spec_from_file_location("audit_legacy_under_test", TOOL_PATH)
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


AUDIT = load_tool()

_IDS = iter(range(1, 100000))


def node(type_name, *, enable=True, display="节点", remark="", children=None, conds=None, actions=None,
         stop_dead=None, tag=""):
    item = {
        "$type": "AEAssist.CombatRoutine.Trigger.Node.{0}, AEAssist".format(type_name),
        "DisplayName": display,
        "Remark": remark,
        "Tag": tag,
        "Enable": enable,
        "Id": next(_IDS),
    }
    if children is not None:
        item["Childs"] = children
    if conds:
        item["TriggerConds"] = conds
    if actions:
        item["TriggerActions"] = actions
    if stop_dead is not None:
        item["StopWhenDead"] = stop_dead
    return item


def cond(type_name, **fields):
    item = {"$type": "AEAssist.CombatRoutine.Trigger.TriggerCond.{0}, AEAssist".format(type_name)}
    item.update(fields)
    return item


def cast(pattern, remark="", display="General/敌人读条使用技能"):
    return cond(
        "TriggerCondEnemyCastSpell",
        RegexNameOrId=pattern,
        NeedTargetable=False,
        Remark=remark,
        DisplayName=display,
    )


def action(type_name="TriggerActionCastSpell", remark="", display="General/释放技能"):
    return {
        "$type": "AEAssist.CombatRoutine.Trigger.TriggerAction.{0}, AEAssist".format(type_name),
        "Remark": remark,
        "DisplayName": display,
    }


def timeline(children, *, job=19, name="合成文档", note=""):
    return {
        "GUID": "guid-{0}".format(next(_IDS)),
        "ConfigVersion": 6,
        "Name": name,
        "Note": note,
        "Author": "夹具作者",
        "TargetJob": job,
        "TreeRoot": {
            "DisplayName": "Start",
            "Remark": "",
            "Enable": True,
            "Childs": children,
            "Id": next(_IDS),
        },
        "OpenerScript": "",
    }


def write_dataset(root, documents):
    """documents: list of dicts with ``id``, ``doc``, optional ``territory``/``title``/``author``/``raw``."""
    meta, links = [], []
    for index, entry in enumerate(documents):
        doc_id = entry.get("id", "{0:032x}".format(index + 1))
        territory = entry.get("territory", TERRITORY)
        meta.append(
            {
                "_id": doc_id,
                "TerrId": territory,
                "Title": entry.get("title", "合成轴{0}".format(index)),
                "Author": entry.get("author", "夹具作者"),
                "Jobs": entry.get("job", 19),
                "Category": "default",
            }
        )
        raw = entry.get("raw")
        if raw is None:
            raw = json.dumps(entry["doc"], ensure_ascii=False).encode("utf-8")
        links.append(
            {
                "_id": doc_id,
                "OriginData": {"$binary": {"base64": base64.b64encode(raw).decode("ascii"), "subType": "00"}},
            }
        )
    meta_path = os.path.join(root, "meta.json")
    links_path = os.path.join(root, "links.json")
    with open(meta_path, "w", encoding="utf-8") as handle:
        json.dump(meta, handle, ensure_ascii=False)
    with open(links_path, "w", encoding="utf-8") as handle:
        json.dump(links, handle, ensure_ascii=False)
    return meta_path, links_path


def write_encounter(root, territory, events):
    directory = os.path.join(root, "duties", "synthetic", "timeline")
    os.makedirs(directory, exist_ok=True)
    document = {
        "schemaVersion": 4,
        "territoryId": territory,
        "schedule": {"phaseGraph": {"initialPhaseId": "p1", "phases": [{"id": "p1", "events": events}]}},
    }
    path = os.path.join(directory, "encounter.json")
    with open(path, "w", encoding="utf-8") as handle:
        json.dump(document, handle, ensure_ascii=False)
    return os.path.join(root, "duties")


def run_audit(tmp, documents, events, *, extra=None, encounter_territory=None):
    meta_path, links_path = write_dataset(tmp, documents)
    encounters = write_encounter(tmp, encounter_territory or TERRITORY, events)
    out_path = os.path.join(tmp, "legacy.json")
    argv = [
        "--meta", meta_path,
        "--links", links_path,
        "--encounters", encounters,
        "--repo-root", tmp,
        "--territory", str(TERRITORY),
        "--out", out_path,
        "--no-verify-expectations",
        "--quiet",
    ]
    if extra:
        argv.extend(extra)
    code = AUDIT.main(argv)
    with open(out_path, encoding="utf-8") as handle:
        payload = json.load(handle)
    with open(out_path, encoding="utf-8") as handle:
        text = handle.read()
    return code, payload, text


def event(action_id, name="", event_id=None):
    return {"id": event_id or "ev-{0}".format(action_id), "actionId": action_id, "name": name, "kind": "Mechanic"}


class AuditCountingTests(unittest.TestCase):
    def _document(self):
        disabled_subtree = node(
            "TreeSequence",
            enable=False,
            children=[
                node("TreeCondNode", conds=[cast("111")], actions=[action()]),
                node("TreeActionNode", actions=[action(), action()]),
            ],
        )
        enabled_branch = node(
            "TreeSequence",
            children=[
                node(
                    "TreeCondNode",
                    conds=[cast("222"), cast("333|444"), cast("4782[67]"), cast("555")],
                    actions=[action()],
                ),
                node(
                    "TreeActionNode",
                    display="秘密显示名",
                    remark="秘密备注",
                    actions=[action(), action()],
                    children=[node("TreeCondNode", conds=[cast("777")])],
                ),
            ],
        )
        return timeline([disabled_subtree, enabled_branch])

    def test_disabled_subtree_excluded_and_counts(self):
        doc = self._document()
        with tempfile.TemporaryDirectory() as tmp:
            code, payload, _text = run_audit(
                tmp,
                [{"doc": doc}],
                [event(555), event(777), event(777, event_id="ev-777b")],
            )
        self.assertEqual(code, 0)
        totals = payload["totals"]
        self.assertEqual(totals["documents"], 1)
        # 禁用门节点本身计入 all/disabled，但其子树按「递归排除禁用子树」不再下钻。
        self.assertEqual(totals["nodes"], {"all": 6, "enabled": 5, "disabled": 1})
        self.assertEqual(totals["conditions"], 5)
        self.assertEqual(totals["actions"], 3)
        casts = totals["enemyCasts"]
        self.assertEqual(casts["conditions"], 5)
        self.assertEqual(casts["distinctPatterns"], 5)
        self.assertEqual(casts["composite"]["occurrences"], 2)
        self.assertEqual(casts["match"], {"unique": 1, "many": 1, "none": 1, "compared": 3})
        territory = payload["byTerritory"][0]
        self.assertEqual(territory["enemyCastConds"], 5)
        self.assertEqual(territory["composite"], 2)
        self.assertEqual(territory["none"], 1)
        self.assertEqual(territory["unique"], 1)
        self.assertEqual(territory["many"], 1)
        self.assertEqual(payload["errors"]["total"], 0)

    def test_disabled_pattern_not_reported_as_gap(self):
        doc = self._document()
        with tempfile.TemporaryDirectory() as tmp:
            _code, payload, _text = run_audit(
                tmp, [{"doc": doc}], [event(555), event(777), event(777, event_id="ev-777b")]
            )
        gaps = payload["anchorAudit"]["locatableGaps"]
        self.assertEqual([row["actionId"] for row in gaps], [222])
        composites = payload["anchorAudit"]["ambiguities"]["composites"]
        self.assertEqual(len(composites), 2)

    def test_name_and_cross_territory_matching(self):
        doc = timeline(
            [node("TreeCondNode", conds=[cast("技能甲"), cast("888")])],
        )
        with tempfile.TemporaryDirectory() as tmp:
            _code, payload, _text = run_audit(
                tmp,
                [{"doc": doc}],
                [event(555, name="技能甲")],
            )
        self.assertEqual(payload["totals"]["enemyCasts"]["match"]["unique"], 1)
        self.assertEqual(payload["totals"]["enemyCasts"]["match"]["none"], 1)

    def test_territory_scope_isolated(self):
        doc = timeline([node("TreeCondNode", conds=[cast("888")])])
        with tempfile.TemporaryDirectory() as tmp:
            _code, payload, _text = run_audit(
                tmp,
                [{"doc": doc}],
                [event(888)],
                encounter_territory=8888,
            )
        # 只审计 9999；8888 的新轴事件不参与匹配。
        self.assertEqual(payload["totals"]["documents"], 1)
        self.assertEqual(payload["totals"]["enemyCasts"]["match"]["none"], 1)


class AuditPrivacyTests(unittest.TestCase):
    def test_private_text_never_copied(self):
        document = timeline(
            [
                node(
                    "TreeCondNode",
                    display="秘密显示名ABC",
                    remark="秘密备注XYZ",
                    conds=[cond("TriggerCondGameLog", RegexValue="秘密聊天内容", MsgType=68, DisplayName="聊天")],
                    actions=[action(remark="秘密动作备注")],
                )
            ],
            name="绝密文档名",
            note="绝密备注",
        )
        with tempfile.TemporaryDirectory() as tmp:
            _code, _payload, text = run_audit(
                tmp,
                [{"doc": document, "title": "绝密标题甲", "author": "神秘作者乙"}],
                [],
            )
        for secret in ("绝密标题甲", "神秘作者乙", "绝密文档名", "绝密备注", "秘密显示名ABC", "秘密备注XYZ", "秘密聊天内容", "秘密动作备注"):
            self.assertNotIn(secret, text)

    def test_wipe_marker_listed_without_text(self):
        document = timeline([node("TreeSequence", remark="灭团重置", children=[node("TreeActionNode", actions=[action()])])])
        with tempfile.TemporaryDirectory() as tmp:
            _code, payload, text = run_audit(tmp, [{"doc": document}], [])
        self.assertEqual(len(payload["wipeTrees"]["explicitWipeTrees"]), 1)
        self.assertNotIn("灭团重置", text)

    def test_death_reset_and_stop_dead_separate(self):
        document = timeline(
            [
                node("TreeSequence", remark="死后重置", stop_dead=True, children=[node("TreeCondNode", conds=[cast("555")])]),
            ]
        )
        with tempfile.TemporaryDirectory() as tmp:
            _code, payload, _text = run_audit(tmp, [{"doc": document}], [event(555)])
        wipe = payload["wipeTrees"]
        self.assertEqual(len(wipe["explicitWipeTrees"]), 0)
        self.assertEqual(len(wipe["deathResetBranches"]), 1)
        self.assertEqual(wipe["deathResetBranches"][0]["enemyCastConds"], 1)
        self.assertEqual(wipe["deathStopBranches"]["count"], 1)

    def test_type_identifiers_do_not_trip_leak_check(self):
        # 真实数据里存在 Remark 与 $type 类名同名的情形：类型名是结构标识，不算正文泄露。
        document = timeline(
            [node("TreeActionNode", display="TriggerActionCastSpell", actions=[action()])]
        )
        with tempfile.TemporaryDirectory() as tmp:
            code, payload, _text = run_audit(tmp, [{"doc": document}], [])
        self.assertEqual(code, 0)
        leak = [check for check in payload["checks"] if check["id"] == "no_text_leak"][0]
        self.assertTrue(leak["ok"])
        self.assertEqual(leak["excludedSections"], ["byType"])


class AuditSourceTests(unittest.TestCase):
    def test_content_dedupe(self):
        document = timeline([node("TreeActionNode", actions=[action()])])
        raw = json.dumps(document, ensure_ascii=False).encode("utf-8")
        with tempfile.TemporaryDirectory() as tmp:
            _code, payload, _text = run_audit(
                tmp,
                [
                    {"doc": document, "raw": raw, "id": "a" * 32},
                    {"doc": document, "raw": raw, "id": "b" * 32},
                ],
                [],
            )
        self.assertEqual(payload["sources"]["dedupe"]["duplicateContent"], 1)
        self.assertEqual(payload["sources"]["dedupe"]["droppedDocuments"], 1)
        self.assertEqual(payload["totals"]["documents"], 1)

    def test_decode_errors_counted(self):
        good = timeline([node("TreeActionNode", actions=[action()])])
        with tempfile.TemporaryDirectory() as tmp:
            _code, payload, _text = run_audit(
                tmp,
                [
                    {"doc": good, "id": "1" * 32},
                    {"raw": b"", "id": "2" * 32, "doc": {}},
                    {"raw": b"{not json", "id": "3" * 32, "doc": {}},
                    {"raw": json.dumps({"ConfigVersion": 6}, ensure_ascii=False).encode("utf-8"), "id": "4" * 32, "doc": {}},
                ],
                [],
            )
        counts = payload["errors"]["counts"]
        self.assertEqual(counts.get("JSON_DECODE"), 2)
        self.assertEqual(counts.get("MISSING_TREE_ROOT"), 1)
        self.assertEqual(payload["totals"]["documents"], 1)

    def test_orphan_link_and_missing_link(self):
        document = timeline([node("TreeActionNode", actions=[action()])])
        with tempfile.TemporaryDirectory() as tmp:
            meta_path, links_path = write_dataset(tmp, [{"doc": document, "id": "c" * 32}])
            with open(links_path, encoding="utf-8") as handle:
                links = json.load(handle)
            links.append({"_id": "d" * 32, "OriginData": {"$binary": {"base64": "", "subType": "00"}}})
            with open(links_path, "w", encoding="utf-8") as handle:
                json.dump(links, handle)
            encounters = write_encounter(tmp, TERRITORY, [])
            code = AUDIT.main(
                [
                    "--meta", meta_path,
                    "--links", links_path,
                    "--encounters", encounters,
                    "--repo-root", tmp,
                    "--territory", str(TERRITORY),
                    "--out", os.path.join(tmp, "out.json"),
                    "--no-verify-expectations",
                    "--quiet",
                ]
            )
            with open(os.path.join(tmp, "out.json"), encoding="utf-8") as handle:
                payload = json.load(handle)
        self.assertEqual(code, 0)
        self.assertEqual(payload["sources"]["missing"]["linkWithoutMeta"], 1)
        self.assertEqual(payload["sources"]["missing"]["metaWithoutLink"], 0)

    def test_deterministic_output(self):
        document = timeline([node("TreeCondNode", conds=[cast("555")])])
        with tempfile.TemporaryDirectory() as tmp:
            _code, _payload, first = run_audit(tmp, [{"doc": document}], [event(555)])
            _code, _payload, second = run_audit(tmp, [{"doc": document}], [event(555)])
        self.assertEqual(first, second)

    def test_checks_and_ok(self):
        document = timeline([node("TreeCondNode", conds=[cast("555")])])
        with tempfile.TemporaryDirectory() as tmp:
            code, payload, _text = run_audit(tmp, [{"doc": document}], [event(555)])
        self.assertEqual(code, 0)
        self.assertTrue(payload["ok"])
        self.assertTrue(all(check["ok"] for check in payload["checks"]))
        self.assertEqual(payload["reproduction"], {})


if __name__ == "__main__":
    unittest.main(verbosity=2)
