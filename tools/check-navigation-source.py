#!/usr/bin/env python3
"""Structural regression checks for the 3.0.0 shell. Does not compile or render WPF.

Shell contract (also the Linux mirror proportions): ExpandedView margin 10,6,10,8;
header row 42; tab row 44 right under the header inside the panel; 13 tabs + the
Settings gear in one equal row, 34x34 with 1+1 margins (36 pitch), rubber
selection (PillRadius 10), strip border radius 13 padding 4,2; page below with
top margin 6. No bottom dock, no burger, no second strip.
"""
from pathlib import Path
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
X = '{http://schemas.microsoft.com/winfx/2006/xaml}'
W = '{http://schemas.microsoft.com/winfx/2006/xaml/presentation}'
V = '{clr-namespace:Lagoon.Views}'
EXPECTED = ['TabHome', 'TabMusic', 'TabWeather', 'TabChat', 'TabTimer', 'TabClip', 'TabFiles',
            'TabNotes', 'TabPasswords', 'TabCalendar', 'TabSystem', 'TabSmartHome', 'TabWidgets',
            'TabSettings']


def named(root, name):
    return next(e for e in root.iter() if e.get(X + 'Name') == name)


def main():
    for path in ROOT.rglob('*.xaml'):
        if 'obj' in path.parts or 'bin' in path.parts:
            continue
        ET.parse(path)
    window = ET.parse(ROOT / 'MainWindow.xaml').getroot()

    expanded = named(window, 'ExpandedView')
    assert expanded.get('Margin') == '10,6,10,8'
    rows = [r.get('Height') for r in expanded.find(W + 'Grid.RowDefinitions')]
    assert rows == ['42', '44', 'Auto'], rows

    tab_area = named(window, 'TabArea')
    assert tab_area.attrib.get('Grid.Row') == '1'
    border = tab_area.find(W + 'Border')
    assert border.get('CornerRadius') == '13' and border.get('Padding') == '4,2'

    strip = named(window, 'TabStrip')
    assert strip.tag == V + 'RubberStack' and strip.get('Orientation') == 'Horizontal'
    assert strip.get('HorizontalAlignment') == 'Center' and strip.get('Rim') == 'True'
    assert strip.get('PillRadius') == '10'
    tabs = list(strip)
    assert [t.get(X + 'Name') for t in tabs] == EXPECTED, [t.get(X + 'Name') for t in tabs]
    for tab in tabs:
        assert tab.tag == W + 'RadioButton'
        assert tab.get('Style') == '{StaticResource TabButton}'
        assert tab.get('Checked') == 'Tab_Checked' and tab.get('GroupName') == 'Tabs'
        assert tab.get('ToolTip') == tab.get('Content') and tab.get('Visibility') is None
    assert len({tab.get('Tag') for tab in tabs}) == 14

    pages = named(window, 'PagesScroll')
    assert pages.attrib.get('Grid.Row') == '2' and pages.get('Margin') == '0,6,0,0'

    names = {e.get(X + 'Name') for e in window.iter()}
    assert not names.intersection({'PageTitle', 'PageDots', 'DotsRow', 'SectionPicker', 'MoreTabsButton',
                                   'MenuButton', 'HideHeaderButton', 'TabStripShift', 'IconsHover', 'IconsAlways'})

    app = ET.parse(ROOT / 'App.xaml').getroot()
    style = next(e for e in app.iter(W + 'Style') if e.get(X + 'Key') == 'TabButton')
    setters = {e.get('Property'): e.get('Value') for e in style.findall(W + 'Setter')}
    assert (setters['Width'], setters['Height'], setters['Margin']) == ('34', '34', '1,0,1,0'), setters
    icon = next(style.iter(V + 'VectorIcon'))
    assert icon.get('Foreground') == '{TemplateBinding Foreground}'
    vector_style = next(e for e in app.iter(W + 'Style') if e.get('TargetType') == 'v:VectorIcon')
    path = next(vector_style.iter(W + 'Path'))
    assert 'VectorGeometry' in path.get('Data', '') and path.get('StrokeThickness') == '1.7'
    code = (ROOT / 'Views/VectorIcon.cs').read_text(encoding='utf-8-sig')
    assert all(f'\\u{ord(tab.get("Tag")):04X}' in code for tab in tabs)

    all_main = '\n'.join(p.read_text(encoding='utf-8-sig') for p in ROOT.glob('MainWindow*.cs'))
    assert 'ApplyStripCompaction(' not in all_main and 'ShowTabIcons(' not in all_main
    customize = (ROOT / 'MainWindow.Customize.cs').read_text(encoding='utf-8-sig')
    assert 'TabStrip.Children.Remove(TabSettings)' in customize
    assert 'TabStrip.Children.Add(TabSettings)' in customize
    assert 'const double chrome = 6 + 42 + 44 + 6 + 8;' in all_main
    assert '_mode == Mode.Expanded || ExpandedView.Visibility == Visibility.Visible' in \
        (ROOT / 'MainWindow.Atmosphere.cs').read_text(encoding='utf-8-sig')
    assert 'if (Compact && !SuppressGarland && gx1 - gx0 > 60)' in \
        (ROOT / 'Views/SeasonView.cs').read_text(encoding='utf-8-sig')
    print('PASS: 3.0.0 shell — header 42, tab row 44 under it, 13 tabs + gear 34x34 one row, '
          'rubber selection, page below, no dock/burger/second strip')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
