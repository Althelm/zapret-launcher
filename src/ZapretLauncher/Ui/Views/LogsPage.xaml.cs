using System.Collections.Specialized;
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
    private bool _follow = true;
    private INotifyCollectionChanged? _subscribed;

    public LogsPage()
    {
        InitializeComponent();
        DataContextChanged += OnDataContextChanged;
        Unloaded += (_, _) => Unsubscribe();
    }

    private void OnDataContextChanged(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (e.NewValue is MainViewModel vm)
        {
            _vm = vm;
            _view = CollectionViewSource.GetDefaultView(vm.Logs);
            LogList.ItemsSource = _view;
            vm.PropertyChanged += OnVmPropertyChanged;
            Subscribe(vm.Logs);
        }
    }

    private void Subscribe(System.Collections.ObjectModel.ObservableCollection<Logger.Entry> entries)
    {
        if (ReferenceEquals(_subscribed, entries)) return;
        Unsubscribe();
        entries.CollectionChanged += OnEntriesChanged;
        _subscribed = entries;
    }

    private void Unsubscribe()
    {
        if (_subscribed != null)
        {
            _subscribed.CollectionChanged -= OnEntriesChanged;
            _subscribed = null;
        }
    }

    private void OnEntriesChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (!_follow || e.Action != NotifyCollectionChangedAction.Insert) return;
        // newest entry is inserted at index 0 — keep the viewport pinned to it
        if (LogList.Items.Count > 0)
            LogList.ScrollIntoView(LogList.Items[0]);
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
        else if (e.PropertyName == nameof(MainViewModel.FollowLogs) && _vm != null)
        {
            _follow = _vm.FollowLogs;
        }
    }
}
