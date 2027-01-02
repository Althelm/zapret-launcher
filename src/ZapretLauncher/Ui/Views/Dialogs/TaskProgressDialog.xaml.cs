using System.ComponentModel;
using System.Windows;
using ZapretLauncher.Core;

namespace ZapretLauncher.Ui;

/// <summary>Non-blocking progress window used during update/install operations.</summary>
public partial class TaskProgressDialog : Window
{
    private bool _allowClose;

    private static readonly Dictionary<string, string> PhaseKeys = new()
    {
        ["resolve"] = "dash.action.checkUpdates",
        ["download"] = "install.downloading",
        ["extract"] = "install.extracting",
        ["copy"] = "install.preserving",
        ["backup"] = "upd.backup",
        ["stop"] = "upd.stopService",
        ["replace"] = "upd.replace",
        ["restore"] = "upd.restore",
        ["done"] = "upd.done",
    };

    public TaskProgressDialog(string title)
    {
        InitializeComponent();
        TitleText.Text = title;
        ThemeManager.ApplyBackdrop(this);
        MouseLeftButtonDown += (_, _) => { try { DragMove(); } catch { } };
    }

    public void Update(string phase, int percent)
    {
        try
        {
            var key = PhaseKeys.TryGetValue(phase, out var k) ? k : null;
            var text = key != null ? Loc.Instance[key] : phase;
            if (phase == "download" || phase == "extract")
            {
                if (percent > 0 && percent < 100)
                    text = Loc.Instance.T(phase == "download" ? "install.downloading" : "install.extracting", percent);
            }
            PhaseText.Text = text;
            if (percent >= 0)
            {
                Bar.IsIndeterminate = false;
                Bar.Value = percent;
            }
            else Bar.IsIndeterminate = true;
        }
        catch { }
    }

    public void Finish(string message)
    {
        try
        {
            Bar.IsIndeterminate = false;
            Bar.Value = 100;
            DoneText.Text = message;
            DoneText.Visibility = Visibility.Visible;
            BtnClose.Visibility = Visibility.Visible;
            _allowClose = true;
        }
        catch { }
    }

    public void AllowClose() => _allowClose = true;

    private void OnClose(object sender, RoutedEventArgs e) => Close();

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (!_allowClose) e.Cancel = true;
    }
}
