"""定向覆盖和检查命令的离线测试。"""

import json
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


SCRIPT = Path(__file__).with_name('apply-sync-overrides.py')


class SyncOverrideTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.encounter = self.root / 'dummy' / 'timeline' / 'encounter.json'
        self.encounter.parent.mkdir(parents=True)
        self.overrides = self.root / 'overrides.json'
        self.cast = {'kind': 'ability-cast', 'actionId': 46298}
        self.point = {'expectedOffsetMs': 25978, 'windowBeforeMs': 3000, 'windowAfterMs': 3000,
                      'trigger': self.cast}
        self.points = [self.point, dict(self.point, expectedOffsetMs=47420)]
        self.doc = {'id': 'dummy', 'title': '测试', 'schedule': {
            'phaseGraph': {'phases': [{'id': 'p3', 'syncPoints': self.points}]}}}
        self.overrides.write_text(json.dumps({'dummy': [
            {'phase': 'p3', 'offsetMs': 25978, 'actionId': 46298, 'windowMs': 1000,
             'alternateIds': [46299, 46300]},
        ]}), encoding='utf-8')
        self.write_encounter()

    def write_encounter(self):
        raw = json.dumps(self.doc, ensure_ascii=False, indent=2) + '\n'
        self.encounter.write_bytes(raw.replace('\n', '\r\n').encode('utf-8'))

    def run_tool(self, *args):
        return subprocess.run([sys.executable, SCRIPT, '--overrides', self.overrides, *args],
                              capture_output=True, text=True)

    def test_updates_only_one_point_and_can_check_without_writing(self):
        original = self.encounter.read_bytes()
        args = ('--encounter', self.encounter)
        result = self.run_tool(*args, '--check')
        self.assertEqual(result.returncode, 1, result.stderr)
        self.assertEqual(self.encounter.read_bytes(), original)

        result = self.run_tool(*args)
        self.assertEqual(result.returncode, 0, result.stderr)
        self.point.update(windowBeforeMs=1000, windowAfterMs=1000, trigger={'kind': 'any', 'children': [
            self.cast, dict(self.cast, actionId=46299), dict(self.cast, actionId=46300),
        ]})
        actual = self.encounter.read_bytes()
        self.assertEqual(json.loads(actual), self.doc)
        self.assertEqual(actual, (json.dumps(self.doc, ensure_ascii=False, indent=2) + '\n')
                         .replace('\n', '\r\n').encode('utf-8'))

        for mode in ([], ['--check']):
            result = self.run_tool('--encounters-dir', self.root, *mode)
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertEqual(self.encounter.read_bytes(), actual)

    def test_rejects_changed_or_ambiguous_targets(self):
        for offset, trigger, duplicate, error in (
            (26000, self.cast, False, 'found 0'),
            (25978, dict(self.cast, actionId=1), False, 'unexpected sync trigger'),
            (25978, self.cast, True, 'found 2'),
        ):
            with self.subTest(error=error):
                self.point.update(expectedOffsetMs=offset, trigger=trigger)
                self.points[1]['expectedOffsetMs'] = offset if duplicate else 47420
                self.write_encounter()
                original = self.encounter.read_bytes()
                result = self.run_tool('--encounter', self.encounter)
                self.assertNotEqual(result.returncode, 0)
                self.assertIn(error, result.stderr)
                self.assertEqual(self.encounter.read_bytes(), original)

    def test_preserves_non_target_bytes_without_canonical_formatting(self):
        del self.point['windowBeforeMs']
        original = json.dumps(self.doc, ensure_ascii=True, separators=(',', ':'))
        original = original.replace('"schedule":{', '\r\n\t"schedule" : { ')
        original = original.replace('"expectedOffsetMs":25978,', '"expectedOffsetMs" : 25978 ,\n')
        original = original.replace('"trigger"', '"tr\\u0069gger"')
        self.encounter.write_bytes(b'\xef\xbb\xbf' + original.encode('ascii'))
        self.overrides.write_text(json.dumps({'dummy': [
            {'phase': 'p3', 'offsetMs': 25978, 'actionId': 46298, 'windowMs': 1000},
        ]}), encoding='utf-8')

        result = self.run_tool('--encounter', self.encounter)
        self.assertEqual(result.returncode, 0, result.stderr)
        expected = original.replace('"windowAfterMs":3000,"tr\\u0069gger"',
                                    '"windowAfterMs":1000,"windowBeforeMs":1000, "tr\\u0069gger"', 1)
        self.assertEqual(self.encounter.read_bytes(), b'\xef\xbb\xbf' + expected.encode('ascii'))

    def write_event_override(self, offset=65000, **options):
        phase = self.doc['schedule']['phaseGraph']['phases'][0]
        event = {'id': 'p3_18580_2', 'offsetMs': offset, 'actionId': 18580, 'castMs': 4993}
        phase['events'] = [event]
        self.overrides.write_text(json.dumps({'dummy': [
            {'phase': 'p3', 'offsetMs': offset, 'actionId': 18580, 'windowMs': 5000,
             'fromEvent': 'p3_18580_2', **options},
        ]}), encoding='utf-8')
        self.write_encounter()
        return event

    def test_appends_event_point_in_order_and_only_once(self):
        self.write_event_override()
        args = ('--encounter', self.encounter)
        original = self.encounter.read_bytes()
        self.assertEqual(self.run_tool(*args, '--check').returncode, 1)
        self.assertEqual(self.encounter.read_bytes(), original)
        result = self.run_tool(*args)
        self.assertEqual(result.returncode, 0, result.stderr)
        output = self.encounter.read_bytes()
        self.points.append({'expectedOffsetMs': 65000, 'windowBeforeMs': 5000, 'windowAfterMs': 5000,
                            'trigger': {'kind': 'ability-cast', 'actionId': 18580}})
        self.assertEqual(json.loads(output), self.doc)
        self.write_encounter()
        self.assertEqual(output, self.encounter.read_bytes())
        for options in ((), ('--check',)):
            result = self.run_tool(*args, *options)
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertEqual(self.encounter.read_bytes(), output)

    def test_event_override_rejects_invalid_evidence_and_conflicts(self):
        for change, error in (
            ({'id': 'missing'}, 'expected one event'),
            ({'offsetMs': 65001}, 'must match'),
            ({'actionId': 1}, 'must match'),
            ({'castMs': 0}, 'have a cast'),
        ):
            with self.subTest(change=change):
                self.write_event_override().update(change)
                self.write_encounter()
                original = self.encounter.read_bytes()
                result = self.run_tool('--encounter', self.encounter)
                self.assertNotEqual(result.returncode, 0)
                self.assertIn(error, result.stderr)
                self.assertEqual(self.encounter.read_bytes(), original)
        for offset, error in ((47420, 'conflicts with event override'), (50000, 'overlaps'),
                              (0, 'must follow')):
            with self.subTest(offset=offset):
                self.write_event_override(offset)
                original = self.encounter.read_bytes()
                result = self.run_tool('--encounter', self.encounter)
                self.assertNotEqual(result.returncode, 0)
                self.assertIn(error, result.stderr)
                self.assertEqual(self.encounter.read_bytes(), original)

    def test_event_override_accepts_asymmetric_window(self):
        self.write_event_override(windowBeforeMs=11000)
        result = self.run_tool('--encounter', self.encounter)
        self.assertEqual(result.returncode, 0, result.stderr)
        point = json.loads(self.encounter.read_bytes())['schedule']['phaseGraph']['phases'][0]['syncPoints'][-1]
        self.assertEqual((point['windowBeforeMs'], point['windowAfterMs']), (11000, 5000))
        result = self.run_tool('--encounter', self.encounter, '--check')
        self.assertEqual(result.returncode, 0, result.stderr)

    def test_asymmetric_window_rejects_invalid_values_and_overlap(self):
        for value, error in ((-1, 'must be a nonnegative integer'), (1.5, 'must be a nonnegative integer'),
                             (True, 'must be a nonnegative integer'), (14580, 'overlaps')):
            with self.subTest(value=value):
                self.write_event_override(windowBeforeMs=value)
                original = self.encounter.read_bytes()
                result = self.run_tool('--encounter', self.encounter)
                self.assertNotEqual(result.returncode, 0)
                self.assertIn(error, result.stderr)
                self.assertEqual(self.encounter.read_bytes(), original)

    def test_ordinary_override_rejects_asymmetric_window(self):
        overrides = json.loads(self.overrides.read_bytes())
        overrides['dummy'][0]['windowBeforeMs'] = 1200
        self.overrides.write_text(json.dumps(overrides), encoding='utf-8')
        original = self.encounter.read_bytes()
        result = self.run_tool('--encounter', self.encounter)
        self.assertNotEqual(result.returncode, 0)
        self.assertIn('windowBeforeMs requires fromEvent', result.stderr)
        self.assertEqual(self.encounter.read_bytes(), original)

    def test_encounter_without_override_is_skipped(self):
        other = self.root / 'other' / 'timeline' / 'encounter.json'
        other.parent.mkdir(parents=True)
        other.write_text(json.dumps({'id': 'other', 'schedule': {}}), encoding='utf-8')
        applied = self.run_tool('--encounter', self.encounter)
        self.assertEqual(applied.returncode, 0, applied.stderr)

        result = self.run_tool('--encounters-dir', self.root, '--check')
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn('Checked 2 encounter(s) (1 with overrides)', result.stdout)

        result = self.run_tool('--encounter', other, '--check')
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertIn('Checked 1 encounter(s) (0 with overrides)', result.stdout)


if __name__ == '__main__':
    unittest.main()
