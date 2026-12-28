// WPF input names: Cursors, Keyboard, Mouse, mouse-button state.
// Avalonia input is pointer-based; there is no global keyboard/mouse state
// query (and on Wayland there cannot be one for other windows), so Keyboard
// and Mouse report only what Lagoon's own windows last saw.
using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.VisualTree;

namespace System.Windows.Input
{
    public static class Cursors
    {
        public static Cursor Arrow => new(StandardCursorType.Arrow);
        public static Cursor Hand => new(StandardCursorType.Hand);
        public static Cursor IBeam => new(StandardCursorType.Ibeam);
        public static Cursor Wait => new(StandardCursorType.Wait);
        public static Cursor Cross => new(StandardCursorType.Cross);
        public static Cursor SizeAll => new(StandardCursorType.SizeAll);
        public static Cursor SizeNWSE => new(StandardCursorType.TopLeftCorner);
        public static Cursor SizeNESW => new(StandardCursorType.TopRightCorner);
        public static Cursor SizeWE => new(StandardCursorType.SizeWestEast);
        public static Cursor SizeNS => new(StandardCursorType.SizeNorthSouth);
        public static Cursor No => new(StandardCursorType.No);
        public static Cursor Help => new(StandardCursorType.Help);
        public static Cursor Pen => new(StandardCursorType.Cross);
        public static Cursor None => new(StandardCursorType.None);
    }

    public enum MouseButtonState { Released, Pressed }

    /// <summary>Last modifiers seen by Lagoon's own windows (updated by
    /// WpfInput.Track, which Views call from their key/pointer handlers).
    /// Prefer KeyEventArgs.KeyModifiers / PointerEventArgs.KeyModifiers in
    /// new code — they are always exact.</summary>
    public static class Keyboard
    {
        public static KeyModifiers Modifiers => Lagoon.Compat.WpfInput.LastModifiers;
        public static bool IsKeyDown(Key key) => Lagoon.Compat.WpfInput.IsDown(key);
        public static IInputElement? FocusedElement => null;
    }

    public static class Mouse
    {
        public static MouseButtonState LeftButton
            => Lagoon.Compat.WpfInput.LeftDown ? MouseButtonState.Pressed : MouseButtonState.Released;
        public static MouseButtonState RightButton
            => Lagoon.Compat.WpfInput.RightDown ? MouseButtonState.Pressed : MouseButtonState.Released;
        /// <summary>Position relative to an element, from the last pointer event
        /// Lagoon saw. (0,0) if none yet.</summary>
        public static Point GetPosition(Visual relativeTo) => Lagoon.Compat.WpfInput.LastPosition(relativeTo);
    }

    public delegate void MouseButtonEventHandler(object sender, PointerPressedEventArgs e);
    public delegate void MouseEventHandler(object sender, PointerEventArgs e);
    public delegate void KeyEventHandler(object sender, KeyEventArgs e);
}

namespace Lagoon.Compat
{
    /// <summary>Remembers the last input Lagoon's windows saw, for the
    /// Keyboard/Mouse shims and System.Windows.Window.DragMove.</summary>
    public static class WpfInput
    {
        public static KeyModifiers LastModifiers { get; private set; }
        public static bool LeftDown { get; private set; }
        public static bool RightDown { get; private set; }
        public static PointerPressedEventArgs? LastPressed { get; private set; }
        private static readonly System.Collections.Generic.HashSet<Key> Down = new();
        private static Point _lastRootPosition;
        private static Visual? _lastRoot;

        public static bool IsDown(Key key) => Down.Contains(key);

        public static void Track(KeyEventArgs e, bool down)
        {
            LastModifiers = e.KeyModifiers;
            if (down) Down.Add(e.Key); else Down.Remove(e.Key);
        }

        public static void Track(PointerEventArgs e)
        {
            LastModifiers = e.KeyModifiers;
            var props = e.GetCurrentPoint(null).Properties;
            LeftDown = props.IsLeftButtonPressed;
            RightDown = props.IsRightButtonPressed;
            if (e is PointerPressedEventArgs pressed) LastPressed = pressed;
            if (e.Source is Visual v)
            {
                _lastRoot = TopLevel.GetTopLevel(v) as Visual ?? v;
                _lastRootPosition = e.GetPosition(_lastRoot);
            }
        }

        public static Point LastPosition(Visual relativeTo)
        {
            if (_lastRoot == null) return new Point();
            var root = TopLevel.GetTopLevel(relativeTo) as Visual;
            if (root == null || !ReferenceEquals(root, _lastRoot)) return new Point();
            // walk from the root down to relativeTo accumulating offsets
            double x = _lastRootPosition.X, y = _lastRootPosition.Y;
            for (Visual? v = relativeTo; v != null && !ReferenceEquals(v, root); v = v.GetVisualParent())
            {
                x -= v.Bounds.X;
                y -= v.Bounds.Y;
            }
            return new Point(x, y);
        }
    }
}
