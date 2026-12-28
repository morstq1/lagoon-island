#!/usr/bin/env python3
"""
WPF XAML -> Avalonia AXAML converter for Lagoon (Windows island -> Linux).

Converts exactly three files, keeping the originals untouched:
  Lagoon.Linux/App.xaml                    -> Lagoon.Linux/App.axaml
  Lagoon.Linux/MainWindow.xaml             -> Lagoon.Linux/MainWindow.axaml
  Lagoon.Linux/Views/ScreenshotEditor.xaml -> Lagoon.Linux/Views/ScreenshotEditor.axaml

Strategy: maximally literal text transformation (order, sizes, margins,
colours, fonts, x:Name, handler names are preserved verbatim) plus a
structural transform only where WPF constructs do not exist in Avalonia:

  * WPF <Style x:Key TargetType> with a Template (or BasedOn such a style)
    -> Avalonia <ControlTheme x:Key TargetType BasedOn> in
    Application.Resources; usage Style="{StaticResource X}" ->
    Theme="{StaticResource X}".  Implicit WPF styles -> ControlTheme keyed
    by {x:Type T}.  Plain non-templated styles (Tile/Caption/Body/Muted)
    -> Avalonia <Style Selector="Border.Tile"> etc. in Application.Styles;
    usage -> Classes="Tile".
  * ControlTemplate.Triggers (Trigger + BeginStoryboard/DoubleAnimation)
    -> nested Avalonia styles with pseudoclass selectors
    (^:pointerover /template/ Border#Hover ...) setting the animation's
    final value, plus Transitions (DoubleTransition /
    TransformOperationsTransition) on the animated element carrying the
    original duration/easing.  Avalonia transitions are symmetric, so the
    enter/exit durations of WPF cannot both be kept: the enter duration is
    used, except springy releases (exit easing = Bounce), where the exit
    duration/easing wins so the release keeps its bounce.  One transition
    per property per element, so hover+press on the same element share the
    longest of their durations.
  * RenderTransform Scale/Rotate/TranslateTransform objects inside
    templates that triggers animate -> RenderTransform="scale(..)" etc.
    (TransformOperations), so transitions can interpolate them.  The
    transform's x:Name moves onto the host element when the host is
    unnamed (S); when the host already has a name (Chip/Knob/T/Menu/
    Chevron) the transform name is dropped - template-internal names are
    not reachable from code-behind in WPF either.
  * PasswordBox (absent in Avalonia) -> TextBox PasswordChar="●",
    PasswordChanged -> TextChanged.
  * InkCanvas (absent) -> Canvas (drawing must be reimplemented in code).
  * LayoutTransform -> LayoutTransformControl wrapper.
  * TextBox template part ScrollViewer PART_ContentHost ->
    TextPresenter PART_TextPresenter (Avalonia's required part name).
  * Track.DecreaseRepeatButton/IncreaseRepeatButton ->
    Track.DecreaseButton/IncreaseButton, WPF Slider.* commands dropped.
  * CubicEase/BackEase resources -> CubicEaseOut/BackEaseOut
    (BackEase Amplitude has no Avalonia equivalent and is dropped).
  * BitmapCache/CacheMode, OverridesDefaultStyle, HasDropShadow,
    IsMoveToPointEnabled, TextOptions.TextFormattingMode, ShutdownMode,
    BlurEffect KernelType/RenderingBias: dropped (no Avalonia equivalent).
  * x:Name on transform/effect objects in windows (Avalonia names only
    StyledElements): moved onto the host element when it is unnamed
    (WindArrow, HumidityScale, CpuBar/GpuBar/RamBar), otherwise dropped
    (IslandScale/Skew/Shift, EyesScale/Shift, TabStripShift,
    LyricCurShift, IslandShadow) - reach them via Host.RenderTransform.
  * ComboBox template gains an empty PART_Popup (Avalonia template
    contract) while the list still unfolds inline in Border#Menu.
  * Slider Track gains Orientation="Horizontal" + Minimum/Maximum/Value
    TemplateBindings (Avalonia Track defaults to Vertical, unbound).

Everything else is a same-name attribute/event rename, see COMMON below.
Run:  python3 tools/convert-xaml.py [root]   (root defaults to Lagoon.Linux
next to this script's parent directory).
"""
import math
import re
import sys
from pathlib import Path

# --------------------------------------------------------------------------
# small helpers
# --------------------------------------------------------------------------

def attrs_of(tag_text):
    """Parse attributes of an opening-tag string into an ordered dict."""
    out = {}
    for m in re.finditer(r'([\w.:]+)="([^"]*)"', tag_text):
        out[m.group(1)] = m.group(2)
    return out


def find_block(text, start, tag):
    """Return (end_index, inner_text) for <tag ...>...</tag> starting at
    `start` (index of '<tag'), honouring nesting of the same tag and
    self-closing forms.  end_index is just past the closing tag."""
    depth = 0
    i = start
    pat = re.compile(r'<(/?)' + re.escape(tag) + r'(?=[\s/>])')
    while True:
        m = pat.search(text, i)
        if not m:
            raise ValueError(f'unclosed <{tag}> at {start}')
        # find end of this tag, respecting quotes
        j = m.end()
        in_q = False
        while j < len(text):
            c = text[j]
            if c == '"':
                in_q = not in_q
            elif c == '>' and not in_q:
                break
            j += 1
        tag_src = text[m.start():j + 1]
        if m.group(1) == '/':
            depth -= 1
            if depth == 0:
                inner_start = text.index('>', start) + 1
                return j + 1, text[inner_start:m.start()]
        elif tag_src.rstrip().endswith('/>'):
            if depth == 0:
                return j + 1, ''
        else:
            depth += 1
        i = j + 1


FONT_CHAINS = [
    ('Segoe UI Variable Text, Segoe UI',
     'Segoe UI Variable Text, Segoe UI, Inter, DejaVu Sans, sans-serif'),
    ('Segoe UI Variable Display, Segoe UI',
     'Segoe UI Variable Display, Segoe UI, Inter, DejaVu Sans, sans-serif'),
    ('Segoe Fluent Icons, Segoe MDL2 Assets',
     'Segoe Fluent Icons, Segoe MDL2 Assets, DejaVu Sans, sans-serif'),
    ('Segoe UI Symbol',
     'Segoe UI Symbol, Noto Sans Symbols 2, DejaVu Sans, sans-serif'),
    ('Cascadia Mono, Consolas',
     'Cascadia Mono, Consolas, DejaVu Sans Mono, monospace'),
]

EVENT_RENAMES = [
    ('PreviewMouseLeftButtonDown', 'PointerPressed'),
    ('PreviewMouseLeftButtonUp', 'PointerReleased'),
    ('PreviewMouseMove', 'PointerMoved'),
    ('PreviewMouseWheel', 'PointerWheelChanged'),
    ('MouseLeftButtonDown', 'PointerPressed'),
    ('MouseLeftButtonUp', 'PointerReleased'),
    ('MouseEnter', 'PointerEntered'),
    ('MouseLeave', 'PointerExited'),
    ('MouseMove', 'PointerMoved'),
    ('MouseWheel', 'PointerWheelChanged'),
    ('PreviewKeyDown', 'KeyDown'),
    ('PasswordChanged', 'TextChanged'),
]

# Styles that become Avalonia class styles (no template, non-templated host)
CLASS_STYLES = {'Tile': 'Border', 'Caption': 'TextBlock',
                'Body': 'TextBlock', 'Muted': 'TextBlock'}


def shadow_offsets(depth, direction):
    """WPF ShadowDepth/Direction -> Avalonia OffsetX/OffsetY."""
    rad = math.radians(direction)
    x = depth * math.cos(rad)
    y = -depth * math.sin(rad)
    fmt = lambda v: ('%.2f' % v).rstrip('0').rstrip('.') if abs(v) > 1e-9 else '0'
    return fmt(x), fmt(y)


def convert_common(text):
    """Literal renames shared by all three files.  Order matters."""
    # namespaces
    text = text.replace('xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"',
                        'xmlns="https://github.com/avaloniaui"')
    # fonts: keep Segoe first, add Linux fallbacks
    for old, new in FONT_CHAINS:
        text = text.replace(f'"{old}"', f'"{new}"')
        text = text.replace(f'>{old}<', f'>{new}<')
    # window chrome
    text = re.sub(r'WindowStyle="None"', 'SystemDecorations="None"', text)
    text = re.sub(r'AllowsTransparency="True"', 'TransparencyLevelHint="Transparent"', text)
    text = re.sub(r'ResizeMode="NoResize"', 'CanResize="False"', text)
    text = re.sub(r'ResizeMode="CanResize"', 'CanResize="True"', text)
    text = text.replace(' TextOptions.TextFormattingMode="Display"', '')
    # visibility (literal + binding)
    text = text.replace('Visibility="Collapsed"', 'IsVisible="False"')
    text = text.replace('Visibility="Visible"', 'IsVisible="True"')
    text = re.sub(r'Visibility="\{Binding Visibility, ElementName=(\w+)\}"',
                  r'IsVisible="{Binding #\1.IsVisible}"', text)
    text = re.sub(r'Opacity="\{Binding Opacity, ElementName=(\w+)\}"',
                  r'Opacity="{Binding #\1.Opacity}"', text)
    # events (handler names untouched)
    for old, new in EVENT_RENAMES:
        text = re.sub(r'\b' + old + r'="', new + '="', text)
    # drag & drop attached events
    text = re.sub(r'\bAllowDrop="', 'DragDrop.AllowDrop="', text)
    for ev in ('DragEnter', 'DragLeave', 'DragOver', 'Drop'):
        text = re.sub(r'(?<![\w.])' + ev + r'="', 'DragDrop.' + ev + '="', text)
    # tooltip attached property
    text = re.sub(r'(?<![\w.])ToolTip="', 'ToolTip.Tip="', text)
    # style usage: class styles -> Classes, theme styles -> Theme
    def style_usage(m):
        key = m.group(1)
        if key in CLASS_STYLES:
            return f'Classes="{key}"'
        return f'Theme="{{StaticResource {key}}}"'
    text = re.sub(r'Style="\{StaticResource (\w+)\}"', style_usage, text)
    # shapes
    text = re.sub(r'StrokeStartLineCap="(\w+)" StrokeEndLineCap="\w+"',
                  r'StrokeLineCap="\1"', text)
    text = text.replace('StrokeLineJoin=', 'StrokeJoin=')
    # Avalonia dash arrays are comma-separated, WPF allows spaces
    text = re.sub(r'StrokeDashArray="([\d. ]+)"',
                  lambda m: 'StrokeDashArray="' +
                            ','.join(m.group(1).split()) + '"', text)
    text = text.replace('Panel.ZIndex=', 'ZIndex=')
    text = text.replace('RenderOptions.BitmapScalingMode="NearestNeighbor"',
                        'RenderOptions.BitmapInterpolationMode="None"')
    text = re.sub(r'RenderOptions\.BitmapScalingMode="HighQuality"',
                  'RenderOptions.BitmapInterpolationMode="HighQuality"', text)
    # menu item gesture text -> gesture
    text = text.replace('InputGestureText=', 'InputGesture=')
    text = text.replace('{TemplateBinding InputGestureText}',
                        '{TemplateBinding InputGesture}')
    # combo display member
    text = re.sub(r'DisplayMemberPath="(\w+)"',
                  r'DisplayMemberBinding="{Binding \1}"', text)
    # TextBox scroll-bar visibility is an attached ScrollViewer property
    def textbox_scroll(m):
        tag = m.group(0)
        return tag.replace('VerticalScrollBarVisibility=',
                           'ScrollViewer.VerticalScrollBarVisibility=')
    text = re.sub(r'<(?:TextBox|PasswordBox)\b[^>]*>', textbox_scroll, text)
    # effects: DropShadowEffect ShadowDepth/Direction -> OffsetX/OffsetY
    def shadow(m):
        tag = m.group(0)
        a = attrs_of(tag)
        depth = float(a.get('ShadowDepth', '5'))
        direction = float(a.get('Direction', '315'))
        ox, oy = shadow_offsets(depth, direction)
        tag = re.sub(r'\s*ShadowDepth="[^"]*"', '', tag)
        tag = re.sub(r'\s*Direction="[^"]*"', '', tag)
        return tag[:-2] + f' OffsetX="{ox}" OffsetY="{oy}"/>'
    text = re.sub(r'<DropShadowEffect\b[^>]*/>', shadow, text)
    # BlurEffect: keep Radius only
    def blur(m):
        tag = m.group(0)
        tag = re.sub(r'\s*KernelType="[^"]*"', '', tag)
        tag = re.sub(r'\s*RenderingBias="[^"]*"', '', tag)
        return tag
    text = re.sub(r'<BlurEffect\b[^>]*/>', blur, text)
    # BitmapCache / CacheMode: no Avalonia equivalent
    text = re.sub(r'[ \t]*<Canvas\.CacheMode><BitmapCache/></Canvas\.CacheMode>\n', '', text)
    text = re.sub(r'<\w+\.CacheMode>.*?</\w+\.CacheMode>', '', text, flags=re.S)
    # Cursor="Pen" is not an Avalonia cursor
    text = text.replace('Cursor="Pen"', 'Cursor="Cross"')
    return text


# --------------------------------------------------------------------------
# App.xaml: styles -> ControlThemes / class styles, triggers -> selectors
# --------------------------------------------------------------------------

PSEUDO = {
    ('IsMouseOver', 'True'): ':pointerover',
    ('IsMouseOver', 'False'): ':not(:pointerover)',
    ('IsPressed', 'True'): ':pressed',
    ('IsEnabled', 'False'): ':disabled',
    ('IsEnabled', 'True'): ':not(:disabled)',
    ('IsChecked', 'True'): ':checked',
    ('IsChecked', 'False'): ':unchecked',
    ('IsSelected', 'True'): ':selected',
    ('IsKeyboardFocused', 'True'): ':focus',
    ('IsDropDownOpen', 'True'): ':dropdownopen',
}


def pseudo_for(prop, value, target_type):
    if prop == 'IsHighlighted':
        # MenuItem highlights via :selected in Avalonia; ComboBoxItem has
        # no highlight pseudoclass - :pointerover is the nearest analogue
        # (keyboard highlight is lost).
        return ':selected' if target_type == 'MenuItem' else ':pointerover'
    return PSEUDO.get((prop, value), f':{prop.lower()}')


def parse_triggers(triggers_src):
    """Yield dicts: prop, value, setters[(target,prop,value)],
    enter/exit animation lists [(target,prop,to,duration,easing)]."""
    out = []
    for m in re.finditer(r'<Trigger Property="(\w+)" Value="(\w+)">', triggers_src):
        end, inner = find_block(triggers_src, m.start(), 'Trigger')
        setters = []
        for sm in re.finditer(r'<Setter (?:TargetName="(\w+)" )?Property="([\w.]+)" Value="([^"]*)"/>', inner):
            setters.append((sm.group(1), sm.group(2), sm.group(3)))
        anims = {}
        for phase in ('EnterActions', 'ExitActions'):
            pm = re.search(r'<Trigger\.' + phase + r'>', inner)
            lst = []
            if pm:
                _, pinner = find_block(inner, pm.start(), 'Trigger.' + phase)
                for am in re.finditer(
                        r'<DoubleAnimation Storyboard\.TargetName="(\w+)" '
                        r'Storyboard\.TargetProperty="([\w.]+)" To="([^"]*)" '
                        r'Duration="([^"]*)"(?: EasingFunction="\{StaticResource (\w+)\}")?/>',
                        pinner):
                    lst.append((am.group(1), am.group(2), am.group(3),
                                am.group(4), am.group(5)))
            anims[phase] = lst
        out.append({'prop': m.group(1), 'value': m.group(2),
                    'setters': setters,
                    'enter': anims['EnterActions'],
                    'exit': anims['ExitActions']})
    return out


def named_element_type(body, name):
    m = re.search(r'<(\w+)[^>]*x:Name="' + re.escape(name) + r'"', body)
    return m.group(1) if m else None


def convert_template(body, triggers, target_type, indent, nested_groups=()):
    """Convert a ControlTemplate body + its WPF triggers to Avalonia:
    returns (body, nested_styles).  nested_groups is a list of
    (owner_tag, triggers) for triggers of a template nested inside this
    one (the Slider Thumb): those become <Owner.Styles> on that element
    instead of styles of the outer theme."""
    # --- animated RenderTransform objects -> TransformOperations --------
    # map transform x:Name -> dict(host_tag, host_name, kind, base values)
    # One at a time, re-searching after each edit (indices shift).
    transforms = {}
    while True:
        m = re.search(r'<(\w+)\.RenderTransform>(.*?)</\1\.RenderTransform>',
                      body, flags=re.S)
        if not m:
            break
        host_tag, inner = m.group(1), m.group(2)
        # host opening tag is the last <host_tag ...> before this block
        host_start = body.rfind('<' + host_tag, 0, m.start())
        host_end = body.index('>', host_start)
        host_src = body[host_start:host_end + 1]
        host_attrs = attrs_of(host_src)
        host_name = host_attrs.get('x:Name')
        parts = re.findall(r'<(ScaleTransform|RotateTransform|TranslateTransform)\b([^>]*)/>', inner)
        if not parts:
            break  # unknown transform kind: leave as-is rather than loop
        info = {'host_tag': host_tag, 'host_name': host_name,
                'scale': ('1', '1'), 'rotate': '0', 'translate': ('0', '0'),
                'kinds': []}
        for kind, a_src in parts:
            a = attrs_of(a_src)
            info['kinds'].append(kind)
            if kind == 'ScaleTransform':
                info['scale'] = (a.get('ScaleX', '1'), a.get('ScaleY', '1'))
            elif kind == 'RotateTransform':
                info['rotate'] = a.get('Angle', '0')
            elif kind == 'TranslateTransform':
                info['translate'] = (a.get('X', '0'), a.get('Y', '0'))
            tname = a.get('x:Name')
            if tname:
                transforms[tname] = info
        # base RenderTransform operations string
        ops = []
        if 'ScaleTransform' in info['kinds']:
            ops.append(f"scale({info['scale'][0]}, {info['scale'][1]})")
        if 'TranslateTransform' in info['kinds']:
            ops.append(f"translate({info['translate'][0]}px, {info['translate'][1]}px)")
        if 'RotateTransform' in info['kinds']:
            ops.append(f"rotate({info['rotate']}deg)")
        info['base_ops'] = ' '.join(ops)
        info['ops_kinds'] = [k for k in ('ScaleTransform', 'TranslateTransform',
                                         'RotateTransform') if k in info['kinds']]
        # rewrite host tag: add RenderTransform (+ move name if host unnamed)
        new_host = host_src[:-1]
        if not host_name:
            # move the (single) transform name onto the host
            tname = next((attrs_of(a).get('x:Name') for _, a in parts
                          if attrs_of(a).get('x:Name')), None)
            if tname:
                new_host += f' x:Name="{tname}"'
                info['host_name'] = tname
        new_host += f' RenderTransform="{info["base_ops"]}">'
        body = body[:host_start] + new_host + body[host_end + 1:]
        # remove the property element (re-find after host rewrite shift)
        m2 = re.search(r'\s*<' + host_tag + r'\.RenderTransform>.*?</' +
                       host_tag + r'\.RenderTransform>', body, flags=re.S)
        # only remove the one belonging to this host: the first after host
        cand = [mm for mm in re.finditer(
            r'\s*<' + host_tag + r'\.RenderTransform>.*?</' + host_tag +
            r'\.RenderTransform>', body, flags=re.S) if mm.start() > host_start]
        if cand:
            mm = cand[0]
            body = body[:mm.start()] + body[mm.end():]
        info['selector'] = f"{host_tag}#{info['host_name']}" if info['host_name'] else host_tag

    def transform_ops(info, scale=None, translate=None, rotate=None):
        scale = scale or info['scale']
        translate = translate or info['translate']
        rotate = rotate or info['rotate']
        ops = []
        for k in info['ops_kinds']:
            if k == 'ScaleTransform':
                ops.append(f'scale({scale[0]}, {scale[1]})')
            elif k == 'TranslateTransform':
                ops.append(f'translate({translate[0]}px, {translate[1]}px)')
            elif k == 'RotateTransform':
                ops.append(f'rotate({rotate}deg)')
        return ' '.join(ops)

    # --- collect per-element transitions and pseudoclass styles ----------
    transitions = {}   # selector -> list of transition element strings
    styles = []        # (selector, [(prop, value)], comment)

    def add_transition(selector, prop, duration, easing):
        lst = transitions.setdefault(selector, [])
        kind = ('TransformOperationsTransition' if prop == 'RenderTransform'
                else 'DoubleTransition')
        eas = f' Easing="{{StaticResource {easing}}}"' if easing else ''
        entry = f'<{kind} Property="{prop}" Duration="{duration}"{eas}/>'
        # one transition per property per element: keep the longest
        for i, e in enumerate(lst):
            if f'Property="{prop}"' in e:
                old_dur = re.search(r'Duration="([^"]*)"', e).group(1)
                if duration > old_dur:
                    lst[i] = entry
                return
        lst.append(entry)

    def pick_timing(enter, exit_):
        """(duration, easing) for a symmetric Avalonia transition."""
        if exit_ and exit_[1] == 'Bounce' and enter[1] != 'Bounce':
            return exit_          # keep the springy release
        return enter

    # hosts animated by more than one trigger with disjoint components
    # (Switch knob: :checked translates, :pressed scales) need a combined
    # selector so the two RenderTransform setters do not clobber each other.
    host_trigger_components = {}
    for ti, tr in enumerate(triggers):
        for (tname, prop, to, dur, eas) in tr['enter']:
            if tname in transforms and prop in ('ScaleX', 'ScaleY', 'X', 'Angle'):
                comp = {'ScaleX': 'scale', 'ScaleY': 'scale',
                        'X': 'translate', 'Angle': 'rotate'}[prop]
                host_trigger_components.setdefault(
                    id(transforms[tname]), {}).setdefault(ti, set()).add(comp)

    combined = []  # (selector, setters, owner)
    for ti, tr in enumerate(triggers):
        pseudo = pseudo_for(tr['prop'], tr['value'], target_type)
        # triggers of a template nested inside this one (Slider Thumb)
        # carry an owner tag and become that element's own Styles
        owner = tr.get('owner')
        prefix = owner or '^'
        # plain setters
        by_target = {}
        for (tname, prop, value) in tr['setters']:
            if prop == 'Visibility':
                prop, value = 'IsVisible', ('True' if value == 'Visible' else 'False')
            by_target.setdefault(tname, []).append((prop, value))
        for tname, setters in by_target.items():
            if tname:
                etype = named_element_type(body, tname) or '*'
                sel = f'{prefix}{pseudo} /template/ {etype}#{tname}'
            else:
                sel = f'{prefix}{pseudo}'
            styles.append((sel, setters, owner))
        # animations -> final-value setters + transitions
        enter = {(t, p): (to, dur, eas) for (t, p, to, dur, eas) in tr['enter']}
        exit_ = {(t, p): (to, dur, eas) for (t, p, to, dur, eas) in tr['exit']}
        # group transform animations per host
        host_final = {}
        for (tname, prop), (to, dur, eas) in enter.items():
            ex = exit_.get((tname, prop))
            timing = pick_timing((dur, eas),
                                 (ex[1], ex[2]) if ex else None)
            if tname in transforms and prop in ('ScaleX', 'ScaleY', 'X', 'Angle'):
                info = transforms[tname]
                hf = host_final.setdefault(id(info), {'info': info})
                if prop == 'ScaleX':
                    hf['scale'] = (to, hf.get('scale', info['scale'])[1])
                elif prop == 'ScaleY':
                    hf['scale'] = (hf.get('scale', info['scale'])[0], to)
                elif prop == 'X':
                    hf['translate'] = (to, info['translate'][1])
                elif prop == 'Angle':
                    hf['rotate'] = to
                hf['timing'] = timing
            else:
                etype = named_element_type(body, tname) or '*'
                sel = f'{prefix}{pseudo} /template/ {etype}#{tname}'
                styles.append((sel, [(prop, to)], owner))
                add_transition(f'{etype}#{tname}', prop, timing[0], timing[1])
        for hf in host_final.values():
            info = hf['info']
            ops = transform_ops(info, hf.get('scale'), hf.get('translate'),
                                hf.get('rotate'))
            sel = f"{prefix}{pseudo} /template/ {info['selector']}"
            styles.append((sel, [('RenderTransform', ops)], owner))
            dur, eas = hf['timing']
            add_transition(info['selector'], 'RenderTransform', dur, eas)
            # combined selector with other triggers on the same host
            comps = host_trigger_components.get(id(info), {})
            my_comps = comps.get(ti, set())
            for tj, other_comps in comps.items():
                if tj <= ti or (my_comps & other_comps):
                    continue
                other = triggers[tj]
                pseudo2 = pseudo_for(other['prop'], other['value'], target_type)
                merged = dict(hf)
                for (tname, prop, to, dur2, eas2) in other['enter']:
                    if tname in transforms and transforms[tname] is info:
                        if prop == 'ScaleX':
                            merged['scale'] = (to, merged.get('scale', info['scale'])[1])
                        elif prop == 'ScaleY':
                            merged['scale'] = (merged.get('scale', info['scale'])[0], to)
                        elif prop == 'X':
                            merged['translate'] = (to, info['translate'][1])
                        elif prop == 'Angle':
                            merged['rotate'] = to
                ops2 = transform_ops(info, merged.get('scale'),
                                     merged.get('translate'), merged.get('rotate'))
                combined.append((f"{prefix}{pseudo}{pseudo2} /template/ {info['selector']}",
                                 [('RenderTransform', ops2)], owner))
    styles.extend(combined)

    # --- insert Transitions into animated elements -----------------------
    for selector, entries in transitions.items():
        tag, _, name = selector.partition('#')
        if not name:
            continue
        m = re.search(r'<' + tag + r'\b[^>]*x:Name="' + re.escape(name) + r'"[^>]*?(/?)>', body)
        if not m:
            continue
        trans = (f'\n{indent}  <{tag}.Transitions><Transitions>'
                 + ''.join(entries) + f'</Transitions></{tag}.Transitions>')
        if m.group(1) == '/':
            open_tag = m.group(0)[:-2] + '>'
            body = (body[:m.start()] + open_tag + trans +
                    f'\n{indent}</{tag}>' + body[m.end():])
        else:
            body = body[:m.end()] + trans + body[m.end():]

    # --- template-part / content-presenter fixups ------------------------
    # ContentPresenter ContentSource -> Content TemplateBinding
    body = re.sub(r'ContentSource="(\w+)"', r'Content="{TemplateBinding \1}"', body)
    body = body.replace('TextBlock.FontFamily=', 'TextElement.FontFamily=')
    body = body.replace('TextBlock.FontSize=', 'TextElement.FontSize=')
    # ContentPresenter without Content: bind to templated parent content
    def cp_fix(m):
        tag = m.group(0)
        if 'Content=' in tag or 'ContentTemplate=' in tag:
            return tag
        insert = ' Content="{TemplateBinding Content}" ContentTemplate="{TemplateBinding ContentTemplate}"'
        return tag[:-2] + insert + '/>' if tag.endswith('/>') else tag[:-1] + insert + '>'
    body = re.sub(r'<ContentPresenter\b[^>]*>', cp_fix, body)
    # TextBox/PasswordBox content host -> TextPresenter part
    def text_presenter(m):
        tag = m.group(0)
        a = attrs_of(tag)
        margin = f' Margin="{a["Margin"]}"' if 'Margin' in a else ''
        valign = f' VerticalAlignment="{a["VerticalAlignment"]}"' \
            if 'VerticalAlignment' in a else ''
        return (f'<TextPresenter x:Name="PART_TextPresenter"{margin}{valign} '
                f'Text="{{TemplateBinding Text}}" '
                f'PasswordChar="{{TemplateBinding PasswordChar}}" '
                f'RevealPassword="{{TemplateBinding RevealPassword}}" '
                f'CaretBrush="{{TemplateBinding CaretBrush}}" '
                f'SelectionBrush="{{TemplateBinding SelectionBrush}}" '
                f'TextWrapping="{{TemplateBinding TextWrapping}}" '
                f'TextAlignment="{{TemplateBinding TextAlignment}}"/>')
    body = re.sub(r'<ScrollViewer x:Name="PART_ContentHost"[^>]*/>',
                  text_presenter, body)
    # Slider track parts (Avalonia Track defaults to Vertical; WPF took
    # the orientation from the Slider)
    body = body.replace('<Track x:Name="PART_Track">',
                        '<Track x:Name="PART_Track" Orientation="Horizontal" '
                        'Minimum="{TemplateBinding Minimum}" '
                        'Maximum="{TemplateBinding Maximum}" '
                        'Value="{TemplateBinding Value}" '
                        'IsDirectionReversed="{TemplateBinding IsDirectionReversed}">')
    body = body.replace('Track.DecreaseRepeatButton', 'Track.DecreaseButton')
    body = body.replace('Track.IncreaseRepeatButton', 'Track.IncreaseButton')
    body = re.sub(r'\s*Command="Slider\.\w+"', '', body)
    # ContextMenu items host
    body = re.sub(r'<StackPanel IsItemsHost="True"[^>]*/>',
                  '<ItemsPresenter x:Name="PART_ItemsPresenter"/>', body)
    # ComboBox items presenter needs the part name
    body = body.replace('<ItemsPresenter/>',
                        '<ItemsPresenter x:Name="PART_ItemsPresenter"/>')
    if target_type == 'ComboBox':
        # Avalonia's ComboBox template contract requires PART_Popup, but
        # this design unfolds the list inline inside the island (a real
        # popup would slip under the always-on-top island).  An empty,
        # non-light-dismiss popup satisfies the contract while the inline
        # Border#Menu above does the visual work.
        popup = ('\n              <!-- required Avalonia template part; the list '
                 'unfolds inline in Border#Menu above -->'
                 '\n              <Popup x:Name="PART_Popup" '
                 'IsLightDismissEnabled="False"/>')
        idx = body.rstrip().rfind('</Grid>')
        body = body[:idx] + popup + '\n            ' + body[idx:]
    return body, styles


def convert_style_block(block):
    """One WPF <Style>...</Style> -> Avalonia ControlTheme or class Style.
    Returns (kind, text) where kind is 'theme' or 'class'."""
    head = re.match(r'<Style\b[^>]*>', block).group(0)
    a = attrs_of(head)
    key = a.get('x:Key')
    target = a.get('TargetType')
    based_on = a.get('BasedOn')
    # PasswordBox does not exist in Avalonia: its themes target TextBox
    eff_target = 'TextBox' if target == 'PasswordBox' else target
    inner = block[len(head):-len('</Style>')] if block.endswith('</Style>') else ''

    # split setters / template setter
    setters = []
    template_src = None
    i = 0
    while True:
        m = re.search(r'<Setter\b', inner[i:])
        if not m:
            break
        start = i + m.start()
        end, sinner = find_block(inner, start, 'Setter')
        s_head = re.match(r'<Setter\b[^>]*>', inner[start:end]).group(0)
        s_attrs = attrs_of(s_head)
        if s_attrs.get('Property') == 'Template':
            template_src = sinner
        else:
            setters.append(inner[start:end].strip())
        i = end

    # drop / rename unsupported setters
    cleaned = []
    for s in setters:
        sa = attrs_of(s)
        prop = sa.get('Property')
        if prop in ('OverridesDefaultStyle', 'HasDropShadow',
                    'IsMoveToPointEnabled'):
            continue
        if prop == 'ItemContainerStyle':
            s = s.replace('Property="ItemContainerStyle"',
                          'Property="ItemContainerTheme"')
        cleaned.append(s)
    setters = cleaned

    indent = '      '
    if key in CLASS_STYLES:
        lines = [f'    <Style Selector="{CLASS_STYLES[key]}.{key}">']
        for s in setters:
            lines.append(indent + convert_common(s))
        lines.append('    </Style>')
        return 'class', '\n'.join(lines)

    # ControlTheme
    if key:
        key_attr = f' x:Key="{key}"'
    else:
        key_attr = f' x:Key="{{x:Type {eff_target}}}"'
    based_attr = f' BasedOn="{based_on}"' if based_on else ''
    lines = [f'    <ControlTheme{key_attr} TargetType="{eff_target}"{based_attr}>']
    for s in setters:
        lines.append(indent + convert_common(s))
    if template_src is not None:
        tm = re.search(r'<ControlTemplate\b[^>]*>', template_src)
        t_end, t_inner = find_block(template_src, tm.start(), 'ControlTemplate')
        triggers = []
        body = t_inner
        # triggers of a template nested inside this one (Slider Thumb):
        # they belong to that element, not to this theme
        while True:
            nested_trg = None
            for cand in re.finditer(r'<ControlTemplate\.Triggers>', body):
                before = body[:cand.start()]
                depth = (len(re.findall(r'<ControlTemplate(?=[\s>])', before))
                         - len(re.findall(r'</ControlTemplate>', before)))
                if depth >= 1:
                    nested_trg = cand
                    break
            if nested_trg is None:
                break
            owner_m = list(re.finditer(r'<(\w+)\.Template>', body[:nested_trg.start()]))
            owner = owner_m[-1].group(1) if owner_m else None
            trg_end, trg_inner = find_block(body, nested_trg.start(),
                                            'ControlTemplate.Triggers')
            for tr in parse_triggers(trg_inner):
                tr['owner'] = owner
                triggers.append(tr)
            body = body[:nested_trg.start()] + body[trg_end:]
        trg = re.search(r'<ControlTemplate\.Triggers>', body)
        if trg:
            trg_end, trg_inner = find_block(body, trg.start(),
                                            'ControlTemplate.Triggers')
            triggers = parse_triggers(trg_inner) + triggers
            body = body[:trg.start()] + body[trg_end:]
        body = convert_common(body)
        body, nested = convert_template(body, triggers, target, indent + '    ')
        # owner styles (Thumb) go into that element's Styles in the body
        for sel, sel_setters, owner in [n for n in nested if n[2]]:
            style_src = (f'\n{indent}    <{owner}.Styles>'
                         f'<Style Selector="{sel}">'
                         + ''.join(f'<Setter Property="{p}" Value="{v}"/>'
                                   for p, v in sel_setters)
                         + f'</Style></{owner}.Styles>')
            om = re.search(r'<' + owner + r'\b[^>]*>', body)
            body = body[:om.end()] + style_src + body[om.end():]
        nested = [n for n in nested if not n[2]]
        body = body.strip('\n')
        lines.append(indent + '<Setter Property="Template">')
        lines.append(indent + '  <ControlTemplate>')
        lines.append(body.rstrip())
        lines.append(indent + '  </ControlTemplate>')
        lines.append(indent + '</Setter>')
        for sel, sel_setters, _owner in nested:
            lines.append(indent + f'<Style Selector="{sel}">')
            for prop, value in sel_setters:
                lines.append(indent + f'  <Setter Property="{prop}" Value="{value}"/>')
            lines.append(indent + '</Style>')
    lines.append('    </ControlTheme>')
    return 'theme', '\n'.join(lines)


def convert_app(text):
    # resources region
    res_m = re.search(r'<Application\.Resources>', text)
    res_end, res_inner = find_block(text, res_m.start(), 'Application.Resources')

    themes, class_styles, other = [], [], []
    i = 0
    # walk top-level elements of Application.Resources, keeping comments
    token = re.compile(r'<!--.*?-->|<(\w+)\b', re.S)
    pos = 0
    chunks = []  # (kind, text) in original order for resources
    while pos < len(res_inner):
        m = token.search(res_inner, pos)
        if not m:
            tail = res_inner[pos:].strip()
            if tail:
                chunks.append(('other', tail))
            break
        between = res_inner[pos:m.start()].strip()
        if between:
            chunks.append(('other', between))
        if m.group(0).startswith('<!--'):
            chunks.append(('other', m.group(0)))
            pos = m.end()
            continue
        tag = m.group(1)
        end, _ = find_block(res_inner, m.start(), tag)
        block = res_inner[m.start():end]
        if tag == 'Style':
            # implicit PasswordBox style merges into implicit TextBox theme
            head = re.match(r'<Style\b[^>]*>', block).group(0)
            a = attrs_of(head)
            if a.get('TargetType') == 'PasswordBox' and 'x:Key' not in a:
                chunks.append(('other',
                               '<!-- implicit PasswordBox style merged into the '
                               'implicit TextBox theme above (Avalonia has no '
                               'PasswordBox; password fields are TextBox with '
                               'PasswordChar) -->'))
            else:
                kind, converted = convert_style_block(block)
                if kind == 'class':
                    class_styles.append(converted)
                else:
                    chunks.append(('theme', converted))
        elif tag in ('CubicEase', 'BackEase'):
            a = attrs_of(block)
            new_tag = 'CubicEaseOut' if tag == 'CubicEase' else 'BackEaseOut'
            note = ('<!-- WPF CubicEase EaseOut -> Avalonia CubicEaseOut -->'
                    if tag == 'CubicEase' else
                    '<!-- WPF BackEase EaseOut Amplitude=0.6 -> Avalonia '
                    'BackEaseOut (Amplitude has no Avalonia equivalent; '
                    'default overshoot) -->')
            chunks.append(('other', note + f'\n    <{new_tag} x:Key="{a["x:Key"]}"/>'))
        else:
            chunks.append(('other', '    ' + convert_common(block.strip())))
        pos = end

    resources = '\n\n'.join(c[1] if c[1].startswith('    ') or c[1].startswith('<!--')
                            else '    ' + c[1] for c in chunks)
    styles = '\n\n'.join(class_styles)
    return f'''<Application x:Class="Lagoon.App"
             xmlns="https://github.com/avaloniaui"
             xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
             x:CompileBindings="False">
  <!-- Converted from WPF App.xaml by tools/convert-xaml.py.
       ShutdownMode="OnExplicitShutdown" has no Avalonia equivalent
       (set it on the application lifetime in code).
       WPF styles with templates became ControlThemes (same x:Key,
       applied with Theme="{{StaticResource ...}}"); plain styles
       Tile/Caption/Body/Muted became class styles (Classes="...").
       ControlTemplate triggers became pseudoclass selector styles +
       Transitions; see the converter header for the exact mapping. -->
  <Application.Resources>

{resources}

  </Application.Resources>
  <Application.Styles>
    <FluentTheme/>

{styles}

  </Application.Styles>
</Application>
'''


# --------------------------------------------------------------------------
# MainWindow / ScreenshotEditor
# --------------------------------------------------------------------------

def convert_window(text, cls):
    text = convert_common(text)
    # x:Name on transform/effect objects does not exist in Avalonia
    # (only StyledElements have Name).  Move the name onto the host
    # element when the host is unnamed (WindArrow, HumidityScale,
    # CpuBar/GpuBar/RamBar); when the host already has a name
    # (IslandScale/Skew/Shift, EyesScale/Shift, TabStripShift,
    # LyricCurShift, IslandShadow) the name is dropped and code must
    # reach the transform via Host.RenderTransform / Host.Effect.
    def transform_name(m):
        whole, host_tag = m.group(0), m.group(1)
        # host opening tag: last <host_tag ...> before the property element
        prop_start = whole.index(f'<{host_tag}.RenderTransform>')
        host_src = whole[:prop_start]
        if 'x:Name=' not in host_src:
            tname = re.search(r'<(?:Scale|Skew|Translate|Rotate)Transform '
                              r'x:Name="(\w+)"', whole)
            if tname:
                whole = whole.replace(f' x:Name="{tname.group(1)}"', '', 1)
                # insert name into host opening tag (first tag in whole)
                whole = re.sub(r'(<' + re.escape(host_tag) + r'\b)',
                               r'\1 x:Name="' + tname.group(1) + '"',
                               whole, count=1)
                return whole
        return re.sub(r'(<(?:Scale|Skew|Translate|Rotate)Transform) x:Name="\w+"',
                      r'\1', whole)
    text = re.sub(r'<(\w+(?::\w+)?)\b[^>]*>\s*<\1\.RenderTransform>.*?'
                  r'</\1\.RenderTransform>',
                  transform_name, text, flags=re.S)
    text = re.sub(r'(<DropShadowEffect) x:Name="\w+"', r'\1', text)
    # PasswordBox -> TextBox with PasswordChar (WPF bullet)
    def password_box(m):
        tag = m.group(0)
        tag = tag.replace('<PasswordBox', '<TextBox')
        if tag.endswith('/>'):
            tag = tag[:-2] + ' PasswordChar="●"/>'
        else:
            tag = tag[:-1] + ' PasswordChar="●">'
        return tag
    text = re.sub(r'<PasswordBox\b[^>]*>', password_box, text)
    text = text.replace('</PasswordBox>', '</TextBox>')
    # InkCanvas -> Canvas (no InkCanvas in Avalonia)
    text = text.replace('<InkCanvas', '<Canvas')
    text = text.replace('</InkCanvas>', '</Canvas>')
    # Line X1/Y1/X2/Y2 -> StartPoint/EndPoint
    def line(m):
        tag = m.group(0)
        a = attrs_of(tag)
        tag = re.sub(r'\s*[XY][12]="[^"]*"', '', tag)
        return tag[:-2] + f' StartPoint="{a["X1"]},{a["Y1"]}" EndPoint="{a["X2"]},{a["Y2"]}"/>'
    text = re.sub(r'<Line\b[^>]*/>', line, text)
    # LayoutTransform -> LayoutTransformControl wrapper (keeps layout effect)
    def layout_transform(m):
        open_tag, inner = m.group(1), m.group(2)
        # split layout attributes (stay on wrapper) from the rest
        a = attrs_of(open_tag)
        wrapper_attrs = []
        for name in ('Grid.Row', 'Grid.Column', 'HorizontalAlignment',
                     'VerticalAlignment', 'Margin', 'ZIndex'):
            if name in a:
                wrapper_attrs.append(f'{name}="{a[name]}"')
                open_tag = re.sub(r'\s*' + re.escape(name) + r'="[^"]*"', '', open_tag)
        scale = re.search(r'<ScaleTransform\b[^>]*/>', inner).group(0)
        indent = m.group(0)[:len(m.group(0)) - len(m.group(0).lstrip())]
        return (f'<LayoutTransformControl {" ".join(wrapper_attrs)}>\n'
                f'{indent}  <LayoutTransformControl.LayoutTransform>{scale}'
                f'</LayoutTransformControl.LayoutTransform>\n'
                f'{indent}  {open_tag.strip()}>')
    text = re.sub(r'(<v:CharacterView\b[^>]*?)>\s*<v:CharacterView\.LayoutTransform>(.*?)'
                  r'</v:CharacterView\.LayoutTransform>',
                  layout_transform, text, flags=re.S)
    text = text.replace('</v:CharacterView>',
                        '</v:CharacterView>\n            </LayoutTransformControl>', 1) \
        if 'LayoutTransformControl' in text else text
    # compiled bindings off: WPF bindings here are untyped ({Binding Hint})
    text = re.sub(r'(<Window x:Class="' + re.escape(cls) + r'")',
                  r'\1\n        x:CompileBindings="False"', text, count=1)
    return text


def main():
    root = Path(sys.argv[1]) if len(sys.argv) > 1 else \
        Path(__file__).resolve().parent.parent / 'Lagoon.Linux'
    jobs = [
        ('App.xaml', 'App.axaml', convert_app),
        ('MainWindow.xaml', 'MainWindow.axaml',
         lambda t: convert_window(t, 'Lagoon.MainWindow')),
        ('Views/ScreenshotEditor.xaml', 'Views/ScreenshotEditor.axaml',
         lambda t: convert_window(t, 'Lagoon.Views.ScreenshotEditor')),
    ]
    for src, dst, fn in jobs:
        text = (root / src).read_text(encoding='utf-8-sig')
        out = fn(text)
        (root / dst).write_text(out, encoding='utf-8')
        print(f'{src} -> {dst}: {len(text)} -> {len(out)} chars, '
              f'x:Name {text.count("x:Name=")} -> {out.count("x:Name=")}')


if __name__ == '__main__':
    main()
