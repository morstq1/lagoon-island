#!/usr/bin/env python3
"""Build Assets/layout-words.gz — the built-in Russian/English word lists
used by the automatic layout switcher (Services/LayoutSwitcher.cs).

Sources (Hunspell dictionaries, see THIRD-PARTY-NOTICES.md):
  * Russian: wooorm/dictionaries `dictionaries/ru` (BSD-3-Clause).
    The .dic already lists ~146k entries including many inflected forms,
    so the bases are taken as-is. Expanding every affix rule would produce
    ~1.44M forms (~4.3 MB gzipped) — too much for a layout switcher and a
    source of false positives.
  * English: wooorm/dictionaries `dictionaries/en` ((MIT AND BSD), SCOWL).
    ~48k bases are expanded through the .aff prefix/suffix rules, giving
    ~86k forms.

Words are lowercased, filtered to plain letters of the language
(2..24 chars), sorted, front-coded (shared prefix length + suffix)
and gzipped. LayoutSwitcher decompresses the resource once, lazily.

Usage:
  build-layout-dictionary.py RU.dic RU.aff EN.dic EN.aff [output.gz]
The .aff argument for Russian is accepted for symmetry; only the
English affix rules are applied (see above).
"""

import gzip
import pathlib
import re
import struct
import sys

RU_ALPHABET = "абвгдеёжзийклмнопрстуфхцчшщъыьэюя"
EN_ALPHABET = "abcdefghijklmnopqrstuvwxyz"


def clean(word, alphabet):
    word = word.strip().lower()
    if 2 <= len(word) <= 24 and all(c in alphabet for c in word):
        return word
    return None


def parse_aff(path):
    """(kind, flag) -> (cross_product, [(strip, add, condition), ...])"""
    classes = {}
    for line in pathlib.Path(path).read_text(encoding="utf-8").splitlines():
        parts = line.split()
        if len(parts) >= 4 and parts[0] in ("PFX", "SFX") \
                and parts[2] in ("Y", "N") and parts[3].isdigit():
            classes[(parts[0], parts[1])] = (parts[2] == "Y", [])
        elif len(parts) >= 5 and parts[0] in ("PFX", "SFX"):
            kind, flag, strip, add, cond = parts[:5]
            if (kind, flag) in classes:
                classes[(kind, flag)][1].append((strip, add.split("/")[0], cond))
    return classes


def condition_ok(cond, word, kind):
    if cond == ".":
        return True
    pattern, i = "", 0
    while i < len(cond):
        c = cond[i]
        if c == "[":
            j = cond.index("]", i)
            pattern += cond[i:j + 1]
            i = j + 1
        elif c == ".":
            pattern += "."
            i += 1
        else:
            pattern += re.escape(c)
            i += 1
    if kind == "SFX":
        return re.search(pattern + "$", word) is not None
    return re.match(pattern, word) is not None


def read_dic(path):
    lines = pathlib.Path(path).read_text(encoding="utf-8").splitlines()
    entries = []
    for line in lines[1:]:  # first line is the entry count
        if "/" in line:
            base, flags = line.split("/", 1)
            entries.append((base.strip(), flags.strip()))
        elif line.strip():
            entries.append((line.strip(), ""))
    return entries


def russian_words(dic_path):
    words = set()
    for base, _flags in read_dic(dic_path):
        word = clean(base, RU_ALPHABET)
        if word:
            words.add(word)
    return words


def english_words(dic_path, aff_path):
    classes = parse_aff(aff_path)
    words = set()
    for base, flags in read_dic(dic_path):
        forms = {base}
        for flag in flags:
            for kind in ("PFX", "SFX"):
                if (kind, flag) not in classes:
                    continue
                _cross, rules = classes[(kind, flag)]
                for strip, add, cond in rules:
                    if not condition_ok(cond, base, kind):
                        continue
                    if kind == "SFX":
                        if strip != "0" and not base.endswith(strip):
                            continue
                        stem = base[:-len(strip)] if strip != "0" else base
                        forms.add(stem + ("" if add == "0" else add))
                    else:
                        if strip != "0" and not base.startswith(strip):
                            continue
                        stem = base[len(strip):] if strip != "0" else base
                        forms.add(("" if add == "0" else add) + stem)
        for form in forms:
            word = clean(form, EN_ALPHABET)
            if word:
                words.add(word)
    return words


def front_code(words):
    """Sorted words as (prefix byte length, suffix byte length, suffix)."""
    out = bytearray()
    prev = ""
    for word in sorted(words):
        prefix = 0
        while prefix < min(len(prev), len(word)) and prev[prefix] == word[prefix]:
            prefix += 1
        prefix_bytes = len(word[:prefix].encode("utf-8"))
        suffix = word[prefix:].encode("utf-8")
        out.append(prefix_bytes)
        out.append(len(suffix))
        out += suffix
        prev = word
    return bytes(out)


def main(argv):
    if len(argv) < 5:
        print(__doc__)
        return 2
    ru_dic, _ru_aff, en_dic, en_aff = argv[1:5]
    output = argv[5] if len(argv) > 5 else "Assets/layout-words.gz"

    ru = russian_words(ru_dic)
    en = english_words(en_dic, en_aff)

    payload = b"LGWD1" + struct.pack("<ii", len(ru), len(en)) \
        + front_code(ru) + front_code(en)
    compressed = gzip.compress(payload, compresslevel=9, mtime=0)
    pathlib.Path(output).write_bytes(compressed)
    print(f"ru={len(ru)} en={len(en)} total={len(ru) + len(en)} "
          f"raw={len(payload)} gz={len(compressed)} -> {output}")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
