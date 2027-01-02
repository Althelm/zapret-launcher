using System.Globalization;
using System.Windows;
using System.Windows.Data;
using ZapretLauncher.Core;

namespace ZapretLauncher.Ui;

/// <summary>Localizes string keys via Loc (two-way not needed).</summary>
public class LocConverter : IValueConverter
{
    public static LocConverter Instance { get; } = new LocConverter();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var key = parameter as string ?? value as string ?? "";
        return Loc.Instance[key];
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public class NullToVisibilityConverter : IValueConverter
{
    public static NullToVisibilityConverter Instance { get; } = new NullToVisibilityConverter();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => string.IsNullOrEmpty(value as string) ? Visibility.Collapsed : Visibility.Visible;

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public class BoolToVisibilityConverter : IValueConverter
{
    public static BoolToVisibilityConverter Instance { get; } = new BoolToVisibilityConverter();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        bool b = value is bool bo && bo;
        bool invert = parameter is string s && (s == "invert" || s == "!");
        if (invert) b = !b;
        return b ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>Severity → brush (DiagnosticItem.Severity / TestDetailRow.Kind / LogSeverity).</summary>
public class StatusBrushConverter : IValueConverter
{
    public static StatusBrushConverter Instance { get; } = new StatusBrushConverter();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var res = Application.Current?.Resources;
        if (res == null) return System.Windows.Media.Brushes.Gray;
        string key;
        if (value is DiagSeverity sev)
            key = sev switch
            {
                DiagSeverity.Ok => "Ok",
                DiagSeverity.Info => "Info",
                DiagSeverity.Warn => "Warn",
                _ => "Err",
            };
        else if (value is LogSeverity ls)
            key = ls switch
            {
                LogSeverity.Ok => "Ok",
                LogSeverity.Warn => "Warn",
                LogSeverity.Error => "Err",
                _ => "Fg1",
            };
        else if (value is string s)
            key = s switch
            {
                "ok" => "Ok",
                "warn" => "Warn",
                "err" => "Err",
                "info" => "Info",
                "OK" => "Ok",
                "Timeout" => "Warn",
                "UNSUPPORTED" or "LIKELY_BLOCKED" => "Warn",
                "FAIL" or "ERROR" or "SSL" => "Err",
                _ => "Fg1",
            };
        else key = "Fg1";
        return res.Contains(key) ? (System.Windows.Media.Brush)res[key] : System.Windows.Media.Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

/// <summary>DiagnosticItem severity → glyph for icon.</summary>
public class SeverityGlyphConverter : IValueConverter
{
    public static SeverityGlyphConverter Instance { get; } = new SeverityGlyphConverter();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
        => value switch
        {
            DiagSeverity.Ok => "\uE73E",   // checkmark
            DiagSeverity.Info => "\uE946", // info
            DiagSeverity.Warn => "\uE7BA", // warning
            _ => "\uE783",                 // error
        };

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}

public class FormatStringConverter : IValueConverter
{
    public static FormatStringConverter Instance { get; } = new FormatStringConverter();

    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        try { return string.Format(culture, parameter as string ?? "{0}", value); }
        catch { return value?.ToString() ?? ""; }
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
        => Binding.DoNothing;
}
