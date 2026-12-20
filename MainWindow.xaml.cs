using System.Collections.Specialized;
using System.Windows;
using System.Windows.Threading;
using VeriMarkManager.Services;
using VeriMarkManager.ViewModels;

namespace VeriMarkManager;

public partial class MainWindow : Window
{
    private readonly MainViewModel _vm;

    public MainWindow() : this(ThemeService.LoadSettings())
    {
    }

    public MainWindow(AppSettings settings)
    {
        InitializeComponent();
        _vm = new MainViewModel(settings, mode => ThemeService.ApplyTheme(mode, this));
        DataContext = _vm;

        _vm.Logs.CollectionChanged += OnLogsChanged;

        SourceInitialized += (_, _) =>
            ThemeService.ApplyWindowTitleBarTheme(this, ThemeService.ResolveIsLight(_vm.ThemeMode));

        Loaded += async (_, _) =>
            await _vm.RefreshAllAsync(includeChipQuery: _vm.AutoCheckChipOnStart);
    }

    private void OnLogsChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Add)
        {
            Dispatcher.BeginInvoke(DispatcherPriority.Background, () =>
            {
                if (LogList.Items.Count > 0)
                {
                    LogList.ScrollIntoView(LogList.Items[^1]);
                }
            });
        }
    }
}
