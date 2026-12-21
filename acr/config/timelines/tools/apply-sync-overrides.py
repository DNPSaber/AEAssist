"""在生成后的副本轴上应用已核实的校时点覆盖。"""

import argparse
import json
from pathlib import Path
import re


TOOLS = Path(__file__).resolve().parent
BASE = TOOLS.parent / '_baseline' / 'encounters'
DECODER = json.JSONDecoder()
SPACE = re.compile(r'[ \t\r\n]*')


def json_members(text, start):
    """Return a container's immediate key, key start, and value span."""
    is_object = text[start] == '{'
    end_marker = '}' if is_object else ']'
    cursor = SPACE.match(text, start + 1).end()
    index = 0
    while text[cursor] != end_marker:
        key_start = cursor
        if is_object:
            key, end = DECODER.raw_decode(text, cursor)
            colon = SPACE.match(text, end).end()
            cursor = SPACE.match(text, colon + 1).end()
        else:
            key = index
        _, end = DECODER.raw_decode(text, cursor)
        yield key, key_start, cursor, end
        cursor = SPACE.match(text, end).end()
        if text[cursor] == ',':
            cursor = SPACE.match(text, cursor + 1).end()
        index += 1


def render_object(text, line_start, start, end, value):
    source = text[start:end]
    first_key = re.match(r'\{(\r?\n)([ \t]*)"', source)
    if not first_key:
        return json.dumps(value, ensure_ascii=False)
    parent_indent = text[text.rfind('\n', 0, line_start) + 1:line_start]
    newline, child_indent = first_key.groups()
    if not child_indent.startswith(parent_indent):
        return json.dumps(value, ensure_ascii=False)
    indent = child_indent[len(parent_indent):]
    return (newline + parent_indent).join(json.dumps(value, ensure_ascii=False, indent=indent).split('\n'))


def rewrite(text, edits, additions):
    cache = {}
    changes = []

    def locate(path):
        container = SPACE.match(text).end()
        for depth, key in enumerate(path):
            prefix = path[:depth]
            if prefix not in cache:
                cache[prefix] = {member[0]: member[1:] for member in json_members(text, container)}
            _, container, _ = cache[prefix][key]
        return container

    for path, replacement in edits:
        members = {member[0]: member[1:] for member in json_members(text, locate(path))}
        missing = []
        for key, value in replacement.items():
            if key not in members:
                missing.append((key, value))
                continue
            key_start, start, end = members[key]
            encoded = render_object(text, key_start, start, end, value) if key == 'trigger' else str(value)
            changes.append((start, end, encoded))
        if missing:
            trigger_key, trigger_start, _ = members['trigger']
            newline = text.rfind('\n', 0, trigger_key)
            indent = text[newline + 1:trigger_key]
            gap = text[newline:trigger_key] if newline >= 0 and not indent.strip() else ' '
            if gap.startswith('\n') and newline > 0 and text[newline - 1] == '\r':
                gap = '\r' + gap
            _, key_end = DECODER.raw_decode(text, trigger_key)
            spacing = text[key_end:trigger_start]
            fields = ''.join(f'{json.dumps(key)}{spacing}{value},{gap}' for key, value in missing)
            changes.append((trigger_key, trigger_key, fields))

    for path, points in additions.items():
        array = locate(path)
        members = list(json_members(text, array))
        if members:
            _, _, start, end = members[-1]
            indent = re.search(r'\r?\n[ \t]*\Z', text[array + 1:start])
            separator = ',' + indent.group() if indent else ', '
            objects = [render_object(text, start, start, end, point) for point in points]
            changes.append((end, end, separator + separator.join(objects)))
        else:
            objects = [json.dumps(point, ensure_ascii=False) for point in points]
            changes.append((array + 1, array + 1, ', '.join(objects)))

    for start, end, value in sorted(changes, key=lambda change: change[:2], reverse=True):
        text = text[:start] + value + text[end:]
    return text


def event_sync_point(phase, rule, primary, location):
    event_id = rule['fromEvent']
    events = [event for event in phase.get('events', []) if event['id'] == event_id]
    offset, action = rule['offsetMs'], rule['actionId']
    if len(events) != 1:
        raise ValueError(f'{location}: expected one event {event_id!r}, found {len(events)}')
    event = events[0]
    cast = event.get('castMs')
    if event['offsetMs'] != offset or event['actionId'] != action or type(cast) is not int or cast <= 0:
        raise ValueError(f'{location}: event {event_id!r} must match the offset and action and have a cast')
    window = rule.get('windowMs')
    if 'alternateIds' in rule or type(window) is not int or window < 0:
        raise ValueError(f'{location}: fromEvent requires a nonnegative windowMs and a single action')
    before = rule.get('windowBeforeMs', window)
    if type(before) is not int or before < 0:
        raise ValueError(f'{location}: windowBeforeMs must be a nonnegative integer')
    return dict(expectedOffsetMs=offset, windowBeforeMs=before, windowAfterMs=window, trigger=primary)


def apply_overrides(document, overrides):
    phases = document['schedule']['phaseGraph']['phases']
    seen = set()
    edits = []
    additions = {}
    for rule in sorted(overrides, key=lambda item: ('fromEvent' in item, item['offsetMs'])):
        phase_id, offset, action = rule['phase'], rule['offsetMs'], rule['actionId']
        key = (phase_id, offset, action)
        location = f"{document['id']}/{phase_id}@{offset} action={action}"
        if key in seen:
            raise ValueError(f'{location}: duplicate override')
        seen.add(key)
        if not isinstance(phase_id, str) or type(offset) is not int or offset < 0 or type(action) is not int or action <= 0:
            raise ValueError(f'{location}: invalid sync point selector')
        if not rule.keys() <= {'phase', 'offsetMs', 'actionId', 'windowMs', 'alternateIds',
                               'fromEvent', 'windowBeforeMs'}:
            raise ValueError(f'{location}: unknown override field')
        if 'windowBeforeMs' in rule and 'fromEvent' not in rule:
            raise ValueError(f'{location}: windowBeforeMs requires fromEvent')
        if 'windowMs' not in rule and 'alternateIds' not in rule:
            raise ValueError(f'{location}: override needs windowMs or alternateIds')

        primary = {'kind': 'ability-cast', 'actionId': action}
        phase_matches = [(index, phase) for index, phase in enumerate(phases) if phase['id'] == phase_id]
        if len(phase_matches) != 1:
            raise ValueError(f'{location}: expected one phase, found {len(phase_matches)}')
        phase_index, phase = phase_matches[0]
        group_path = ('schedule', 'phaseGraph', 'phases', phase_index, 'syncPoints')
        points = phase.get('syncPoints', [])
        matches = [(index, point) for index, point in enumerate(points) if point['expectedOffsetMs'] == offset]
        if 'fromEvent' in rule:
            point = event_sync_point(phase, rule, primary, location)
            if matches:
                if len(matches) != 1 or matches[0][1] != point:
                    raise ValueError(f'{location}: existing sync point conflicts with event override')
            if 'syncPoints' not in phase:
                raise ValueError(f'{location}: expected a syncPoints array')
            start = offset - point['windowBeforeMs']
            end = offset + point['windowAfterMs']
            if any(existing['expectedOffsetMs'] != offset
                   and existing['expectedOffsetMs'] + existing.get('windowAfterMs', 0) >= start
                   and existing['expectedOffsetMs'] - existing.get('windowBeforeMs', 0) <= end
                   for existing in points):
                raise ValueError(f'{location}: event sync point overlaps an existing window')
            if matches:
                continue
            if any(existing['expectedOffsetMs'] >= offset for existing in points):
                raise ValueError(f'{location}: event sync point must follow all existing windows without overlap')
            additions.setdefault(group_path, []).append(point)
            points.append(point)
            continue

        trigger = primary
        if 'alternateIds' in rule:
            alternates = rule['alternateIds']
            if (not isinstance(alternates, list) or not alternates
                    or any(type(value) is not int or value <= 0 for value in alternates)
                    or len(set([action, *alternates])) != 1 + len(alternates)):
                raise ValueError(f'{location}: alternateIds must contain distinct positive action IDs other than the primary')
            trigger = {'kind': 'any', 'children': [
                primary, *({'kind': 'ability-cast', 'actionId': value} for value in alternates),
            ]}

        if len(matches) != 1:
            raise ValueError(f'{location}: expected one sync point at this phase offset, found {len(matches)}')
        point_index, point = matches[0]
        if point['trigger'] not in (primary, trigger):
            raise ValueError(f'{location}: unexpected sync trigger {point["trigger"]!r}')
        replacement = {'trigger': trigger}
        if 'windowMs' in rule:
            window = rule['windowMs']
            if type(window) is not int or window < 0:
                raise ValueError(f'{location}: windowMs must be a nonnegative integer')
            replacement.update(windowBeforeMs=window, windowAfterMs=window)
        changes = {key: value for key, value in replacement.items() if point.get(key) != value}
        if changes:
            edits.append((group_path + (point_index,), changes))
            point.update(changes)
    return edits, additions


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--overrides', type=Path, default=TOOLS / 'sync-overrides.json')
    parser.add_argument('--encounters-dir', type=Path, default=BASE)
    parser.add_argument('--encounter', type=Path, action='append',
                        help='只处理所列生成文件，按文件内 id 查找覆盖。可重复指定。')
    parser.add_argument('--check', action='store_true', help='只检查是否已应用，过期时退出非零。')
    args = parser.parse_args()
    pending = {}
    try:
        overrides = json.loads(args.overrides.read_bytes())
        paths = args.encounter
        if paths is None:
            paths = []
            for slug in overrides:
                matches = sorted(args.encounters_dir.glob(f'*/{slug}.encounter.json'))
                if len(matches) != 1:
                    raise ValueError(f'{slug}: expected one encounter file in {args.encounters_dir}, found {len(matches)}')
                paths.extend(matches)
        loaded = set()
        for path in paths:
            raw = path.read_bytes()
            encoding = 'utf-8-sig' if raw.startswith(b'\xef\xbb\xbf') else 'utf-8'
            source = raw.decode(encoding)
            document = json.loads(source)
            slug = document['id']
            if slug not in overrides or slug in loaded:
                raise ValueError(f'{path}: missing or duplicate encounter override for {slug}')
            loaded.add(slug)
            edits, additions = apply_overrides(document, overrides[slug])
            if edits or additions:
                pending[path] = rewrite(source, edits, additions).encode(encoding)
    except (KeyError, OSError, TypeError, ValueError) as error:
        parser.error(str(error))

    if args.check and pending:
        parser.exit(1, 'Sync overrides pending: ' + ', '.join(map(str, pending)) + '\n')
    for path, content in pending.items():
        path.write_bytes(content)
    print(f'Checked {len(paths)} encounter(s), updated {len(pending)}.')


if __name__ == '__main__':
    main()
