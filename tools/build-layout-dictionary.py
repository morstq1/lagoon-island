#!/usr/bin/env python3
"""Build Assets/layout-words.gz — the built-in Russian/English word lists
used by the automatic layout switcher (Services/LayoutSwitcher.cs).

Sources (Hunspell dictionaries, see THIRD-PARTY-NOTICES.md):
  * Russian: wooorm/dictionaries `dictionaries/ru` (BSD-3-Clause).
    The .dic lists ~146k entries (many already inflected); they are kept
    as-is and expanded through the .aff suffix rules (the Russian affix
    file has no prefixes). Full expansion is ~1.44M forms; only expanded
    forms of at most 11 letters are kept (~899k Russian forms in total).
    Longer forms are dropped on purpose: the plausibility check in
    LayoutSwitcher already converts 99.6% of mistyped long forms and
    false-converts only 0.016% of correctly typed ones (measured over
    all 537k dropped forms), so carrying them would mostly cost memory
    (the packed list stays in RAM: ~5.1 MB instead of ~7.8 MB).
  * English: wooorm/dictionaries `dictionaries/en` ((MIT AND BSD), SCOWL).
    ~50k bases are expanded through the .aff prefix/suffix rules,
    including prefix+suffix cross-products where both rules allow it,
    giving ~88k forms.

Words are lowercased, filtered to plain letters of the language
(2..24 chars; Russian affix forms additionally at most 11, see above),
sorted, front-coded (shared prefix length + suffix) and gzipped.
LayoutSwitcher decompresses the resource once, lazily, on a background
thread at Start().

Usage:
  build-layout-dictionary.py RU.dic RU.aff EN.dic EN.aff [output.gz]
"""

import gzip
import pathlib
import re
import struct
import sys

RU_ALPHABET = "абвгдеёжзийклмнопрстуфхцчшщъыьэюя"
EN_ALPHABET = "abcdefghijklmnopqrstuvwxyz"
# Longest Russian affix form kept; dictionary bases are kept at any length.
RU_EXPANDED_MAX_LEN = 11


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


_condition_cache = {}


def condition_ok(cond, word, kind):
    if cond == ".":
        return True
    key = (cond, kind)
    pattern = _condition_cache.get(key)
    if pattern is None:
        text, i = "", 0
        while i < len(cond):
            c = cond[i]
            if c == "[":
                j = cond.index("]", i)
                text += cond[i:j + 1]
                i = j + 1
            elif c == ".":
                text += "."
                i += 1
            else:
                text += re.escape(c)
                i += 1
        pattern = re.compile(text + "$" if kind == "SFX" else text)
        _condition_cache[key] = pattern
    if kind == "SFX":
        return pattern.search(word) is not None
    return pattern.match(word) is not None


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


def expand_words(dic_path, aff_path, alphabet, expanded_max_len=None):
    """Dictionary bases plus their affix forms.

    A base is always kept (subject to clean()); an affix form is kept
    only when it is at most expanded_max_len letters, if that is set.
    Prefix+suffix combinations are generated where both rules carry
    the cross-product flag.
    """
    classes = parse_aff(aff_path)
    words = set()
    for base, flags in read_dic(dic_path):
        word = clean(base, alphabet)
        if word:
            words.add(word)
        prefixes = []  # (add, stem, cross_product)
        suffixes = []  # (stem, add, cross_product)
        for flag in flags:
            for kind in ("PFX", "SFX"):
                if (kind, flag) not in classes:
                    continue
                cross, rules = classes[(kind, flag)]
                for strip, add, cond in rules:
                    if not condition_ok(cond, base, kind):
                        continue
                    add = "" if add == "0" else add
                    if kind == "SFX":
                        if strip != "0" and not base.endswith(strip):
                            continue
                        stem = base[:-len(strip)] if strip != "0" else base
                        suffixes.append((stem, add, cross))
                    else:
                        if strip != "0" and not base.startswith(strip):
                            continue
                        stem = base[len(strip):] if strip != "0" else base
                        prefixes.append((add, stem, cross))
        forms = [add + stem for add, stem, _ in prefixes]
        forms += [stem + add for stem, add, _ in suffixes]
        # cross-product: the suffix stem still carries whatever the
        # prefix rule stripped from the front of the base — drop it
        forms += [p_add + s_stem[len(base) - len(p_stem):] + s_add
                  for p_add, p_stem, p_cross in prefixes if p_cross
                  for s_stem, s_add, s_cross in suffixes if s_cross
                  if len(s_stem) >= len(base) - len(p_stem)]
        for form in forms:
            word = clean(form, alphabet)
            if word and (expanded_max_len is None
                         or len(word) <= expanded_max_len):
                words.add(word)
    return words


def russian_words(dic_path, aff_path):
    return expand_words(dic_path, aff_path, RU_ALPHABET,
                        expanded_max_len=RU_EXPANDED_MAX_LEN)


def english_words(dic_path, aff_path):
    return expand_words(dic_path, aff_path, EN_ALPHABET)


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
    ru_dic, ru_aff, en_dic, en_aff = argv[1:5]
    output = argv[5] if len(argv) > 5 else "Assets/layout-words.gz"

    ru = russian_words(ru_dic, ru_aff)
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
