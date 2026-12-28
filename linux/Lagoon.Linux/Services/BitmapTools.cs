using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Lagoon.Services;

/// <summary>BGRA byte buffers ↔ Avalonia bitmaps, and the small pixel maths services share.</summary>
internal static class BitmapTools
{
    public static WriteableBitmap FromBgra(byte[] bgra, int w, int h)
    {
        var bmp = new WriteableBitmap(new PixelSize(w, h), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
        using var fb = bmp.Lock();
        for (int y = 0; y < h; y++)
            Marshal.Copy(bgra, y * w * 4, fb.Address + y * fb.RowBytes, Math.Min(w * 4, fb.RowBytes));
        return bmp;
    }

    /// <summary>Pixels of any bitmap as BGRA (top-down, tightly packed).</summary>
    public static byte[] ToBgra(Bitmap bmp, out int w, out int h)
    {
        w = bmp.PixelSize.Width;
        h = bmp.PixelSize.Height;
        var bytes = new byte[w * h * 4];
        var pin = GCHandle.Alloc(bytes, GCHandleType.Pinned);
        try { bmp.CopyPixels(new PixelRect(0, 0, w, h), pin.AddrOfPinnedObject(), bytes.Length, w * 4); }
        finally { pin.Free(); }
        return bytes;
    }

    /// <summary>Box-shrink BGRA to (w,h) — for glass grabs that get blurred anyway.</summary>
    public static byte[] ShrinkBgra(byte[] src, int sw, int sh, int w, int h, byte[]? buffer = null)
    {
        if (buffer == null || buffer.Length != w * h * 4) buffer = new byte[w * h * 4];
        double sx = (double)sw / w, sy = (double)sh / h;
        for (int y = 0; y < h; y++)
        {
            int y0 = Math.Min(sh - 1, (int)(y * sy)), y1 = Math.Max(y0 + 1, Math.Min(sh, (int)((y + 1) * sy)));
            for (int x = 0; x < w; x++)
            {
                int x0 = Math.Min(sw - 1, (int)(x * sx)), x1 = Math.Max(x0 + 1, Math.Min(sw, (int)((x + 1) * sx)));
                int b = 0, g = 0, r = 0, n = 0;
                for (int yy = y0; yy < y1; yy++)
                {
                    int row = yy * sw * 4;
                    for (int xx = x0; xx < x1; xx++) { int i = row + xx * 4; b += src[i]; g += src[i + 1]; r += src[i + 2]; n++; }
                }
                int o = (y * w + x) * 4;
                buffer[o] = (byte)(b / n); buffer[o + 1] = (byte)(g / n); buffer[o + 2] = (byte)(r / n); buffer[o + 3] = 255;
            }
        }
        return buffer;
    }

    /// <summary>Separable box blur on BGRA, radius in pixels (three passes ≈ gaussian).</summary>
    public static byte[] BlurBgra(byte[] src, int w, int h, int radius)
    {
        if (radius < 1) return (byte[])src.Clone();
        var a = (byte[])src.Clone();
        var b = new byte[a.Length];
        for (int pass = 0; pass < 3; pass++)
        {
            BlurPass(a, b, w, h, radius, horizontal: true);
            BlurPass(b, a, w, h, radius, horizontal: false);
        }
        return a;
    }

    private static void BlurPass(byte[] src, byte[] dst, int w, int h, int radius, bool horizontal)
    {
        int span = radius * 2 + 1;
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                int sb = 0, sg = 0, sr = 0;
                for (int k = -radius; k <= radius; k++)
                {
                    int xx = horizontal ? Math.Clamp(x + k, 0, w - 1) : x;
                    int yy = horizontal ? y : Math.Clamp(y + k, 0, h - 1);
                    int i = (yy * w + xx) * 4;
                    sb += src[i]; sg += src[i + 1]; sr += src[i + 2];
                }
                int o = (y * w + x) * 4;
                dst[o] = (byte)(sb / span); dst[o + 1] = (byte)(sg / span); dst[o + 2] = (byte)(sr / span); dst[o + 3] = 255;
            }
    }
}
