using System.Windows;
using ZapretLauncher.Ui;

namespace ZapretLauncher.Ui;

public partial class MessageDialog : Window
{
    public bool Result { get; private set; }

    public MessageDialog(string title, string message, string yesText, string noText)
    {
        InitializeComponent();
        TitleText.Text = title;
        MessageText.Text = message;
        BtnYes.Content = yesText;
        BtnNo.Content = noText;
        BtnNo.Visibility = string.IsNullOrEmpty(noText) ? Visibility.Collapsed : Visibility.Visible;
        IconGlyph.Text = "\uE7BA"; // shield/info glyph
        ThemeManager.ApplyBackdrop(this);
        MouseLeftButtonDown += (_, _) => { try { DragMove(); } catch { } };
    }

    private void OnYes(object sender, RoutedEventArgs e)
    {
        Result = true;
        DialogResult = true;
    }

    private void OnNo(object sender, RoutedEventArgs e)
    {
        Result = false;
        DialogResult = false;
    }
}
