# Third-party notices

Lagoon itself is MIT-licensed (see `LICENSE`). The built-in word lists used
by the automatic layout switcher (`Assets/layout-words.gz`, embedded in the
assembly) are derived from the Hunspell dictionaries below. The derivation
is a modified version of the original data: words were lowercased, filtered
to plain letters of the language (2–24 characters), both the Russian and
the English bases were expanded through the affix rules (Russian affix
forms longer than 11 letters were dropped; English prefix+suffix
cross-products are included), and the result was sorted, front-coded
and gzipped (see `tools/build-layout-dictionary.py`). The shipped lists
hold 899,063 Russian and 87,950 English forms.

## Russian dictionary

Source: `dictionary-ru` from
[wooorm/dictionaries](https://github.com/wooorm/dictionaries/tree/main/dictionaries/ru),
generated from [LibreOffice/dictionaries](https://github.com/LibreOffice/dictionaries).
Dictionary and affix file license: **BSD-3-Clause**.

Modifications to the original dictionary:

- 2012-08-24: Laszlo Nemeth (nemeth at numbertext org)
  - ru_RU.aff: add TRY line for better suggestions
    (fix fdo#35001, reported by sasha.libreoffice at gmail)

Copyright (c) 1997-2008 Alexander I. Lebedev. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice,
   this list of conditions and the following disclaimer.
2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.
3. Modified versions must be clearly marked as such.
4. The name of Alexander I. Lebedev may not be used to endorse or promote
   products derived from this software without specific prior written
   permission.

THIS SOFTWARE IS PROVIDED BY THE COPYRIGHT HOLDERS AND CONTRIBUTORS "AS IS"
AND ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE
ARE DISCLAIMED. IN NO EVENT SHALL THE COPYRIGHT OWNER OR CONTRIBUTORS BE
LIABLE FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR
CONSEQUENTIAL DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF
SUBSTITUTE GOODS OR SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS
INTERRUPTION) HOWEVER CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN
CONTRACT, STRICT LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE)
ARISING IN ANY WAY OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE
POSSIBILITY OF SUCH DAMAGE.

## English dictionary

Source: `dictionary-en` from
[wooorm/dictionaries](https://github.com/wooorm/dictionaries/tree/main/dictionaries/en),
generated from [wordlist.aspell.net](https://wordlist.aspell.net)
(en_US Hunspell dictionary derived from SCOWL, version 2020.12.07).
Dictionary and affix file license: **(MIT AND BSD)**.

The English dictionaries come directly from SCOWL and are under the same
copyright as SCOWL. The affix file is a heavily modified version of the
original english.aff file released as part of Geoff Kuenning's Ispell and
is covered by his BSD license. Part of SCOWL is also based on Ispell.

Copyright 2000-2018 Kevin Atkinson. All rights reserved.

Permission to use, copy, modify, distribute and sell these word lists, the
associated scripts, the output created from the scripts, and its
documentation for any purpose is hereby granted without fee, provided that
the above copyright notice appears in all copies and that both that
copyright notice and this permission notice appear in supporting
documentation. Kevin Atkinson makes no representations about the suitability
of this array for any purpose. It is provided "as is" without express or
implied warranty.

Alan Beale also deserves special credit as he has, in addition to providing
the 12Dicts package and being a major contributor to the ENABLE word list,
given a huge amount of feedback and created a number of special lists.

The VarCon package was used to create the American, British, Canadian, and
Australian word lists. It is under the following copyright:

Permission to use, copy, modify, distribute and sell this array, the
associated software, and its documentation for any purpose is hereby
granted without fee, provided that the above copyright notice appears in
all copies and that both that copyright notice and this permission notice
appear in supporting documentation. Kevin Atkinson makes no
representations about the suitability of this array for any purpose. It is
provided "as is" without express or implied warranty.

Permission to use, copy, modify, distribute and sell this array, the
associated software, and its documentation for any purpose is hereby
granted without fee, provided that the above copyright notice appears in
all copies and that both that copyright notice and this permission notice
appear in supporting documentation. Benjamin Titze makes no
representations about the suitability of this array for any purpose. It is
provided "as is" without express or implied warranty.

Since the original word lists come from the Ispell distribution:

Copyright 1993, Geoff Kuenning, Granada Hills, CA. All rights reserved.

Redistribution and use in source and binary forms, with or without
modification, are permitted provided that the following conditions are met:

1. Redistributions of source code must retain the above copyright notice,
   this list of conditions and the following disclaimer.
2. Redistributions in binary form must reproduce the above copyright notice,
   this list of conditions and the following disclaimer in the documentation
   and/or other materials provided with the distribution.
3. All modifications to the source code must be clearly marked as such.
   Binary redistributions based on modified source code must be clearly
   marked as modified versions in the documentation and/or other materials
   provided with the distribution.
4. (Clause 4 removed with permission from Geoff Kuenning.)
5. The name of Geoff Kuenning may not be used to endorse or promote products
   derived from this software without specific prior written permission.

THIS SOFTWARE IS PROVIDED BY GEOFF KUENNING AND CONTRIBUTORS ``AS IS'' AND
ANY EXPRESS OR IMPLIED WARRANTIES, INCLUDING, BUT NOT LIMITED TO, THE
IMPLIED WARRANTIES OF MERCHANTABILITY AND FITNESS FOR A PARTICULAR PURPOSE
ARE DISCLAIMED. IN NO EVENT SHALL GEOFF KUENNING OR CONTRIBUTORS BE LIABLE
FOR ANY DIRECT, INDIRECT, INCIDENTAL, SPECIAL, EXEMPLARY, OR CONSEQUENTIAL
DAMAGES (INCLUDING, BUT NOT LIMITED TO, PROCUREMENT OF SUBSTITUTE GOODS OR
SERVICES; LOSS OF USE, DATA, OR PROFITS; OR BUSINESS INTERRUPTION) HOWEVER
CAUSED AND ON ANY THEORY OF LIABILITY, WHETHER IN CONTRACT, STRICT
LIABILITY, OR TORT (INCLUDING NEGLIGENCE OR OTHERWISE) ARISING IN ANY WAY
OUT OF THE USE OF THIS SOFTWARE, EVEN IF ADVISED OF THE POSSIBILITY OF SUCH
DAMAGE.

## Tools downloaded on first use (not shipped with Lagoon)

These programs are not part of Lagoon and are not redistributed with it. On first use Lagoon
downloads them from their official sources, verifies the published SHA-256 hash, and runs them
as separate processes:

- **yt-dlp** (Unlicense) — downloading a video or its audio by link. https://github.com/yt-dlp/yt-dlp
- **scrcpy** (Apache License 2.0, Copyright Genymobile) — mirroring an Android phone screen.
  https://github.com/Genymobile/scrcpy
- **ffmpeg** (LGPL/GPL depending on build; the gyan.dev essentials build) — audio conversion.
  https://www.gyan.dev/ffmpeg/builds/ · https://ffmpeg.org

## ZXing.Net

QR code generation and decoding use ZXing.Net (Apache License 2.0).
https://github.com/micjahn/ZXing.Net
