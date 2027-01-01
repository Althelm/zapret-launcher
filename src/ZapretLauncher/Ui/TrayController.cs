using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Forms;
using ZapretLauncher.Core;
using WF = System.Windows.Forms;

namespace ZapretLauncher.Ui;

/// <summary>System tray icon + context menu (WinForms NotifyIcon hosted in WPF app).</summary>
public class TrayController : IDisposable
{
    private NotifyIcon? _icon;

    public event Action? OpenRequested;

    public void Initialize()
    {
        if (_icon != null) return;

        _icon = new NotifyIcon
        {
            Text = Loc.Instance.T("app.name"),
            Visible = true,
        };
        _icon.Icon = LoadIcon();
        _icon.DoubleClick += (_, _) => OpenRequested?.Invoke();

        var menu = new ContextMenuStrip();

        var openItem = new ToolStripMenuItem(Loc.Instance.T("tray.open"));
        openItem.Font = new Font(openItem.Font, System.Drawing.FontStyle.Bold);
        openItem.Click += (_, _) => OpenRequested?.Invoke();
        menu.Items.Add(openItem);

        var checkItem = new ToolStripMenuItem(Loc.Instance.T("tray.checkUpdates"));
        checkItem.Click += async (_, _) =>
        {
            try
            {
                var (found, remote, local) = await ZapretUpdater.CheckForUpdateAsync();
                if (found)
                    WF.MessageBox.Show(Loc.Instance.T("dash.updateBanner", remote, local),
                        Loc.Instance.T("upd.title"), WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Information);
                else
                    WF.MessageBox.Show(Loc.Instance.T("dash.noUpdates", local),
                        Loc.Instance.T("app.name"), WF.MessageBoxButtons.OK, WF.MessageBoxIcon.Information);
            }
            catch (Exception ex) { Logger.Error("tray.update", ex); }
        };
        menu.Items.Add(checkItem);
        menu.Items.Add(new ToolStripSeparator());

        var exitItem = new ToolStripMenuItem(Loc.Instance.T("tray.exit"));
        exitItem.Click += (_, _) => ExitApplication();
        menu.Items.Add(exitItem);

        _icon.ContextMenuStrip = menu;

        Loc.LanguageChanged += () =>
        {
            try
            {
                if (_icon != null)
                {
                    _icon.Text = Loc.Instance.T("app.name");
                    openItem.Text = Loc.Instance.T("tray.open");
                    checkItem.Text = Loc.Instance.T("tray.checkUpdates");
                    exitItem.Text = Loc.Instance.T("tray.exit");
                }
            }
            catch { }
        };
    }

    public static void ExitApplication()
    {
        var app = System.Windows.Application.Current;
        if (app != null)
        {
            try
            {
                foreach (Window w in app.Windows.OfType<Window>().ToList())
                    w.Close();
            }
            catch { }
            app.Shutdown();
        }
    }

    private Icon LoadIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/Assets/icon.png");
            var resource = System.Windows.Application.GetResourceStream(uri);
            if (resource != null)
            {
                using var bmp = new Bitmap(resource.Stream);
                return Icon.FromHandle(bmp.GetHicon());
            }
        }
        catch { }
        try { return Icon.ExtractAssociatedIcon(Environment.ProcessPath ?? "app.exe") ?? SystemIcons.Application; }
        catch { return SystemIcons.Application; }
    }

    public void Dispose()
    {
        if (_icon != null)
        {
            _icon.Visible = false;
            _icon.Dispose();
            _icon = null;
        }
    }
}
