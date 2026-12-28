// Core WPF names Avalonia does not have: Visibility, window enums,
// DependencyProperty and friends. See README.md for what is only a stub.
using System;
using System.Linq;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;

namespace System.Windows
{
    /// <summary>WPF visibility. On Avalonia controls use IsVisible (bool);
    /// this enum exists so WPF-shaped code and the shim controls compile.</summary>
    public enum Visibility { Visible, Hidden, Collapsed }

    public enum WindowStyle { None, SingleBorderWindow, ThreeDBorderWindow, ToolWindow }

    public enum ResizeMode { NoResize, CanMinimize, CanResize, CanResizeWithGrip }

    public enum WindowStartupLocation { Manual, CenterScreen, CenterOwner }

    /// <summary>WPF Duration: a TimeSpan with Automatic/Forever sentinels.
    /// Implicitly convertible from TimeSpan, as in WPF.</summary>
    public struct Duration
    {
        private readonly TimeSpan _span;
        private readonly int _kind; // 0 = timespan, 1 = automatic, 2 = forever
        public Duration(TimeSpan span) { _span = span; _kind = 0; }
        private Duration(int kind) { _span = TimeSpan.Zero; _kind = kind; }
        public static Duration Automatic => new(1);
        public static Duration Forever => new(2);
        public bool HasTimeSpan => _kind == 0;
        public TimeSpan TimeSpan => _kind == 0 ? _span : throw new InvalidOperationException("Duration has no TimeSpan");
        public static implicit operator Duration(TimeSpan span) => new(span);
        public static implicit operator TimeSpan(Duration d) => d.HasTimeSpan ? d._span : TimeSpan.Zero;
    }

    /// <summary>Callback shape WPF property metadata used.</summary>
    public delegate void PropertyChangedCallback(DependencyObject d, DependencyPropertyChangedEventArgs e);

    public struct DependencyPropertyChangedEventArgs
    {
        public DependencyPropertyChangedEventArgs(DependencyProperty property, object? oldValue, object? newValue)
        { Property = property; OldValue = oldValue; NewValue = newValue; }
        public DependencyProperty Property { get; }
        public object? OldValue { get; }
        public object? NewValue { get; }
    }

    public class PropertyMetadata
    {
        public PropertyMetadata() { }
        public PropertyMetadata(object? defaultValue) { DefaultValue = defaultValue; }
        public PropertyMetadata(object? defaultValue, PropertyChangedCallback? callback)
        { DefaultValue = defaultValue; PropertyChangedCallback = callback; }
        public PropertyMetadata(PropertyChangedCallback? callback) { PropertyChangedCallback = callback; }
        public object? DefaultValue { get; set; }
        public PropertyChangedCallback? PropertyChangedCallback { get; set; }
    }

    [Flags]
    public enum FrameworkPropertyMetadataOptions
    {
        None = 0, AffectsMeasure = 1, AffectsArrange = 2, AffectsParentMeasure = 4,
        AffectsParentArrange = 8, AffectsRender = 16, Inherits = 32,
        OverridesInheritanceBehavior = 64, NotDataBindable = 128, BindsTwoWayByDefault = 256,
        Journal = 512, SubPropertiesDoNotAffectRender = 1024,
    }

    public class FrameworkPropertyMetadata : PropertyMetadata
    {
        public FrameworkPropertyMetadata() { }
        public FrameworkPropertyMetadata(object? defaultValue) : base(defaultValue) { }
        public FrameworkPropertyMetadata(object? defaultValue, FrameworkPropertyMetadataOptions flags)
            : base(defaultValue) { Flags = flags; }
        public FrameworkPropertyMetadata(object? defaultValue, FrameworkPropertyMetadataOptions flags,
            PropertyChangedCallback? callback) : base(defaultValue, callback) { Flags = flags; }
        public FrameworkPropertyMetadata(PropertyChangedCallback? callback) : base(callback) { }
        public FrameworkPropertyMetadataOptions Flags { get; set; }
    }

    public class UIPropertyMetadata : PropertyMetadata
    {
        public UIPropertyMetadata() { }
        public UIPropertyMetadata(object? defaultValue) : base(defaultValue) { }
        public UIPropertyMetadata(object? defaultValue, PropertyChangedCallback? callback)
            : base(defaultValue, callback) { }
    }

    /// <summary>
    /// A WPF DependencyProperty, backed by a real Avalonia property so
    /// GetValue/SetValue/BeginAnimation through it actually work.
    /// Register() creates a StyledProperty on the owner type; the metadata
    /// default value is honoured, the changed callback is invoked.
    /// Coercion, validation and attached-property inheritance are NOT
    /// implemented (RegisterAttached registers a plain styled property).
    /// </summary>
    public sealed class DependencyProperty
    {
        internal DependencyProperty(string name, Type propertyType, Type ownerType, AvaloniaProperty inner, PropertyMetadata? metadata)
        {
            Name = name; PropertyType = propertyType; OwnerType = ownerType;
            Inner = inner; Metadata = metadata;
        }

        public string Name { get; }
        public Type PropertyType { get; }
        public Type OwnerType { get; }
        public PropertyMetadata? Metadata { get; }
        /// <summary>The Avalonia property doing the real work.</summary>
        public AvaloniaProperty Inner { get; }

        public static DependencyProperty Register(string name, Type propertyType, Type ownerType, PropertyMetadata? metadata = null)
        {
            // Avalonia only has the generic Register<TOwner, TValue>; go through reflection.
            object? def = metadata?.DefaultValue;
            if (def == null && propertyType.IsValueType) def = Activator.CreateInstance(propertyType);
            var register = typeof(AvaloniaProperty).GetMethods()
                .First(m => m.Name == nameof(AvaloniaProperty.Register) && m.IsGenericMethodDefinition
                            && m.GetGenericArguments().Length == 2 && m.GetParameters().Length == 7)
                .MakeGenericMethod(ownerType, propertyType);
            var inner = (AvaloniaProperty)register.Invoke(null,
                new object?[] { name, def, false, Avalonia.Data.BindingMode.Default, null, null, false })!;
            var dp = new DependencyProperty(name, propertyType, ownerType, inner, metadata);
            if (metadata?.PropertyChangedCallback is { } cb)
            {
                var observerType = typeof(ChangedObserver<>).MakeGenericType(propertyType);
                var observer = Activator.CreateInstance(observerType, dp, cb)!;
                var changed = inner.GetType().GetProperty("Changed")!.GetValue(inner)!;
                changed.GetType().GetMethod("Subscribe")!.Invoke(changed, new[] { observer });
            }
            return dp;
        }

        private sealed class ChangedObserver<T> : IObserver<AvaloniaPropertyChangedEventArgs<T>>
        {
            private readonly DependencyProperty _dp;
            private readonly PropertyChangedCallback _cb;
            public ChangedObserver(DependencyProperty dp, PropertyChangedCallback cb) { _dp = dp; _cb = cb; }
            public void OnNext(AvaloniaPropertyChangedEventArgs<T> e)
            {
                if (e.Sender is AvaloniaObject sender)
                    _cb(sender, new DependencyPropertyChangedEventArgs(_dp, e.OldValue.Value, e.NewValue.Value));
            }
            public void OnError(Exception error) { }
            public void OnCompleted() { }
        }

        public static DependencyProperty RegisterAttached(string name, Type propertyType, Type ownerType, PropertyMetadata? metadata = null)
            => Register(name, propertyType, ownerType, metadata);

        public static DependencyProperty RegisterReadOnly(string name, Type propertyType, Type ownerType, PropertyMetadata? metadata = null)
            => Register(name, propertyType, ownerType, metadata);
    }

    /// <summary>
    /// A Window with the WPF members Avalonia's Window lacks (Left/Top in DIPs,
    /// WindowStyle, AllowsTransparency, ResizeMode, DragMove, GetWindow).
    /// NOTE: the global alias `Window = Avalonia.Controls.Window` wins over
    /// this type for unqualified use, so it only surfaces fully qualified
    /// (System.Windows.Window) or if the coordinator drops that alias.
    /// Views/ windows carry their own Left/Top instead of relying on this.
    /// </summary>
    public class Window : Avalonia.Controls.Window
    {
        public Window()
        {
            Opened += (_, _) => SourceInitialized?.Invoke(this, EventArgs.Empty);
        }

        public event EventHandler? SourceInitialized;
        public event EventHandler? LocationChanged;

        private double Scaling => RenderScaling <= 0 ? 1 : RenderScaling;

        public double Left
        {
            get => Position.X / Scaling;
            set { Position = new PixelPoint((int)Math.Round(value * Scaling), Position.Y); LocationChanged?.Invoke(this, EventArgs.Empty); }
        }

        public double Top
        {
            get => Position.Y / Scaling;
            set { Position = new PixelPoint(Position.X, (int)Math.Round(value * Scaling)); LocationChanged?.Invoke(this, EventArgs.Empty); }
        }

        public WindowStyle WindowStyle
        {
            get => SystemDecorations == SystemDecorations.None ? WindowStyle.None : WindowStyle.SingleBorderWindow;
            set => SystemDecorations = value == WindowStyle.None ? SystemDecorations.None : SystemDecorations.Full;
        }

        public bool AllowsTransparency
        {
            get => TransparencyLevelHint.Count > 0 && TransparencyLevelHint[0] != WindowTransparencyLevel.None;
            set => TransparencyLevelHint = value
                ? new[] { WindowTransparencyLevel.Transparent, WindowTransparencyLevel.Blur, WindowTransparencyLevel.None }
                : new[] { WindowTransparencyLevel.None };
        }

        public ResizeMode ResizeMode
        {
            get => CanResize ? ResizeMode.CanResize : ResizeMode.NoResize;
            set => CanResize = value is ResizeMode.CanResize or ResizeMode.CanResizeWithGrip;
        }

        /// <summary>Only works from inside a pointer-pressed handler on Avalonia;
        /// elsewhere this is a no-op (WPF allowed it any time the button was down).</summary>
        public void DragMove()
        {
            if (Lagoon.Compat.WpfInput.LastPressed is { } e) BeginMoveDrag(e);
        }

        public static Avalonia.Controls.Window? GetWindow(object? element)
            => element is Control c ? TopLevel.GetTopLevel(c) as Avalonia.Controls.Window : null;
    }

    /// <summary>
    /// A Control with the WPF members Views used to read (ActualWidth/Height,
    /// Visibility, ToolTip, LayoutTransform). Like System.Windows.Window it is
    /// shadowed by the global FrameworkElement alias; fully qualified use only,
    /// or drop the alias. LayoutTransform is approximated with RenderTransform
    /// (no layout space is reserved for the scaled size — a real difference).
    /// </summary>
    public class FrameworkElement : Control
    {
        public double ActualWidth => Bounds.Width;
        public double ActualHeight => Bounds.Height;

        public Visibility Visibility
        {
            get => IsVisible ? Visibility.Visible : Visibility.Collapsed;
            set => IsVisible = value == Visibility.Visible;
        }

        public object? ToolTip
        {
            get => Avalonia.Controls.ToolTip.GetTip(this);
            set => Avalonia.Controls.ToolTip.SetTip(this, value);
        }

        public Avalonia.Media.ITransform? LayoutTransform
        {
            get => RenderTransform;
            set => RenderTransform = value;
        }
    }
}

namespace Lagoon.Compat
{
    /// <summary>
    /// WPF's RoutedPropertyChangedEventArgs&lt;T&gt; (RangeBase.ValueChanged and
    /// friends). Avalonia's ValueChanged carries RangeBaseValueChangedEventArgs
    /// with the same OldValue/NewValue, so handlers written against this type
    /// compile but will not be invoked by Avalonia controls unless the
    /// coordinator re-raises them; the constructor is here for that re-raise.
    /// </summary>
    public class RoutedPropertyChangedEventArgs<T> : RoutedEventArgs
    {
        public RoutedPropertyChangedEventArgs(T oldValue, T newValue)
        { OldValue = oldValue; NewValue = newValue; }
        public RoutedPropertyChangedEventArgs(T oldValue, T newValue, RoutedEvent routedEvent)
            : base(routedEvent) { OldValue = oldValue; NewValue = newValue; }
        public T OldValue { get; }
        public T NewValue { get; }
    }

    /// <summary>Fonts the island draws with. Segoe is not on Linux: Inter (bundled
    /// with Avalonia.Fonts.Inter) first, then the usual fallbacks. Icon glyphs
    /// are Segoe Fluent Icons private-use codepoints — without that font they
    /// render as boxes on Linux; that is a known visual difference, the names
    /// are kept so a machine that has the font still uses it.</summary>
    public static class WpfFonts
    {
        public static readonly Avalonia.Media.FontFamily Ui =
            new("Inter, Segoe UI Variable Text, Segoe UI, DejaVu Sans, sans-serif");
        public static readonly Avalonia.Media.FontFamily Icons =
            new("avares://Lagoon/Assets/LagoonIcons.ttf#Lagoon Icons, Segoe Fluent Icons, Segoe MDL2 Assets, DejaVu Sans, sans-serif");
    }
}
