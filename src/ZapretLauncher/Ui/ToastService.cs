using System.Collections.ObjectModel;
using System.Windows.Threading;

namespace ZapretLauncher.Ui;

public enum ToastKind { Info, Success, Warning, Error }

public record ToastMessage(string Text, ToastKind Kind);

/// <summary>
/// Small pop-up status bubbles ("clicked a button → done / failed with reason").
/// MainWindow subscribes and renders them in a corner overlay; no modal blocking.
/// </summary>
public static class ToastService
{
    public static event Action<ToastMessage>? Raised;

    public static void Show(string text, ToastKind kind = ToastKind.Info)
    {
        if (string.IsNullOrEmpty(text)) return;
        Raised?.Invoke(new ToastMessage(text, kind));
        Core.Logger.Info("toast", text);
    }

    public static void Success(string text) => Show(text, ToastKind.Success);
    public static void Warning(string text) => Show(text, ToastKind.Warning);
    public static void Error(string text) => Show(text, ToastKind.Error);
}

/// <summary>Per-VM toast view model (string Icon/Text bound by the host overlay).</summary>
public class ToastItem
{
    public string Text { get; init; } = "";
    public ToastKind Kind { get; init; }
    public string Glyph => Kind switch
    {
        ToastKind.Success => "\uE73E",
        ToastKind.Warning => "\uE7BA",
        ToastKind.Error => "\uEA39",
        _ => "\uE946",
    };
    public string BrushKey => Kind switch
    {
        ToastKind.Success => "Ok",
        ToastKind.Warning => "Warn",
        ToastKind.Error => "Err",
        _ => "Info",
    };
}

/// <summary>Host-side collection with auto-expiry timers.</summary>
public class ToastOverlay
{
    public ObservableCollection<ToastItem> Items { get; } = new();

    public void Attach()
    {
        ToastService.Raised += OnRaised;
    }

    private void OnRaised(ToastMessage msg)
    {
        var item = new ToastItem { Text = msg.Text, Kind = msg.Kind };
        var dispatcher = System.Windows.Application.Current?.Dispatcher ?? throw new InvalidOperationException("no dispatcher");
        dispatcher.BeginInvoke(() =>
        {
            Items.Insert(0, item);
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
            timer.Tick += (_, _) =>
            {
                timer.Stop();
                Items.Remove(item);
            };
            timer.Start();
            while (Items.Count > 4) Items.RemoveAt(Items.Count - 1);
        });
    }
}

/// <summary>Resolves a brush by resource key for toast glyphs (theme-switch safe enough).</summary>
public sealed class ToastBrushConverter : System.Windows.Data.IValueConverter
{
    public static readonly ToastBrushConverter Instance = new();

    public object Convert(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => System.Windows.Application.Current?.TryFindResource(value as string ?? "Info") as System.Windows.Media.Brush
           ?? System.Windows.Media.Brushes.White;

    public object ConvertBack(object value, Type targetType, object parameter, System.Globalization.CultureInfo culture)
        => throw new NotSupportedException();
}
