using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace Gambler.Bot.Desktop;

/// <summary>
/// The picture shown while the app starts. It is drawn with Windows itself instead of Avalonia, which takes a
/// large part of the start-up time to get going, and on its own thread, as the app's is busy loading.
/// Does nothing on other systems.
/// </summary>
static class SplashScreen
{
    const int Width = 300, Height = 300, LogoSize = 190;

    static volatile bool closed;
    static volatile IntPtr window;

    public static void Show(string[] args)
    {
        // Velopack also starts the app for a moment while it installs, updates or uninstalls it
        if (!OperatingSystem.IsWindows() || args.Any(a => a.StartsWith("--velo", StringComparison.OrdinalIgnoreCase)))
            return;
        new Thread(Run) { IsBackground = true, Name = "Splash screen" }.Start();
    }

    /// <summary>Can be called from any thread, more than once, and before the window is there.</summary>
    public static void Close()
    {
        closed = true;
        if (window != IntPtr.Zero)
            PostMessage(window, WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    static void Run()
    {
        try
        {
            // The mode Avalonia sets. It can't be changed once there is a window, so without this the whole app
            // would be scaled up by Windows, and blurry.
            SetProcessDpiAwarenessContext(PerMonitorV2);
            double scale = GetDpiForSystem() / 96.0;
            var size = new Size { Width = (int)(Width * scale), Height = (int)(Height * scale) };
            IntPtr picture = Draw(size, (float)scale);
            // on top, so it covers the main window while that is still empty; never takes the focus
            IntPtr handle = CreateWindowEx(WS_EX_LAYERED | WS_EX_TOOLWINDOW | WS_EX_TOPMOST | WS_EX_NOACTIVATE | WS_EX_TRANSPARENT,
                "STATIC", "Loading Gambler.Bot", WS_POPUP, 0, 0, size.Width, size.Height, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (handle == IntPtr.Zero)
                return;

            var position = new Point { X = (GetSystemMetrics(SM_CXSCREEN) - size.Width) / 2, Y = (GetSystemMetrics(SM_CYSCREEN) - size.Height) / 2 };
            IntPtr memory = CreateCompatibleDC(IntPtr.Zero);
            IntPtr previous = SelectObject(memory, picture);
            var origin = new Point();
            var blend = new Blend { SourceConstantAlpha = 255, AlphaFormat = AC_SRC_ALPHA };
            UpdateLayeredWindow(handle, IntPtr.Zero, ref position, ref size, memory, ref origin, 0, ref blend, ULW_ALPHA);
            SelectObject(memory, previous);
            DeleteDC(memory);
            DeleteObject(picture);

            // not ShowWindow: a shortcut's "run minimised" applies to the first call of that, which is the main window's
            SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, SWP_NOSIZE | SWP_NOMOVE | SWP_NOZORDER | SWP_NOACTIVATE | SWP_SHOWWINDOW);
            window = handle;
            while (!closed && GetMessage(out Message message, IntPtr.Zero, 0, 0) > 0 && message.Id != WM_CLOSE)
                DispatchMessage(ref message);
            window = IntPtr.Zero;
            DestroyWindow(handle);
        }
        catch (Exception e)
        {
            // the app works without it
            Serilog.Log.Logger.Warning(e, "Could not show the splash screen");
        }
    }

    static IntPtr Draw(Size size, float scale)
    {
        using Stream resource = typeof(SplashScreen).Assembly.GetManifestResourceStream("splash.png")!;
        byte[] png = new byte[resource.Length];
        resource.ReadExactly(png);

        var input = new GdiplusStartupInput { Version = 1 };
        Check(GdiplusStartup(out IntPtr token, ref input, IntPtr.Zero));
        Check(GdipCreateBitmapFromScan0(size.Width, size.Height, 0, PixelFormat32bppPARGB, IntPtr.Zero, out IntPtr bitmap));
        Check(GdipGetImageGraphicsContext(bitmap, out IntPtr graphics));
        GdipSetSmoothingMode(graphics, SmoothingAntiAlias);
        GdipSetInterpolationMode(graphics, InterpolationHighQualityBicubic);
        GdipSetTextRenderingHint(graphics, TextAntiAlias);

        float corner = 32 * scale, right = size.Width - 1 - corner, bottom = size.Height - 1 - corner;
        GdipCreatePath(0, out IntPtr panel);
        GdipAddPathArc(panel, 0, 0, corner, corner, 180, 90);
        GdipAddPathArc(panel, right, 0, corner, corner, 270, 90);
        GdipAddPathArc(panel, right, bottom, corner, corner, 0, 90);
        GdipAddPathArc(panel, 0, bottom, corner, corner, 90, 90);
        GdipClosePathFigure(panel);
        GdipCreateSolidFill(0xFF26282C, out IntPtr background);
        GdipFillPath(graphics, background, panel);

        IntPtr stream = SHCreateMemStream(png, (uint)png.Length);
        Check(GdipCreateBitmapFromStream(stream, out IntPtr logo));
        float logoSize = LogoSize * scale;
        GdipDrawImageRect(graphics, logo, (size.Width - logoSize) / 2, 18 * scale, logoSize, logoSize);

        DrawText(graphics, "Gambler.Bot", 24 * scale, 0xFFFFFFFF, new RectF { Y = 212 * scale, Width = size.Width, Height = 38 * scale });
        DrawText(graphics, "Loading…", 14 * scale, 0xFFB0B4BA, new RectF { Y = 252 * scale, Width = size.Width, Height = 26 * scale });

        Check(GdipCreateHBITMAPFromBitmap(bitmap, out IntPtr picture, 0));
        GdipDeleteBrush(background);
        GdipDeletePath(panel);
        GdipDisposeImage(logo);
        GdipDeleteGraphics(graphics);
        GdipDisposeImage(bitmap);
        Marshal.Release(stream);
        GdiplusShutdown(token);
        return picture;
    }

    static void DrawText(IntPtr graphics, string text, float pixels, uint colour, RectF area)
    {
        if (GdipCreateFontFamilyFromName("Segoe UI", IntPtr.Zero, out IntPtr family) != 0)
            return;
        GdipCreateFont(family, pixels, 0, UnitPixel, out IntPtr font);
        GdipCreateStringFormat(0, 0, out IntPtr format);
        GdipSetStringFormatAlign(format, AlignCentre);
        GdipCreateSolidFill(colour, out IntPtr brush);
        GdipDrawString(graphics, text, text.Length, font, ref area, format, brush);
        GdipDeleteBrush(brush);
        GdipDeleteStringFormat(format);
        GdipDeleteFont(font);
        GdipDeleteFontFamily(family);
    }

    static void Check(int status)
    {
        if (status != 0)
            throw new InvalidOperationException($"GDI+ error {status}");
    }

    const uint WS_POPUP = 0x80000000;
    const uint WS_EX_TOPMOST = 0x8, WS_EX_TRANSPARENT = 0x20, WS_EX_TOOLWINDOW = 0x80, WS_EX_LAYERED = 0x80000, WS_EX_NOACTIVATE = 0x8000000;
    const uint SWP_NOSIZE = 0x1, SWP_NOMOVE = 0x2, SWP_NOZORDER = 0x4, SWP_NOACTIVATE = 0x10, SWP_SHOWWINDOW = 0x40;
    const uint WM_CLOSE = 0x10;
    const uint ULW_ALPHA = 2;
    const byte AC_SRC_ALPHA = 1;
    const int SM_CXSCREEN = 0, SM_CYSCREEN = 1;
    const int PixelFormat32bppPARGB = 0xE200B;
    const int SmoothingAntiAlias = 4, InterpolationHighQualityBicubic = 7, TextAntiAlias = 4, UnitPixel = 2, AlignCentre = 1;
    static readonly IntPtr PerMonitorV2 = -4;

    [StructLayout(LayoutKind.Sequential)] struct Point { public int X, Y; }
    [StructLayout(LayoutKind.Sequential)] struct Size { public int Width, Height; }
    [StructLayout(LayoutKind.Sequential)] struct RectF { public float X, Y, Width, Height; }
    [StructLayout(LayoutKind.Sequential)] struct Blend { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
    [StructLayout(LayoutKind.Sequential)] struct Message { public IntPtr Window; public uint Id; public IntPtr WParam, LParam; public uint Time; public Point Position; }
    [StructLayout(LayoutKind.Sequential)] struct GdiplusStartupInput { public uint Version; public IntPtr DebugCallback; public int NoBackgroundThread, NoExternalCodecs; }

    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")] static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
    [DllImport("user32.dll", EntryPoint = "CreateWindowExW", CharSet = CharSet.Unicode)]
    static extern IntPtr CreateWindowEx(uint exStyle, string className, string title, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr parameter);
    [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr window);
    [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")] static extern bool UpdateLayeredWindow(IntPtr window, IntPtr screen, ref Point position, ref Size size, IntPtr source, ref Point sourcePosition, uint colourKey, ref Blend blend, uint flags);
    [DllImport("user32.dll", EntryPoint = "GetMessageW")] static extern int GetMessage(out Message message, IntPtr window, uint first, uint last);
    [DllImport("user32.dll", EntryPoint = "DispatchMessageW")] static extern IntPtr DispatchMessage(ref Message message);
    [DllImport("user32.dll", EntryPoint = "PostMessageW")] static extern bool PostMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr item);
    [DllImport("shlwapi.dll")] static extern IntPtr SHCreateMemStream(byte[] data, uint length);
    [DllImport("gdiplus.dll")] static extern int GdiplusStartup(out IntPtr token, ref GdiplusStartupInput input, IntPtr output);
    [DllImport("gdiplus.dll")] static extern void GdiplusShutdown(IntPtr token);
    [DllImport("gdiplus.dll")] static extern int GdipCreateBitmapFromScan0(int width, int height, int stride, int format, IntPtr data, out IntPtr bitmap);
    [DllImport("gdiplus.dll")] static extern int GdipCreateBitmapFromStream(IntPtr stream, out IntPtr bitmap);
    [DllImport("gdiplus.dll")] static extern int GdipCreateHBITMAPFromBitmap(IntPtr bitmap, out IntPtr result, uint background);
    [DllImport("gdiplus.dll")] static extern int GdipDisposeImage(IntPtr image);
    [DllImport("gdiplus.dll")] static extern int GdipGetImageGraphicsContext(IntPtr image, out IntPtr graphics);
    [DllImport("gdiplus.dll")] static extern int GdipDeleteGraphics(IntPtr graphics);
    [DllImport("gdiplus.dll")] static extern int GdipSetSmoothingMode(IntPtr graphics, int mode);
    [DllImport("gdiplus.dll")] static extern int GdipSetInterpolationMode(IntPtr graphics, int mode);
    [DllImport("gdiplus.dll")] static extern int GdipSetTextRenderingHint(IntPtr graphics, int hint);
    [DllImport("gdiplus.dll")] static extern int GdipCreatePath(int fillMode, out IntPtr path);
    [DllImport("gdiplus.dll")] static extern int GdipAddPathArc(IntPtr path, float x, float y, float width, float height, float start, float sweep);
    [DllImport("gdiplus.dll")] static extern int GdipClosePathFigure(IntPtr path);
    [DllImport("gdiplus.dll")] static extern int GdipDeletePath(IntPtr path);
    [DllImport("gdiplus.dll")] static extern int GdipFillPath(IntPtr graphics, IntPtr brush, IntPtr path);
    [DllImport("gdiplus.dll")] static extern int GdipCreateSolidFill(uint colour, out IntPtr brush);
    [DllImport("gdiplus.dll")] static extern int GdipDeleteBrush(IntPtr brush);
    [DllImport("gdiplus.dll")] static extern int GdipDrawImageRect(IntPtr graphics, IntPtr image, float x, float y, float width, float height);
    [DllImport("gdiplus.dll", CharSet = CharSet.Unicode)] static extern int GdipCreateFontFamilyFromName(string name, IntPtr collection, out IntPtr family);
    [DllImport("gdiplus.dll")] static extern int GdipDeleteFontFamily(IntPtr family);
    [DllImport("gdiplus.dll")] static extern int GdipCreateFont(IntPtr family, float size, int style, int unit, out IntPtr font);
    [DllImport("gdiplus.dll")] static extern int GdipDeleteFont(IntPtr font);
    [DllImport("gdiplus.dll")] static extern int GdipCreateStringFormat(int attributes, ushort language, out IntPtr format);
    [DllImport("gdiplus.dll")] static extern int GdipSetStringFormatAlign(IntPtr format, int align);
    [DllImport("gdiplus.dll")] static extern int GdipDeleteStringFormat(IntPtr format);
    [DllImport("gdiplus.dll", CharSet = CharSet.Unicode)] static extern int GdipDrawString(IntPtr graphics, string text, int length, IntPtr font, ref RectF area, IntPtr format, IntPtr brush);
}
