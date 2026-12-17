#!/usr/bin/env python3
"""Fail on missing/extra translation keys or duplicate JSON keys."""
import json
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
LANGS = ('en', 'uk', 'de', 'es', 'pt', 'zh')


def unique(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError(f'Duplicate key: {key}')
        result[key] = value
    return result


def main():
    ok = True
    for folder in ('Assets/lang', 'launcher/Assets/lang'):
        data = {lang: json.loads((ROOT / folder / f'{lang}.json').read_text(encoding='utf-8-sig'),
                                object_pairs_hook=unique) for lang in LANGS}
        baseline = set(data['en'])
        for lang, values in data.items():
            missing, extra = baseline - values.keys(), values.keys() - baseline
            if missing or extra:
                ok = False
                print(f'{folder}/{lang}: missing={sorted(missing)}, extra={sorted(extra)}')
        print(f'{folder}: {len(baseline)} reference keys, {len(data)} languages')
    return 0 if ok else 1


if __name__ == '__main__':
    raise SystemExit(main())
