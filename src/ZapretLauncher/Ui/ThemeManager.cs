using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using ZapretLauncher.Core;

namespace ZapretLauncher.Ui;

    /// <summary>Theme switching + acrylic/glass backdrop:
    /// Windows 11 → DWM system backdrop (acrylic transient window);
    /// Windows 10 → SetWindowCompositionAttribute ACCENT_ENABLE_ACRYLICBLURBEHIND;
    /// fallback → solid theme background.
    /// Theme dictionaries are loaded via absolute component pack URIs with a
    /// code-built fallback so the UI always renders even if URI lookup fails.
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
        var dict = LoadThemeDictionary(_dark ? "Dark" : "Light") ?? BuiltInResources(_dark);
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

    /// <summary>Theme XAML files live in Ui/Themes — the pack URI must include the Ui/ folder.</summary>
    private static ResourceDictionary? LoadThemeDictionary(string theme)
    {
        var assemblyName = typeof(ThemeManager).Assembly.GetName().Name;
        var candidates = new[]
        {
            $"pack://application:,,,/{assemblyName};component/Ui/Themes/{theme}.xaml",
            $"pack://application:,,,/{assemblyName};component/Ui/Themes/{theme.ToLowerInvariant()}.xaml",
        };
        foreach (var u in candidates.Distinct())
        {
            try
            {
                var d = new ResourceDictionary { Source = new Uri(u, UriKind.Absolute) };
                if (d.Count > 0)
                {
                    CrashReporter.Log("theme", $"loaded '{u}' ({d.Count} keys)");
                    return d;
                }
            }
            catch (Exception ex)
            {
                CrashReporter.Report(ex, $"theme.load:{u}");
            }
        }
        CrashReporter.Log("theme", "URI lookup failed - using built-in code theme");
        return null;
    }

    /// <summary>Last-resort theme built in code (no pack URIs involved at all).</summary>
    private static ResourceDictionary BuiltInResources(bool dark)
    {
        var d = new ResourceDictionary();
        void B(string key, string hex)
        {
            var brush = new System.Windows.Media.SolidColorBrush(
                (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex));
            d[key] = brush;
        }
        if (dark)
        {
            B("BgSolid", "#1C1C21"); B("CardBg", "#A8202028"); B("CardBgSolid", "#24242B");
            B("CardHover", "#C0303038"); B("SidebarBg", "#70161619"); B("Stroke", "#3C3C46");
            B("StrokeSoft", "#2E2E36"); B("Fg0", "#F2F3F7"); B("Fg1", "#B8BAC4"); B("Fg2", "#82848E");
            B("Accent", "#4CC38A"); B("AccentDim", "#2E8A63"); B("AccentFg", "#0B0F0C");
            B("Ok", "#4CC38A"); B("Warn", "#F5C451"); B("Err", "#F26D6D"); B("Info", "#58C7F3");
            B("ChipBg", "#33333D"); B("NavActive", "#3D3D47"); B("BtnBg", "#33333D");
            B("BtnHover", "#3E3E49"); B("BtnPressed", "#2A2A33");
            B("PrimaryBtnBg", "#4CC38A"); B("PrimaryBtnHover", "#5BD49A"); B("PrimaryBtnPressed", "#3AA877");
            B("DangerBtnBg", "#8C3B3B"); B("DangerBtnHover", "#A34A4A");
            B("InputBg", "#26262E"); B("InputFg", "#E8EAF0"); B("ShadowColor", "#000000");
        }
        else
        {
            B("BgSolid", "#F4F5F7"); B("CardBg", "#C8FFFFFF"); B("CardBgSolid", "#FFFFFF");
            B("CardHover", "#E8FFFFFF"); B("SidebarBg", "#88F2F3F6"); B("Stroke", "#D9DBE0");
            B("StrokeSoft", "#E6E8EC"); B("Fg0", "#1A1B1F"); B("Fg1", "#4A4C55"); B("Fg2", "#8A8C95");
            B("Accent", "#22A06B"); B("AccentDim", "#8FD8B9"); B("AccentFg", "#FFFFFF");
            B("Ok", "#22A06B"); B("Warn", "#C79530"); B("Err", "#D64545"); B("Info", "#2E8FC2");
            B("ChipBg", "#EBEDEF"); B("NavActive", "#E4E5E8"); B("BtnBg", "#ECEDEF");
            B("BtnHover", "#E0E2E6"); B("BtnPressed", "#F3F4F6");
            B("PrimaryBtnBg", "#22A06B"); B("PrimaryBtnHover", "#2BB27A"); B("PrimaryBtnPressed", "#1C8F5D");
            B("DangerBtnBg", "#D64545"); B("DangerBtnHover", "#E05555");
            B("InputBg", "#FFFFFF"); B("InputFg", "#22242A"); B("ShadowColor", "#3A4653");
        }
        return d;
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
