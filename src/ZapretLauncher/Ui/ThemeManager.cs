using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using ZapretLauncher.Core;

namespace ZapretLauncher.Ui;

/// <summary>
/// Theme switching + acrylic/glass backdrop:
/// Windows 11 → DWM system backdrop (acrylic transient window);
/// Windows 10 → SetWindowCompositionAttribute ACCENT_ENABLE_ACRYLICBLURBEHIND;
/// fallback → solid theme background.
/// </summary>
public static class ThemeManager
{
    private static readonly List<WeakReference<Window>> _windows = new();

    private static bool _dark = true;

    // ---- interop ----
    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

    [DllImport("dwmapi.dll")]
    private static extern int DwmExtendFrameIntoClientArea(IntPtr hwnd, ref MARGINS margins);

    [DllImport("user32.dll")]
    private static extern int SetWindowCompositionAttribute(IntPtr hwnd, ref WindowCompositionAttributeData data);

    [StructLayout(LayoutKind.Sequential)]
    private struct MARGINS { public int Left, Right, Top, Bottom; }

    [StructLayout(LayoutKind.Sequential)]
    private struct AccentPolicy
    {
        public int AccentState;
        public int AccentFlags;
        public uint GradientColor;
        public int AnimationId;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WindowCompositionAttributeData
    {
        public IntPtr Attribute;
        public IntPtr Data;
        public int SizeOfData;
    }

    private const int DWMWA_USE_IMMERSIVE_DARK_MODE = 20;
    private const int DWMWA_WINDOW_CORNER_PREFERENCE = 33;
    private const int DWMWA_SYSTEMBACKDROP_TYPE = 38;
    private const int DWMWCP_ROUND = 2;
    private const int DWMSBT_TRANSIENTWINDOW = 3; // acrylic

    private const int WCA_ACCENT_POLICY = 19;
    private const int ACCENT_ENABLE_ACRYLICBLURBEHIND = 4;

    // ---- theme ----

    public static string CurrentTheme => _dark ? "Dark" : "Light";

    public static void ApplyTheme(string theme)
    {
        _dark = !theme.Equals("Light", StringComparison.OrdinalIgnoreCase);
        var uri = new Uri($"Themes/{(_dark ? "Dark" : "Light")}.xaml", UriKind.Relative);
        var dict = new ResourceDictionary { Source = uri };
        var app = Application.Current;
        if (app != null)
        {
            if (app.Resources.MergedDictionaries.Count > 1)
                app.Resources.MergedDictionaries[1] = dict;
            else
                app.Resources.MergedDictionaries.Add(dict);

            foreach (var wr in _windows.ToList())
            {
                if (wr.TryGetTarget(out var win))
                {
                    try { ApplyBackdrop(win); } catch { }
                }
                else _windows.Remove(wr);
            }
        }
    }

    /// <summary>Attach acrylic backdrop + immersive dark mode; returns true if glass is active.</summary>
    public static bool ApplyBackdrop(Window window)
    {
        Register(window);
        var ok = false;
        try
        {
            var hwnd = new WindowInteropHelper(window).EnsureHandle();

            int dark = _dark ? 1 : 0;
            DwmSetWindowAttribute(hwnd, DWMWA_USE_IMMERSIVE_DARK_MODE, ref dark, sizeof(int));

            int corner = DWMWCP_ROUND;
            DwmSetWindowAttribute(hwnd, DWMWA_WINDOW_CORNER_PREFERENCE, ref corner, sizeof(int));

            var margins = new MARGINS { Left = -1, Right = -1, Top = -1, Bottom = -1 };
            DwmExtendFrameIntoClientArea(hwnd, ref margins);

            int backdrop = DWMSBT_TRANSIENTWINDOW;
            var hr = DwmSetWindowAttribute(hwnd, DWMWA_SYSTEMBACKDROP_TYPE, ref backdrop, sizeof(int));
            if (hr == 0)
            {
                ok = true; // Windows 11 acrylic
            }
            else
            {
                ok = ApplyAccent(hwnd); // Windows 10 acrylic fallback
            }

            window.Background = ok ? Brushes.Transparent : GetSolidBackground();
            window.InvalidateMeasure();
            window.InvalidateVisual();
        }
        catch
        {
            try { window.Background = GetSolidBackground(); } catch { }
            ok = false;
        }
        return ok;
    }

    private static bool ApplyAccent(IntPtr hwnd)
    {
        try
        {
            var gradient = _dark ? 0x99202020u : 0x99F9F6F3u;
            var policy = new AccentPolicy
            {
                AccentState = ACCENT_ENABLE_ACRYLICBLURBEHIND,
                AccentFlags = 2,
                GradientColor = gradient,
                AnimationId = 0,
            };
            var policyPtr = Marshal.AllocHGlobal(Marshal.SizeOf(policy));
            try
            {
                Marshal.StructureToPtr(policy, policyPtr, false);
                var data = new WindowCompositionAttributeData
                {
                    Attribute = (IntPtr)WCA_ACCENT_POLICY,
                    Data = policyPtr,
                    SizeOfData = Marshal.SizeOf(policy),
                };
                return SetWindowCompositionAttribute(hwnd, ref data) != 0;
            }
            finally
            {
                Marshal.FreeHGlobal(policyPtr);
            }
        }
        catch { return false; }
    }

    private static Brush GetSolidBackground()
    {
        try
        {
            if (Application.Current != null &&
                Application.Current.Resources.MergedDictionaries.Count > 1 &&
                Application.Current.Resources.MergedDictionaries[1]["BgSolid"] is Brush b)
                return b;
        }
        catch { }
        return _dark ? new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x21))
                     : new SolidColorBrush(Color.FromRgb(0xF4, 0xF5, 0xF7));
    }

    public static void Register(Window window)
    {
        if (!_windows.Any(w => w.TryGetTarget(out var t) && ReferenceEquals(t, window)))
            _windows.Add(new WeakReference<Window>(window));
    }

    public static void SetTheme(string theme)
    {
        AppSettings.Current.Theme = theme;
        AppSettings.Current.Save();
        ApplyTheme(theme);
    }

    public static void ToggleTheme() => SetTheme(_dark ? "Light" : "Dark");
}
