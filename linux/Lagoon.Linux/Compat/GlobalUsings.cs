// Lagoon Linux — WPF -> Avalonia compatibility layer (see Compat/README.md).
//
// Including the Compat/ folder in the project is the one line the coordinator
// needs: these global usings make the names WPF code was written against
// resolve to their Avalonia equivalents (or to the small shim types in this
// folder) in every file, without touching each file's own using list.
//
// Rules that keep this conflict-free (verified with the compiler):
//  * A global using *alias* wins over a namespace import, so a file that still
//    says `using System.Windows;` / `using System.Windows.Input;` gets the
//    Avalonia type below, not a shim type of the same name. Shim types in
//    System.Windows.* therefore only surface when fully qualified, or for
//    names that have no alias here (Visibility, Cursors, ...).
//  * Do NOT add a local `using X = ...;` alias for any name listed here in a
//    file — that is the one combination that does produce an ambiguity error.
//  * Controls are aliased straight to the Avalonia types instead of being
//    subclassed: XAML creates Avalonia controls, and a cast of a XAML-created
//    Border to a shim Border subclass would fail at runtime. The price is
//    that WPF-only members (Visibility, ToolTip as a property, Style,
//    LayoutTransform, ActualWidth) do not exist on them; README.md lists the
//    replacements. Views/ already uses the replacements.

global using Lagoon.Compat;

// ---- event-args / dispatcher names used all over MainWindow partials ----
global using RoutedEventArgs = Avalonia.Interactivity.RoutedEventArgs;
global using RoutedEvent = Avalonia.Interactivity.RoutedEvent;
global using KeyEventArgs = Avalonia.Input.KeyEventArgs;
global using MouseEventArgs = Avalonia.Input.PointerEventArgs;
global using MouseButtonEventArgs = Avalonia.Input.PointerPressedEventArgs;
global using MouseWheelEventArgs = Avalonia.Input.PointerWheelEventArgs;
global using TextChangedEventArgs = Avalonia.Controls.TextChangedEventArgs;
global using SelectionChangedEventArgs = Avalonia.Controls.SelectionChangedEventArgs;
global using DragEventArgs = Avalonia.Input.DragEventArgs;
global using Dispatcher = Avalonia.Threading.Dispatcher;
global using DispatcherTimer = Avalonia.Threading.DispatcherTimer;
// RoutedPropertyChangedEventArgs<T> has no Avalonia twin and a generic type
// cannot be aliased unbound, so it lives in Lagoon.Compat (imported above).

// ---- core value types (Avalonia's are the same shapes as WPF's) ----
global using Point = Avalonia.Point;
global using Size = Avalonia.Size;
global using Rect = Avalonia.Rect;
global using Vector = Avalonia.Vector;
global using Thickness = Avalonia.Thickness;
global using CornerRadius = Avalonia.CornerRadius;
global using Matrix = Avalonia.Matrix;
global using RelativePoint = Avalonia.RelativePoint;
global using RelativeUnit = Avalonia.RelativeUnit;
global using HorizontalAlignment = Avalonia.Layout.HorizontalAlignment;
global using VerticalAlignment = Avalonia.Layout.VerticalAlignment;
global using Orientation = Avalonia.Layout.Orientation;

// ---- element base types ----
global using FrameworkElement = Avalonia.Controls.Control;
global using UIElement = Avalonia.Controls.Control;
global using DependencyObject = Avalonia.AvaloniaObject;
global using Window = Avalonia.Controls.Window;
global using Visibility = System.Windows.Visibility;
global using WindowStyle = System.Windows.WindowStyle;
global using ResizeMode = System.Windows.ResizeMode;
global using SizeToContent = Avalonia.Controls.SizeToContent;
global using WindowState = Avalonia.Controls.WindowState;

// ---- controls (straight Avalonia types, see header) ----
global using StackPanel = Avalonia.Controls.StackPanel;
global using Grid = Avalonia.Controls.Grid;
global using Border = Avalonia.Controls.Border;
global using Canvas = Avalonia.Controls.Canvas;
global using DockPanel = Avalonia.Controls.DockPanel;
global using WrapPanel = Avalonia.Controls.WrapPanel;
global using TextBlock = Avalonia.Controls.TextBlock;
global using TextBox = Avalonia.Controls.TextBox;
global using Button = Avalonia.Controls.Button;
global using CheckBox = Avalonia.Controls.CheckBox;
global using RadioButton = Avalonia.Controls.RadioButton;
global using ComboBox = Avalonia.Controls.ComboBox;
global using ListBox = Avalonia.Controls.ListBox;
global using Slider = Avalonia.Controls.Slider;
global using ProgressBar = Avalonia.Controls.ProgressBar;
global using ScrollViewer = Avalonia.Controls.ScrollViewer;
global using Image = Avalonia.Controls.Image;
global using Label = Avalonia.Controls.Label;
global using Separator = Avalonia.Controls.Separator;
global using Expander = Avalonia.Controls.Expander;
global using TabControl = Avalonia.Controls.TabControl;
global using Menu = Avalonia.Controls.Menu;
global using MenuItem = Avalonia.Controls.MenuItem;
global using ContextMenu = Avalonia.Controls.ContextMenu;
global using ToolTip = Avalonia.Controls.ToolTip;
global using Viewbox = Avalonia.Controls.Viewbox;
global using Panel = Avalonia.Controls.Panel;
global using ContentControl = Avalonia.Controls.ContentControl;
global using ItemsControl = Avalonia.Controls.ItemsControl;
global using GridLength = Avalonia.Controls.GridLength;
global using ColumnDefinition = Avalonia.Controls.ColumnDefinition;
global using RowDefinition = Avalonia.Controls.RowDefinition;
global using Dock = Avalonia.Controls.Dock;
global using PlacementMode = Avalonia.Controls.PlacementMode;
global using RangeBase = Avalonia.Controls.Primitives.RangeBase;
global using ToggleButton = Avalonia.Controls.Primitives.ToggleButton;
global using Thumb = Avalonia.Controls.Primitives.Thumb;
global using ScrollBar = Avalonia.Controls.Primitives.ScrollBar;
global using Popup = Avalonia.Controls.Primitives.Popup;
global using Shape = Avalonia.Controls.Shapes.Shape;
global using Ellipse = Avalonia.Controls.Shapes.Ellipse;
global using Rectangle = Avalonia.Controls.Shapes.Rectangle;
global using Line = Avalonia.Controls.Shapes.Line;
global using Polygon = Avalonia.Controls.Shapes.Polygon;
global using Polyline = Avalonia.Controls.Shapes.Polyline;

// ---- media: plain Avalonia types ----
global using Color = Avalonia.Media.Color;
global using Colors = Avalonia.Media.Colors;
global using Brushes = Avalonia.Media.Brushes;
global using Geometry = Avalonia.Media.Geometry;
global using GradientStop = Avalonia.Media.GradientStop;
global using GradientStops = Avalonia.Media.GradientStops;
global using PenLineCap = Avalonia.Media.PenLineCap;
global using PenLineJoin = Avalonia.Media.PenLineJoin;
global using FillRule = Avalonia.Media.FillRule;
global using SweepDirection = Avalonia.Media.SweepDirection;
global using Stretch = Avalonia.Media.Stretch;
global using Typeface = Avalonia.Media.Typeface;
global using FontFamily = Avalonia.Media.FontFamily;
global using FontWeight = Avalonia.Media.FontWeight;
global using FontStyle = Avalonia.Media.FontStyle;
global using FontStretch = Avalonia.Media.FontStretch;
global using TextAlignment = Avalonia.Media.TextAlignment;
global using TextWrapping = Avalonia.Media.TextWrapping;
global using TextTrimming = Avalonia.Media.TextTrimming;
global using FlowDirection = Avalonia.Media.FlowDirection;
global using DashStyle = Avalonia.Media.DashStyle;
global using Transform = Avalonia.Media.Transform;
global using TransformGroup = Avalonia.Media.TransformGroup;
global using RotateTransform = Avalonia.Media.RotateTransform;
global using MatrixTransform = Avalonia.Media.MatrixTransform;
global using RectangleGeometry = Avalonia.Media.RectangleGeometry;
global using LineGeometry = Avalonia.Media.LineGeometry;
global using GeometryGroup = Avalonia.Media.GeometryGroup;
global using CombinedGeometry = Avalonia.Media.CombinedGeometry;
global using GeometryCombineMode = Avalonia.Media.GeometryCombineMode;
global using PathGeometry = Avalonia.Media.PathGeometry;
global using ImageBrush = Avalonia.Media.ImageBrush;
global using VisualBrush = Avalonia.Media.VisualBrush;
global using Effect = Avalonia.Media.IEffect;

// ---- media: Avalonia types whose WPF constructors/members are shimmed by
// factory helpers (WpfBrush/WpfTransform/WpfEffect in WpfMedia.cs) and
// extension methods (Freeze/Clone), because Avalonia seals these types and
// IBrush/IPen/ITransform are not implementable outside Avalonia ----
// Brush is IBrush: Brushes.White (immutable) and SolidColorBrush are both
// IBrush, neither is Avalonia.Media.Brush, so IBrush is the only spelling
// under which `Brush b = Brushes.White;` and `Brush b = new SolidColorBrush(c);`
// both compile. Brush.Opacity is get-only through IBrush.
global using Brush = Avalonia.Media.IBrush;
global using Pen = Avalonia.Media.Pen;
global using SolidColorBrush = Avalonia.Media.SolidColorBrush;
global using LinearGradientBrush = Avalonia.Media.LinearGradientBrush;
global using RadialGradientBrush = Avalonia.Media.RadialGradientBrush;
global using StreamGeometry = System.Windows.Media.StreamGeometry;
global using EllipseGeometry = System.Windows.Media.EllipseGeometry;
global using FormattedText = System.Windows.Media.FormattedText;
global using ScaleTransform = Avalonia.Media.ScaleTransform;
global using TranslateTransform = Avalonia.Media.TranslateTransform;
global using FontWeights = System.Windows.Media.FontWeights;
global using FontStyles = System.Windows.Media.FontStyles;
global using FontStretches = System.Windows.Media.FontStretches;
global using ColorConverter = System.Windows.Media.ColorConverter;
global using CompositionTarget = System.Windows.Media.CompositionTarget;
global using RenderingEventArgs = System.Windows.Media.RenderingEventArgs;
global using DropShadowEffect = Avalonia.Media.DropShadowEffect;
global using BlurEffect = Avalonia.Media.BlurEffect;

// ---- imaging ----
global using BitmapSource = Avalonia.Media.Imaging.Bitmap;
global using BitmapImage = Avalonia.Media.Imaging.Bitmap;
global using ImageSource = Avalonia.Media.IImage;
global using RenderTargetBitmap = Avalonia.Media.Imaging.RenderTargetBitmap;
global using WriteableBitmap = Avalonia.Media.Imaging.WriteableBitmap;
global using CroppedBitmap = Avalonia.Media.Imaging.CroppedBitmap;
global using PixelFormats = System.Windows.Media.Imaging.PixelFormats;
global using Int32Rect = Avalonia.PixelRect;

// ---- input ----
global using Cursor = Avalonia.Input.Cursor;
global using Cursors = System.Windows.Input.Cursors;
global using Key = Avalonia.Input.Key;
global using ModifierKeys = Avalonia.Input.KeyModifiers;
global using MouseButton = Avalonia.Input.MouseButton;
global using ICommand = System.Windows.Input.ICommand;

// ---- animation (shim engine, see WpfAnimation.cs) ----
global using DoubleAnimation = System.Windows.Media.Animation.DoubleAnimation;
global using ColorAnimation = System.Windows.Media.Animation.ColorAnimation;
global using EasingFunctionBase = System.Windows.Media.Animation.EasingFunctionBase;
global using EasingMode = System.Windows.Media.Animation.EasingMode;
global using CubicEase = System.Windows.Media.Animation.CubicEase;
global using BackEase = System.Windows.Media.Animation.BackEase;
global using QuadraticEase = System.Windows.Media.Animation.QuadraticEase;
global using SineEase = System.Windows.Media.Animation.SineEase;
global using RepeatBehavior = System.Windows.Media.Animation.RepeatBehavior;
global using Timeline = System.Windows.Media.Animation.Timeline;

global using Bold = Avalonia.Controls.Documents.Bold;
global using Italic = Avalonia.Controls.Documents.Italic;
global using Run = Avalonia.Controls.Documents.Run;
global using IBrush = Avalonia.Media.IBrush;
global using IPen = Avalonia.Media.IPen;
global using IImage = Avalonia.Media.IImage;
global using ITransform = Avalonia.Media.ITransform;
global using ISolidColorBrush = Avalonia.Media.ISolidColorBrush;
global using RelativeScalar = Avalonia.RelativeScalar;
global using GridUnitType = Avalonia.Controls.GridUnitType;
global using WindowStartupLocation = Avalonia.Controls.WindowStartupLocation;
global using ToleranceType = System.Windows.Media.ToleranceType;
global using Point4D = System.Windows.Media.Media3D.Point4D;
global using PolyLineSegment = Avalonia.Media.PolyLineSegment;
global using LineSegment = Avalonia.Media.LineSegment;
global using ArcSegment = Avalonia.Media.ArcSegment;
global using BezierSegment = Avalonia.Media.BezierSegment;
global using QuadraticBezierSegment = Avalonia.Media.QuadraticBezierSegment;
global using PathFigure = Avalonia.Media.PathFigure;
global using PathSegment = Avalonia.Media.PathSegment;
global using ScrollBarVisibility = Avalonia.Controls.Primitives.ScrollBarVisibility;

global using Duration = System.Windows.Duration;
global using DependencyProperty = System.Windows.DependencyProperty;
global using Freezable = System.Windows.Media.Freezable;
global using FrameworkPropertyMetadata = System.Windows.FrameworkPropertyMetadata;
global using FrameworkPropertyMetadataOptions = System.Windows.FrameworkPropertyMetadataOptions;
global using PropertyMetadata = System.Windows.PropertyMetadata;
global using UIPropertyMetadata = System.Windows.UIPropertyMetadata;
global using SpringEase = System.Windows.Media.Animation.SpringEase;

// ---- coordinator additions (root MainWindow partials) ----
global using UniformGrid = Avalonia.Controls.Primitives.UniformGrid;
global using ComboBoxItem = Avalonia.Controls.ComboBoxItem;
global using PixelPoint = Avalonia.PixelPoint;
global using Application = Avalonia.Application;
global using StretchDirection = Avalonia.Media.StretchDirection;
global using TextDecorations = Avalonia.Media.TextDecorations;
global using ButtonBase = Avalonia.Controls.Button;
global using RoutedEventHandler = Lagoon.Compat.RoutedEventHandler;
global using SystemParameters = System.Windows.SystemParameters;
global using MessageBox = System.Windows.MessageBox;
global using MessageBoxButton = System.Windows.MessageBoxButton;
global using MessageBoxImage = System.Windows.MessageBoxImage;
global using MessageBoxResult = System.Windows.MessageBoxResult;
global using DragDropEffects = Lagoon.Compat.DragDropEffects;
global using DataFormats = Lagoon.Compat.DataFormats;
global using VisualTreeHelper = System.Windows.Media.VisualTreeHelper;
global using LogicalTreeHelper = System.Windows.LogicalTreeHelper;
global using EventManager = System.Windows.EventManager;
global using AutomationProperties = System.Windows.Automation.AutomationProperties;
global using TextElement = System.Windows.Documents.TextElement;
global using KeyTime = System.Windows.Media.Animation.KeyTime;
global using LinearDoubleKeyFrame = System.Windows.Media.Animation.LinearDoubleKeyFrame;
global using EasingDoubleKeyFrame = System.Windows.Media.Animation.EasingDoubleKeyFrame;
global using DoubleAnimationUsingKeyFrames = System.Windows.Media.Animation.DoubleAnimationUsingKeyFrames;
global using BitmapCacheOption = System.Windows.Media.Imaging.BitmapCacheOption;
global using BitmapCreateOptions = System.Windows.Media.Imaging.BitmapCreateOptions;
global using TextBoxBase = Avalonia.Controls.TextBox;
global using RenderCapability = System.Windows.Media.RenderCapability;
global using DispatcherPriority = Avalonia.Threading.DispatcherPriority;
global using Avalonia;
