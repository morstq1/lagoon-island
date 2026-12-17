"""Static source guard. Does not replace a Windows runtime privacy test."""
from pathlib import Path
import re
root = Path(__file__).resolve().parents[1]
checks = {
    r'\bGetDefaultAudioEndpoint\s*\(\s*DataFlow\.Capture': {'Services/AudioService.cs': 2},
    r'\bEnumerateAudioEndPoints\s*\(\s*DataFlow\.Capture': {},
    r'\bWithLoopbackCapture\s*\(': {},
    r'\bGetSystemAudioCaptureDevices\s*\(': {'Services/ScreenRecording.cs': 1},
    r'\bnew\s+WaveIn\b': {'Services/GeminiLiveVoice.cs': 1, 'Services/AudD.cs': 1},
}
for pattern, expected in checks.items():
    observed = {}
    for path in root.rglob('*.cs'):
        if any(part in ('bin','obj','publish','tests') for part in path.relative_to(root).parts):
            continue
        n = len(re.findall(pattern, path.read_text(encoding='utf-8-sig')))
        if n:
            observed[path.relative_to(root).as_posix()] = n
    assert observed == expected, (pattern, observed, expected)
    print(pattern, observed)
settings = (root/'Services/Settings.cs').read_text(encoding='utf-8-sig')
for property_name in ('DetectDiscordCall','RecordMicrophone'):
    assert f'public bool {property_name} {{ get; set; }}' in settings
assert 'RequestMicMutedRefresh(' not in ''.join(p.read_text(encoding='utf-8-sig') for p in root.glob('MainWindow*.cs'))
print('Static capture API inventory: PASS (not runtime evidence)')
