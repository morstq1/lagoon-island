# Compat — WPF → Avalonia shim for Lagoon Linux

Goal: code written against WPF (`using System.Windows; System.Windows.Controls;
System.Windows.Media; System.Windows.Input; System.Windows.Threading;
System.Windows.Shapes; System.Windows.Media.Animation;
System.Windows.Media.Effects`) compiles on Avalonia 11.2 / .NET 8 with minimal
edits, and behaves the same where Avalonia allows it. Where it cannot, this
file says so plainly — no silent stubs pretending to work.

## How to include it

One line: include the `Compat/` folder in the project (the default glob does).
`Compat/GlobalUsings.cs` then applies everywhere; no per-file changes needed.
The shim itself depends only on Avalonia 11.2.3.

Verified: `Views/*.cs` (31 files) + `Compat/*.cs` compile with 0 errors in a
throwaway project (Avalonia 11.2.3, net8.0) with stubs for Services/MainWindow/
the ScreenshotEditor .axaml fields, and a headless (Skia) smoke renders all
37 characters + `none`, InkCanvas strokes/arrow/text, BeginAnimation
double+color, CompositionTarget ticking, EqView, VisualizerView, SeasonView,
GooMenu and RubberStack. Not verified: anything on a real Linux desktop
(X11/Wayland) — morstq has no Linux install to test on.

## Design choices (and why)

- **Controls and most media types are global-using aliases straight to the
  Avalonia types**, not subclasses. XAML creates Avalonia controls; a cast of a
  XAML `Border` to a shim `Border` subclass would throw at runtime. The price:
  WPF-only members don't exist on them (see replacements below).
- `Brush` = `Avalonia.Media.IBrush`. Only the interface accepts both
  `Brushes.White` (immutable) and `new SolidColorBrush(c)`. Price:
  `brush.Opacity` is read-only through `Brush`; cast to `SolidColorBrush` to set.
- Avalonia's `SolidColorBrush`, gradient brushes, `Pen`, effects, transforms,
  `DashStyle`, `ImageBrush` are **sealed**, and `IBrush`/`IPen`/`ITransform`/
  `IEffect` are not user-implementable. So WPF constructors that Avalonia
  lacks are factories in `Lagoon.Compat`: `WpfBrush.Linear(a, b, angleDeg)`
  (WPF angle: 0 = left→right, 90 = top→bottom), `WpfBrush.Linear(a, b, p1, p2)`,
  `WpfBrush.Radial(a, b)`, `WpfBrush.Solid(c)`, `WpfTransform.ScaleAt/RotateAt`
  (return `Matrix`), `WpfEffect.DropShadow(blur, depth, direction=315, opacity, color)`.
- A global alias **wins over a namespace import** (compiler-verified): a file
  still saying `using System.Windows;` gets the Avalonia type, not a shim type
  of the same name. Shim types under `System.Windows.*` therefore surface only
  fully qualified, or for names with no alias (`Visibility`, `Cursors`, …).
  Do **not** add a local `using X = …;` for any aliased name — that is the one
  combination that produces an ambiguity error.
- `RoutedPropertyChangedEventArgs<T>` cannot be aliased unbound (generic), so
  it lives in `Lagoon.Compat` and arrives via `global using Lagoon.Compat;`.

## Covered

Event/dispatcher names (the MainWindow-partial surface):
`RoutedEventArgs`, `KeyEventArgs`, `MouseEventArgs` (= `PointerEventArgs`),
`MouseButtonEventArgs` (= `PointerPressedEventArgs`), `MouseWheelEventArgs`,
`TextChangedEventArgs`, `SelectionChangedEventArgs`, `DragEventArgs`,
`Dispatcher`, `DispatcherTimer` — all Avalonia's own. `Dispatcher` extensions:
`BeginInvoke(Action)`, `BeginInvoke(Action, System.Windows.Threading.DispatcherPriority)`,
`BeginInvoke/Invoke(Delegate, …)`; `Invoke/InvokeAsync/CheckAccess` are
Avalonia's. Note: `Dispatcher.UIThread` is the instance; there is no
`Dispatcher.CurrentDispatcher` habit to copy — `Dispatcher.UIThread.BeginInvoke(…)`.

- `RoutedPropertyChangedEventArgs<T>` (OldValue/NewValue). **Avalonia controls
  never raise it** — a handler with that signature compiles but is only called
  if Lagoon code raises it. Slider value changes: subscribe `ValueChanged`
  (`RangeBaseValueChangedEventArgs`) or override `OnPropertyChanged`.
- Core value types, controls, shapes, panels: Avalonia types via alias
  (`Point/Size/Rect/Vector/Thickness/CornerRadius/Matrix`, `FrameworkElement`
  and `UIElement` = `Control`, `DependencyObject` = `AvaloniaObject`,
  `Window` = Avalonia `Window`, `BitmapSource`/`BitmapImage` = `Bitmap`,
  `ImageSource` = `IImage`, `Int32Rect` = `PixelRect`, `ModifierKeys` =
  `KeyModifiers` — WPF `Windows` key is `Meta` here).
- `Visibility`, `WindowStyle`, `ResizeMode`, `Duration` (implicit from
  `TimeSpan`), `Freezable` (Freeze is a no-op + `IsFrozen`), `FontWeights/
  FontStyles/FontStretches`, `ColorConverter`, `Cursors`, `PixelFormats`
  (Gray8 maps to Bgra8888 — Avalonia has no Gray8), `Point4D`.
- `DependencyProperty` over a real Avalonia styled property: `Register/
  RegisterAttached/RegisterReadOnly`, metadata default + changed callback,
  `GetValue/SetValue/ClearValue` extensions, `BeginAnimation` through it.
  **Not** implemented: coercion, validation, attached-property inheritance
  (RegisterAttached is a plain styled property), `OverrideMetadata`.
- Animation: `DoubleAnimation`/`ColorAnimation` (ctor `(to, duration)` /
  `(from, to, duration)`, `From/To/By`), `Timeline` (`BeginTime`, `Duration`,
  `AutoReverse`, `RepeatBehavior` incl. `Forever`, `FillBehavior`,
  `EasingFunction`, `Completed`, `SetDesiredFrameRate` no-op),
  `EasingFunctionBase` + `CubicEase/QuadraticEase/SineEase/BackEase/
  ExponentialEase/SpringEase`, and `BeginAnimation(property, timeline|null)`
  on any `AvaloniaObject` — one timer per (target, property), From defaults to
  the current value, first frame applied immediately, HoldEnd.
  Difference: `BeginAnimation(prop, null)` stops but leaves the current value
  instead of reverting to the base value (Lagoon callers set it themselves).
- `CompositionTarget.Rendering`: a 60 Hz `DispatcherTimer` while subscribed.
  **Not vsync** — frame pacing differs from Windows; springs integrate by
  elapsed time, so motion is the same, just not display-locked.
- Drawing: `StreamGeometry`/`StreamGeometryContext` with the WPF figure API
  (`BeginFigure(p, isFilled, isStroked)`, `LineTo/CubicBezierTo/
  QuadraticBezierTo/ArcTo(…, isStroked, isSmoothJoin)` — `isSmoothJoin` is
  ignored), `EllipseGeometry(center, rx, ry)`, `FormattedText` with the WPF
  `pixelsPerDip` argument (ignored), `RenderOptions.SetBitmapScalingMode`
  (fully qualified `System.Windows.Media.RenderOptions` — Avalonia has its own
  `RenderOptions`), `Freeze()`/`Clone()` extensions.
  DrawingContext stack: `PushTransform(Transform)`, `PushClip(Geometry)`,
  `Pop()`, `DrawRoundedRectangle(…)` extensions keep a per-context stack.
  Two names differ because Avalonia instance methods shadow extensions:
  `dc.PushOpacityCompat(x)` (not `PushOpacity`) and
  `dc.PushTransformCompat(matrix)` (not `PushTransform(matrix)`).
- Resources: `this.TryFindResource(key)` / `FindResource` (extension — the
  unqualified WPF call needs `this.`), `SetResourceReference(property, key)`
  via `DynamicResourceExtension`, `SetThemeResource(key)` for WPF
  Style-as-resource (Avalonia `Control.Theme`).
- Geometry flattening: `GetFlattenedPathGeometry/GetOutlinedPathGeometry/
  GetWidenedPathGeometry` are approximations (ellipse 48 points, rectangle
  corners without radius, Bézier sampling, contour walk). Enough for
  CharacterView's sketch mode; not a general flattener.
- `InkCanvas` (`System.Windows.Controls.InkCanvas`, Avalonia has none):
  `Strokes`, `Texts`, `DefaultDrawingAttributes`, `EditingMode`, `Tool`
  (`Pen/Marker/Eraser/Arrow/Text/Crop`), `PendingText/PendingTextSize`,
  `StrokeCollected`, `CropSelected(Rect)`, `TextPlaced`, `DrawInk(dc)` for
  full-resolution render. In .axaml:
  `xmlns:ink="clr-namespace:System.Windows.Controls"` + `<ink:InkCanvas …/>`.
  (The current ScreenshotEditor.axaml has a plain `Canvas x:Name="Ink"`, so
  the code-behind hosts an InkCanvas inside it — either way works.)
- `Keyboard.Modifiers/IsKeyDown`, `Mouse.LeftButton/RightButton/GetPosition`:
  report only what Lagoon's own windows last saw. There is no global input
  state query on Linux (Wayland forbids it by design).
- `WpfFonts.Ui` / `WpfFonts.Icons`: Inter first. Segoe Fluent Icons PUA
  glyphs have no Linux font — they render as boxes until an icon font is
  bundled or glyphs are replaced. Known visual difference.

## Not covered / stubs (honest list)

- **Storyboard**: stub, `Begin()` does nothing. Lagoon doesn't use it.
- **ShaderEffect / PixelShader**: `GlassEffect.TryCreate()` and
  `ChromaticEffect.TryCreate()` always return null on Linux (no
  d3dcompiler, Avalonia `IEffect` is not user-implementable). Liquid-glass
  lens bend/fringe/rim and the chromatic split **do not happen**; callers
  fall back to the plain blurred picture, as they did on Windows when shader
  compilation failed. Property surfaces (`Tint`, `Amount`, …) are kept as
  Avalonia properties so animation code compiles.
- `System.Windows.Window` / `FrameworkElement` shim subclasses (Left/Top,
  WindowStyle, DragMove, ToolTip, LayoutTransform≈RenderTransform) exist but
  are shadowed by the global aliases — reachable only fully qualified.
  Views windows carry their own `Left`/`Top` DIP properties instead.
- No `LayoutTransform` (use `RenderTransform`), no `Style` property (use
  `Theme`/`SetThemeResource`), no `ToolTip` property (`ToolTip.SetTip(el, …)`),
  no `Visibility` property (`IsVisible`), no `ActualWidth/Height`
  (`Bounds.Width/Height`), no `RenderSize` (`Bounds.Size`), no
  `CaptureMouse()` without a pointer (`e.Pointer.Capture(el)` / store the
  `IPointer`), no `Window.GetWindow` (`TopLevel.GetTopLevel`), no
  `PresentationSource`/`WindowInteropHelper`/`HwndSource`, no
  `SystemParameters` (use `Screens`), no `Application.Current.MainWindow`
  (use the desktop lifetime), no clipboard image in Avalonia's API
  (ScreenshotEditor offers PNG bytes as `image/png` — receiver support on
  X11/Wayland untested), no `Typography.NumeralAlignment` (proportional
  digits in the task count).
- WPF brush/pen/transform constructors: `new LinearGradientBrush(a, b, angle)`
  → `WpfBrush.Linear(a, b, angle)`; `StartPoint/EndPoint/Center/GradientOrigin`
  are `RelativePoint` (Relative/Absolute), `RadiusX/RadiusY` are
  `RelativeScalar`; `Pen.StartLineCap/EndLineCap` → single `LineCap`;
  `ScaleTransform(sx, sy, cx, cy)` → `MatrixTransform(WpfTransform.ScaleAt(…))`
  or `dc.PushTransformCompat(WpfTransform.ScaleAt(…))`; gradient
  `MappingMode` → `RelativeUnit.Absolute` points; `ImageBrush.Viewbox` →
  crop a `CroppedBitmap` and render it to a `Bitmap` (ImageBrush takes only
  `Bitmap`); `as SolidColorBrush` on a resource → `as ISolidColorBrush`;
  `(a - b).Length` → `((Vector)(a - b)).Length` (Avalonia Point−Point is a
  Point, WPF's was a Vector); `FillRule.Nonzero` → `NonZero`,
  `SweepDirection.Counterclockwise` → `CounterClockwise`.
- Preview (tunnelling) mouse events: `AddHandler(PointerPressedEvent, handler,
  RoutingStrategies.Tunnel)`; `e.OriginalSource` → `e.Source`;
  `MouseLeftButtonUp` → `PointerReleased` + `e.InitialPressMouseButton ==
  MouseButton.Left` check (released fires for every button).
- Window behaviour with no Linux equivalent: own-by-desktop,
  send-to-bottom, `WS_EX_NOACTIVATE`, display affinity (hide-from-capture),
  live blur-behind, window regions. See DesktopWidgetWindow/SideToast/
  MenuMorph comments. On Wayland, absolute position and Topmost are the
  compositor's choice regardless.

## Replacements the MainWindow port will need

Same list as above, applied to the partials: `Visibility`→`IsVisible`,
`ActualWidth`→`Bounds.Width`, `ToolTip =`→`ToolTip.SetTip`,
`StyleProperty`→`SetThemeResource`, `CaptureMouse`→pointer capture,
`DragMove()`→`BeginMoveDrag(e)` (press only) or manual drag,
`Clipboard.SetText`→`this.SetClipboardText(…)`, `TryFindResource(…)`→
`this.TryFindResource(…)`, `BeginAnimation(…)`→`this.BeginAnimation(…)`,
`PushOpacity`→`PushOpacityCompat`, `PushTransform(matrix)`→
`PushTransformCompat(matrix)`, gradient/pen/transform constructors→factories,
`as SolidColorBrush`→`as ISolidColorBrush`, `(a-b).Length`→`((Vector)(a-b)).Length`.
Public API type changes from Views: `Brush` fields/params are `IBrush`,
`BitmapSource` is Avalonia `Bitmap`, `FrameworkElement` is `Control`,
`GlassEffect/ChromaticEffect` property fields are `StyledProperty<T>`
(were `DependencyProperty`), `GooMenu.Bounds` is `new Control?` hiding
`Visual.Bounds`, `DesktopWidgetWindow.Resized` is a `new` event hiding
`WindowBase.Resized`, `MenuMorph.Open(ContextMenu, bool)` kept (glass ignored).
