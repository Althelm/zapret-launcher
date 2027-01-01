using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using ZapretLauncher.Core;

namespace ZapretLauncher.Ui;

public partial class LogsPage : UserControl
{
    private ICollectionView? _view;
    private MainViewModel? _vm;

    public LogsPage()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is MainViewModel vm)
        {
            _vm = vm;
            _view = CollectionViewSource.GetDefaultView(vm.Logs);
            LogList.ItemsSource = _view;
            vm.PropertyChanged += OnVmPropertyChanged;
        }
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainViewModel.LogFilterIndex) && _view != null && _vm != null)
        {
            int idx = _vm.LogFilterIndex;
            _view.Filter = o => idx switch
            {
                1 => o is Logger.Entry en && (en.Severity == LogSeverity.Ok || en.Severity == LogSeverity.Info),
                2 => o is Logger.Entry w && w.Severity == LogSeverity.Warn,
                3 => o is Logger.Entry er && er.Severity == LogSeverity.Error,
                _ => true,
            };
            _view.Refresh();
        }
    }
}
