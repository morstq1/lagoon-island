#!/usr/bin/env python3
"""Structural regression checks for the dock. Does not compile or render WPF."""
from pathlib import Path
import re
import sys
import xml.etree.ElementTree as ET
import zipfile

ROOT = Path(__file__).resolve().parents[1]
X = '{http://schemas.microsoft.com/winfx/2006/xaml}'
W = '{http://schemas.microsoft.com/winfx/2006/xaml/presentation}'
V = '{clr-namespace:Lagoon.Views}'
EXPECTED = ['TabHome','TabMusic','TabWeather','TabChat','TabTimer','TabClip','TabFiles',
            'TabNotes','TabPasswords','TabCalendar','TabSystem','TabSmartHome','TabWidgets','TabMail']

def named(root, name):
    return next(e for e in root.iter() if e.get(X+'Name') == name)

def main():
    for path in ROOT.rglob('*.xaml'):
        ET.parse(path)
    window = ET.parse(ROOT/'MainWindow.xaml').getroot()
    strip = named(window, 'TabStrip')
    assert strip.tag == V+'RubberStack' and strip.get('Orientation') == 'Horizontal'
    assert strip.get('HorizontalAlignment') == 'Center' and strip.get('Rim') == 'True'
    tabs = list(strip)
    assert [t.get(X+'Name') for t in tabs] == EXPECTED
    settings = named(window, 'TabSettings')
    assert settings not in tabs
    for tab in tabs + [settings]:
        assert tab.tag == W+'RadioButton'
        assert tab.get('Style') == '{StaticResource TabButton}'
        assert tab.get('Checked') == 'Tab_Checked' and tab.get('GroupName') == 'Tabs'
        assert tab.get('ToolTip') == tab.get('Content') and tab.get('Visibility') is None
    assert len({tab.get('Tag') for tab in tabs + [settings]}) == 15
    names = {e.get(X+'Name') for e in window.iter()}
    assert not names.intersection({'PageTitle','PageDots','DotsRow','SectionPicker','MoreTabsButton',
                                  'MenuButton','HideHeaderButton','TabStripShift','IconsHover','IconsAlways'})
    app = ET.parse(ROOT/'App.xaml').getroot()
    style = next(e for e in app.iter(W+'Style') if e.get(X+'Key') == 'TabButton')
    setters = {e.get('Property'): e.get('Value') for e in style.findall(W+'Setter')}
    assert (setters['Width'], setters['Height'], setters['Margin']) == ('29','30','1,0,1,0')
    icon = next(style.iter(V+'VectorIcon'))
    assert icon.get('FontSize') == '18' and icon.get('Foreground') == '{TemplateBinding Foreground}'
    vector_style = next(e for e in app.iter(W+'Style') if e.get('TargetType') == 'v:VectorIcon')
    path = next(vector_style.iter(W+'Path'))
    assert 'VectorGeometry' in path.get('Data','') and path.get('StrokeThickness') == '1.7'
    code = (ROOT/'Views/VectorIcon.cs').read_text(encoding='utf-8-sig')
    assert all(f'\\u{ord(tab.get("Tag")):04X}' in code for tab in tabs+[settings])
    all_main = '\n'.join(p.read_text(encoding='utf-8-sig') for p in ROOT.glob('MainWindow*.cs'))
    assert 'ApplyStripCompaction(' not in all_main and 'ShowTabIcons(' not in all_main
    assert '_mode == Mode.Expanded || ExpandedView.Visibility == Visibility.Visible' in (ROOT/'MainWindow.Atmosphere.cs').read_text()
    assert 'if (Compact && !SuppressGarland && gx1 - gx0 > 60)' in (ROOT/'Views/SeasonView.cs').read_text()
    assert 'const double chrome = 6 + 30 + 30 + 6 + 8;' in all_main
    print('PASS: 14 page buttons + settings gear; same tab IDs, dimensions, gap, vector path template, no dots/overflow, both expanded garlands suppressed')
    if len(sys.argv)>1:
        with zipfile.ZipFile(sys.argv[1]) as before:
            orig = {i.filename for i in before.infolist() if not i.is_dir()}
            modified = sorted(n for n in orig if (ROOT/n).is_file() and (ROOT/n).read_bytes() != before.read(n))
            missing = sorted(n for n in orig if not (ROOT/n).is_file() and '__pycache__' not in Path(n).parts)
            assert not missing, missing
            allowed = {'App.xaml','MainWindow.xaml','MainWindow.xaml.cs','MainWindow.Customize.cs','MainWindow.Glass.cs',
                       'MainWindow.Position.cs','MainWindow.Essentials.cs','MainWindow.Atmosphere.cs','Views/RubberStack.cs',
                       'Views/SeasonView.cs','Lagoon.csproj','installer/Lagoon.iss','Build-Lagoon-PC.ps1',
                       'Services/WeatherService.cs','CHANGELOG.md'}
            assert set(modified) == allowed, modified
            print(f'PASS: original source preservation; only {len(modified)} whitelisted originals changed; all other source files identical')
            for n in modified: print('  '+n)
    return 0

if __name__ == '__main__':
    raise SystemExit(main())
