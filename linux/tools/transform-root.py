#!/usr/bin/env python3
"""Механические замены WPF→Avalonia в корневых MainWindow.*.cs (порт Lagoon на Linux).
Запускать из Lagoon.Linux/. Идемпотентно насколько возможно."""
import glob, re, sys

subs = [
    # Visibility -> IsVisible
    (r'\.Visibility\s*=\s*Visibility\.Visible\b', '.IsVisible = true'),
    (r'\.Visibility\s*=\s*Visibility\.(Collapsed|Hidden)\b', '.IsVisible = false'),
    (r'\.Visibility\s*==\s*Visibility\.Visible\b', '.IsVisible'),
    (r'\.Visibility\s*!=\s*Visibility\.Visible\b', '!.IsVisible'),
    (r'\.Visibility\s*==\s*Visibility\.Collapsed\b', '!.IsVisible'),
    (r'\.Visibility\s*!=\s*Visibility\.Collapsed\b', '.IsVisible'),
    # ActualWidth/Height -> Bounds
    (r'\.ActualWidth\b', '.Bounds.Width'),
    (r'\.ActualHeight\b', '.Bounds.Height'),
    (r'\bActualWidth\b', 'Bounds.Width'),
    (r'\bActualHeight\b', 'Bounds.Height'),
    (r'\.RenderSize\b', '.Bounds.Size'),
    # enum renames
    (r'FillRule\.Nonzero\b', 'FillRule.NonZero'),
    (r'SweepDirection\.Counterclockwise\b', 'SweepDirection.CounterClockwise'),
    # mouse capture / positions
]

for path in sorted(glob.glob('*.cs')):
    if path in ('Program.cs',):
        continue
    src = open(path, encoding='utf-8').read()
    out = src
    for pat, rep in subs:
        out = re.sub(pat, rep, out)
    if out != src:
        open(path, 'w', encoding='utf-8').write(out)
        print('patched', path)
print('done')
