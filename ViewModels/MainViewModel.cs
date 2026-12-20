using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Security.Principal;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using VeriMarkManager.Models;
using VeriMarkManager.Services;

namespace VeriMarkManager.ViewModels;

public sealed class RelayCommand : ICommand
{
    private readonly Action<object?> _execute;
    private readonly Func<object?, bool>? _canExecute;

    public RelayCommand(Action<object?> execute, Func<object?, bool>? canExecute = null)
    {
        _execute = execute;
        _canExecute = canExecute;
    }

    public bool CanExecute(object? parameter) => _canExecute?.Invoke(parameter) ?? true;
    public void Execute(object? parameter) => _execute(parameter);
    public event EventHandler? CanExecuteChanged
    {
        add => CommandManager.RequerySuggested += value;
        remove => CommandManager.RequerySuggested -= value;
    }
}

public sealed class MainViewModel : INotifyPropertyChanged
{
    private readonly DeviceDiscoveryService _discovery = new();
    private readonly WbioServiceController _wbioController = new();
    private readonly WinBioService _winBio;
    private readonly SynapticsIoctlService _ioctl;
    private readonly AppSettings _settings;
    private readonly Action<AppThemeMode>? _onThemeChanged;

    private CancellationTokenSource? _identifyCts;

    private string _activePage = "Overview";
    private AppThemeMode _themeMode = AppThemeMode.System;
    private bool _autoCheckChipOnStart = true;

    private BiometricDeviceInfo? _selectedDevice;
    private bool _isBusy;
    private bool _isIdentifying;
    private string _busyMessage = string.Empty;
    private string _wbioStatusText = "Unbekannt";
    private string _windowsHelloCountText = "—";
    private string _chipCountText = "—";
    private string _chipCountDetail = "Noch nicht abgefragt";
    private Brush _chipCountBrush = new SolidColorBrush(Color.FromRgb(0x9A, 0xA8, 0xBC));
    private string _alertBannerText = string.Empty;
    private bool _showAlertBanner;
    private bool _isExpertConfirmed;
    private string _expertConfirmText = string.Empty;
    private string _identifyStatusText = string.Empty;
    private bool _isAdmin;

    public event PropertyChangedEventHandler? PropertyChanged;

    public string ActivePage
    {
        get => _activePage;
        set
        {
            if (SetField(ref _activePage, value))
            {
                OnPropertyChanged(nameof(IsOverviewPage));
                OnPropertyChanged(nameof(IsFingersPage));
                OnPropertyChanged(nameof(IsResetPage));
                OnPropertyChanged(nameof(IsLogPage));
                OnPropertyChanged(nameof(IsSettingsPage));
            }
        }
    }

    public bool IsOverviewPage { get => ActivePage == "Overview"; set { if (value) ActivePage = "Overview"; } }
    public bool IsFingersPage { get => ActivePage == "Fingers"; set { if (value) ActivePage = "Fingers"; } }
    public bool IsResetPage { get => ActivePage == "Reset"; set { if (value) ActivePage = "Reset"; } }
    public bool IsLogPage { get => ActivePage == "Log"; set { if (value) ActivePage = "Log"; } }
    public bool IsSettingsPage { get => ActivePage == "Settings"; set { if (value) ActivePage = "Settings"; } }

    public AppThemeMode ThemeMode
    {
        get => _themeMode;
        set
        {
            if (SetField(ref _themeMode, value))
            {
                _settings.Theme = value;
                ThemeService.SaveSettings(_settings);
                _onThemeChanged?.Invoke(value);
                OnPropertyChanged(nameof(IsLightTheme));
                OnPropertyChanged(nameof(IsDarkTheme));
                OnPropertyChanged(nameof(IsSystemTheme));
                OnPropertyChanged(nameof(CurrentThemeLabel));
            }
        }
    }

    public bool IsLightTheme { get => ThemeMode == AppThemeMode.Light; set { if (value) ThemeMode = AppThemeMode.Light; } }
    public bool IsDarkTheme { get => ThemeMode == AppThemeMode.Dark; set { if (value) ThemeMode = AppThemeMode.Dark; } }
    public bool IsSystemTheme { get => ThemeMode == AppThemeMode.System; set { if (value) ThemeMode = AppThemeMode.System; } }

    public string CurrentThemeLabel => ThemeMode switch
    {
        AppThemeMode.Light => "Hell",
        AppThemeMode.Dark => "Dunkel",
        _ => $"System ({(ThemeService.IsSystemLightTheme() ? "Hell" : "Dunkel")})"
    };

    public bool AutoCheckChipOnStart
    {
        get => _autoCheckChipOnStart;
        set
        {
            if (SetField(ref _autoCheckChipOnStart, value))
            {
                _settings.AutoCheckChipOnStart = value;
                ThemeService.SaveSettings(_settings);
            }
        }
    }

    public string AppVersion { get; } = ResolveAppVersion();

    private static string ResolveAppVersion()
    {
        var v = Assembly.GetExecutingAssembly().GetName().Version;
        return v is not null ? $"{v.Major}.{v.Minor}.{v.Build}" : "1.1.0";
    }

    public ObservableCollection<BiometricDeviceInfo> Devices { get; } = new();
    public ObservableCollection<EnrolledFingerItem> EnrolledFingers { get; } = new();
    public ObservableCollection<LogEntry> Logs { get; } = new();

    public BiometricDeviceInfo? SelectedDevice
    {
        get => _selectedDevice;
        set
        {
            if (SetField(ref _selectedDevice, value))
            {
                OnPropertyChanged(nameof(HasDevice));
                OnPropertyChanged(nameof(SupportsSyna123));
                OnPropertyChanged(nameof(CompatibilityBadgeText));
                OnPropertyChanged(nameof(CompatibilityBadgeBrush));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public bool HasDevice => SelectedDevice is not null;
    public bool SupportsSyna123 => SelectedDevice?.SupportsSyna123Ioctls == true;

    public bool IsAdmin
    {
        get => _isAdmin;
        private set => SetField(ref _isAdmin, value);
    }

    public bool IsBusy
    {
        get => _isBusy;
        private set
        {
            if (SetField(ref _isBusy, value))
                CommandManager.InvalidateRequerySuggested();
        }
    }

    public bool IsIdentifying
    {
        get => _isIdentifying;
        private set
        {
            if (SetField(ref _isIdentifying, value))
            {
                OnPropertyChanged(nameof(IdentifyButtonText));
                CommandManager.InvalidateRequerySuggested();
            }
        }
    }

    public string IdentifyButtonText => IsIdentifying ? "Test abbrechen" : "Finger testen";

    public string BusyMessage
    {
        get => _busyMessage;
        private set => SetField(ref _busyMessage, value);
    }

    public string WbioStatusText
    {
        get => _wbioStatusText;
        private set => SetField(ref _wbioStatusText, value);
    }

    public string WindowsHelloCountText
    {
        get => _windowsHelloCountText;
        private set => SetField(ref _windowsHelloCountText, value);
    }

    public string ChipCountText
    {
        get => _chipCountText;
        private set => SetField(ref _chipCountText, value);
    }

    public string ChipCountDetail
    {
        get => _chipCountDetail;
        private set => SetField(ref _chipCountDetail, value);
    }

    public Brush ChipCountBrush
    {
        get => _chipCountBrush;
        private set => SetField(ref _chipCountBrush, value);
    }

    public string AlertBannerText
    {
        get => _alertBannerText;
        private set => SetField(ref _alertBannerText, value);
    }

    public bool ShowAlertBanner
    {
        get => _showAlertBanner;
        private set => SetField(ref _showAlertBanner, value);
    }

    public bool IsExpertConfirmed
    {
        get => _isExpertConfirmed;
        set
        {
            if (SetField(ref _isExpertConfirmed, value))
                OnPropertyChanged(nameof(CanRunOwnershipReset));
        }
    }

    public string ExpertConfirmText
    {
        get => _expertConfirmText;
        set
        {
            if (SetField(ref _expertConfirmText, value))
                OnPropertyChanged(nameof(CanRunOwnershipReset));
        }
    }

    public bool CanRunOwnershipReset =>
        !IsBusy && SupportsSyna123 && IsExpertConfirmed &&
        string.Equals(ExpertConfirmText.Trim(), "RESET", StringComparison.Ordinal);

    public string IdentifyStatusText
    {
        get => _identifyStatusText;
        private set => SetField(ref _identifyStatusText, value);
    }

    public string CompatibilityBadgeText => SelectedDevice switch
    {
        null => "Kein Gerät erkannt",
        { SupportsSyna123Ioctls: true } => "VeriMark IT · Voll unterstützt",
        _ => "Nur WinBio-Standardmodus"
    };

    public Brush CompatibilityBadgeBrush => SelectedDevice switch
    {
        null => new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44)),
        { SupportsSyna123Ioctls: true } => new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E)),
        _ => new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B))
    };

    public ICommand RefreshCommand { get; }
    public ICommand DeepCheckChipCommand { get; }
    public ICommand EraseDatabaseCommand { get; }
    public ICommand SoftResetCommand { get; }
    public ICommand ResetOwnershipCommand { get; }
    public ICommand DeleteFingerCommand { get; }
    public ICommand IdentifyCommand { get; }
    public ICommand OpenWindowsHelloCommand { get; }
    public ICommand CopyLogCommand { get; }
    public ICommand ClearLogCommand { get; }
    public ICommand NavigateCommand { get; }

    public MainViewModel(AppSettings? settings = null, Action<AppThemeMode>? onThemeChanged = null)
    {
        _settings = settings ?? ThemeService.LoadSettings();
        _onThemeChanged = onThemeChanged;
        _themeMode = _settings.Theme;
        _autoCheckChipOnStart = _settings.AutoCheckChipOnStart;

        _winBio = new WinBioService(Log);
        _ioctl = new SynapticsIoctlService(_wbioController, Log);

        using var id = WindowsIdentity.GetCurrent();
        IsAdmin = new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);

        RefreshCommand = new RelayCommand(_ => _ = RefreshAllAsync(includeChipQuery: true), _ => !IsBusy);
        DeepCheckChipCommand = new RelayCommand(_ => _ = QueryChipCountOnlyAsync(), _ => !IsBusy && SupportsSyna123);
        EraseDatabaseCommand = new RelayCommand(_ => _ = EraseDatabaseAsync(), _ => !IsBusy && SupportsSyna123);
        SoftResetCommand = new RelayCommand(_ => _ = SoftResetAsync(), _ => !IsBusy && HasDevice);
        ResetOwnershipCommand = new RelayCommand(_ => _ = ResetOwnershipAsync(), _ => CanRunOwnershipReset);
        DeleteFingerCommand = new RelayCommand(p => _ = DeleteFingerAsync(p as EnrolledFingerItem), _ => !IsBusy && HasDevice);
        IdentifyCommand = new RelayCommand(_ => ToggleIdentify(), _ => !IsBusy && HasDevice);
        OpenWindowsHelloCommand = new RelayCommand(_ => OpenWindowsHello());
        CopyLogCommand = new RelayCommand(_ => CopyLog());
        ClearLogCommand = new RelayCommand(_ => Logs.Clear());
        NavigateCommand = new RelayCommand(p => { if (p is string page) ActivePage = page; });

        Log(LogLevel.Info, IsAdmin
            ? $"VeriMark Manager v{AppVersion} gestartet (Administratorrechte aktiv)."
            : $"WARNUNG: VeriMark Manager v{AppVersion} läuft ohne Administratorrechte – direkte Treiber-IOCTLs sind gesperrt.");
    }

    public async Task RefreshAllAsync(bool includeChipQuery)
    {
        if (IsBusy) return;
        SetBusy(true, "Suche Fingerabdruckleser & lese Status…");
        ShowAlertBanner = false;
        AlertBannerText = string.Empty;

        try
        {
            var found = await Task.Run(() => _discovery.EnumerateReaders());
            Devices.Clear();
            foreach (var d in found)
                Devices.Add(d);

            SelectedDevice = Devices.FirstOrDefault();

            if (SelectedDevice is null)
            {
                WbioStatusText = _wbioController.GetStatus().text;
                WindowsHelloCountText = "—";
                ChipCountText = "—";
                ChipCountDetail = "Kein Biometrie-Gerät angeschlossen";
                Log(LogLevel.Warning, "Kein Biometrie-Gerät (GUID_DEVINTERFACE_BIOMETRIC_READER) gefunden.");
                return;
            }

            Log(LogLevel.Info, $"Gerät erkannt: {SelectedDevice.DisplayName} ({SelectedDevice.VidPid}), Treiber {SelectedDevice.DriverVersion} ({SelectedDevice.DriverInf}).");
            Log(LogLevel.Debug, $"DevicePath: {SelectedDevice.DevicePath}");

            // WbioSrvc für WinBio-Abfragen starten
            var (startOk, startMsg) = await Task.Run(() => _wbioController.EnsureStarted());
            Log(startOk ? LogLevel.Debug : LogLevel.Warning, startMsg);
            WbioStatusText = _wbioController.GetStatus().text;

            // WinBio-Units & aktuelle Enrollments auslesen
            await RefreshWinBioDataAsync(SelectedDevice);

            // Direkte On-Chip-Prüfung (nur lesend!)
            if (includeChipQuery && SelectedDevice.SupportsSyna123Ioctls)
            {
                BusyMessage = "Frage reale Template-Anzahl direkt im Stick-Flash ab…";
                await QueryChipCountInternalAsync(SelectedDevice);
            }
            else if (!SelectedDevice.SupportsSyna123Ioctls)
            {
                ChipCountText = "n/v";
                ChipCountDetail = "Nur für VeriMark IT (kensington-123)";
            }

            WbioStatusText = _wbioController.GetStatus().text;
        }
        catch (Exception ex)
        {
            Log(LogLevel.Error, $"Fehler beim Aktualisieren: {ex.Message}");
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task RefreshWinBioDataAsync(BiometricDeviceInfo device)
    {
        var (units, dbs) = await Task.Run(() => (_winBio.EnumUnits(), _winBio.EnumDatabases()));

        var matchedUnit = units.FirstOrDefault(u =>
            !string.IsNullOrEmpty(u.DeviceInstanceId) &&
            u.DeviceInstanceId.Equals(device.InstanceId, StringComparison.OrdinalIgnoreCase));

        if (matchedUnit.UnitId != 0)
        {
            device.WinBioUnitId = matchedUnit.UnitId;
            device.FirmwareVersion = matchedUnit.FirmwareVersion.ToString();
            Log(LogLevel.Debug, $"WinBio Unit #{matchedUnit.UnitId} zugeordnet (Firmware {device.FirmwareVersion}).");
        }
        else if (units.Count > 0)
        {
            device.WinBioUnitId = units[0].UnitId;
            device.FirmwareVersion = units[0].FirmwareVersion.ToString();
            Log(LogLevel.Debug, $"WinBio Unit #{units[0].UnitId} (Fallback) zugeordnet.");
        }

        foreach (var db in dbs)
        {
            if (db.DatabaseId == new Guid("625AC644-29F2-4D93-B26B-96E97C4C35B1") ||
                db.DatabaseId == new Guid("11CF5CC2-432D-4A2D-968D-B85FC3D163AB"))
            {
                Log(LogLevel.Debug, $"WinBio DB {db.DatabaseId}: Attr=0x{db.Attributes:X}, lokale .DAT vorhanden={db.FileExists}");
            }
        }

        EnrolledFingers.Clear();
        if (device.WinBioUnitId.HasValue)
        {
            var (items, err) = await Task.Run(() => _winBio.EnumCurrentUserEnrollments(device.WinBioUnitId.Value));
            foreach (var item in items)
                EnrolledFingers.Add(item);

            WindowsHelloCountText = items.Count.ToString();
            if (err is null)
                Log(LogLevel.Info, $"Windows Hello sieht für dein Konto: {items.Count} Fingerabdruck/Fingerabdrücke.");
        }
        else
        {
            WindowsHelloCountText = "—";
        }
    }

    private async Task QueryChipCountOnlyAsync()
    {
        if (SelectedDevice is null || IsBusy) return;
        SetBusy(true, "Frage Stick-Speicher direkt ab (0x0044202C)…");
        try
        {
            await QueryChipCountInternalAsync(SelectedDevice);
            WbioStatusText = _wbioController.GetStatus().text;
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task QueryChipCountInternalAsync(BiometricDeviceInfo device)
    {
        var chip = await Task.Run(() => _ioctl.GetAllRecordsCount(device));
        UpdateChipDisplay(chip);
    }

    private void UpdateChipDisplay(ChipCountResult chip)
    {
        if (!chip.Success)
        {
            ChipCountText = "Fehler";
            ChipCountDetail = chip.ErrorMessage;
            ChipCountBrush = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
            return;
        }

        if (chip.RecordCount.HasValue)
        {
            int count = chip.RecordCount.Value;
            ChipCountText = $"{count} / 10";
            ChipCountDetail = $"HEX: {chip.RawHex}";

            int winCount = EnrolledFingers.Count;
            if (count >= 10)
            {
                ChipCountBrush = new SolidColorBrush(Color.FromRgb(0xEF, 0x44, 0x44));
                AlertBannerText = $"Der interne Speicher des Sticks ist voll ({count}/10 Templates). Klicke auf „Datenbank zurücksetzen“, um alle (auch verwaiste) Fingerabdrücke sicher zu löschen.";
                ShowAlertBanner = true;
            }
            else if (count > winCount)
            {
                ChipCountBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
                AlertBannerText = $"Diskrepanz erkannt: Windows Hello zeigt {winCount} Finger, aber im Stick-Flash sind {count} Templates gespeichert (verwaiste Einträge).";
                ShowAlertBanner = true;
            }
            else
            {
                ChipCountBrush = new SolidColorBrush(Color.FromRgb(0x22, 0xC5, 0x5E));
                ShowAlertBanner = false;
            }
        }
        else
        {
            ChipCountText = "Siehe Log";
            ChipCountDetail = chip.Summary;
            ChipCountBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0x9E, 0x0B));
        }
    }

    private async Task EraseDatabaseAsync()
    {
        if (SelectedDevice is null || !SelectedDevice.SupportsSyna123Ioctls || IsBusy)
            return;

        var confirm = MessageBox.Show(
            "Möchtest du wirklich ALLE Fingerabdrücke auf dem angeschlossenen VeriMark IT löschen?\n\n" +
            "• Verwendet den sicheren Treiber-Befehl OnEraseDatabase (IOCTL 0x00442028).\n" +
            "• Löscht auch verwaiste Fingerabdrücke von früheren Windows-Installationen oder anderen Konten.\n" +
            "• Das Ownership-/OTP-Kontingent des Sticks bleibt dabei unberührt.\n\n" +
            "Danach musst du deine Finger in Windows Hello neu einrichten.",
            "Fingerabdruck-Datenbank zurücksetzen",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No);

        if (confirm != MessageBoxResult.Yes)
            return;

        SetBusy(true, "Lösche On-Chip-Datenbank (0x00442028) & prüfe Ergebnis…");
        try
        {
            var (eraseRes, verify) = await Task.Run(() => _ioctl.EraseDatabase(SelectedDevice));
            if (verify is not null)
                UpdateChipDisplay(verify);

            if (eraseRes.Success)
            {
                await RefreshWinBioDataAsync(SelectedDevice);
                WbioStatusText = _wbioController.GetStatus().text;

                string verifyText = verify?.RecordCount.HasValue == true
                    ? $"\nVerifizierung: {verify.RecordCount.Value} Templates im Stick-Speicher."
                    : "\nHinweis: Prüfe die Verifizierung im Diagnose-Protokoll.";

                MessageBox.Show(
                    "Die Fingerabdruck-Datenbank auf dem Stick wurde erfolgreich gelöscht!" + verifyText +
                    "\n\nDu kannst deine Fingerabdrücke jetzt über „Windows Hello öffnen“ neu anlegen.",
                    "Zurücksetzen erfolgreich",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show(
                    $"Das Zurücksetzen der Datenbank ist fehlgeschlagen:\n{eraseRes.ErrorMessage}\n\n" +
                    "Prüfe das Diagnose-Protokoll. Falls der Stick hängt, versuche zuerst einen „Sensor Soft-Reset“ oder stecke ihn kurz aus und wieder ein.",
                    "Fehler beim Zurücksetzen",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task SoftResetAsync()
    {
        if (SelectedDevice is null || IsBusy)
            return;

        SetBusy(true, "Führe Sensor Soft-Reset (0x00440008) aus…");
        try
        {
            var res = await Task.Run(() => _ioctl.SoftResetSensor(SelectedDevice));
            WbioStatusText = _wbioController.GetStatus().text;
            if (res.Success)
            {
                MessageBox.Show("Der Sensor wurde erfolgreich neu initialisiert.", "Soft-Reset erfolgreich",
                    MessageBoxButton.OK, MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show($"Soft-Reset fehlgeschlagen:\n{res.ErrorMessage}", "Soft-Reset Fehler",
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task ResetOwnershipAsync()
    {
        if (!CanRunOwnershipReset || SelectedDevice is null)
            return;

        var confirm = MessageBox.Show(
            "ACHTUNG – NOTFALL-RESET (OnResetOwnership / 0x00442040)\n\n" +
            "Dieser Befehl setzt die kryptografische Eigentümerschaft (Ownership) und das Pairing des Sensors zurück. " +
            "Synaptics-Chips haben hierfür ggf. ein begrenztes OTP-Hardware-Kontingent.\n\n" +
            "Nutze diese Option NUR, wenn „Datenbank zurücksetzen (0x00442028)“ das Problem nicht behoben hat!\n\n" +
            "Trotzdem ausführen?",
            "Experten-Reset bestätigen",
            MessageBoxButton.YesNo,
            MessageBoxImage.Stop,
            MessageBoxResult.No);

        if (confirm != MessageBoxResult.Yes)
            return;

        SetBusy(true, "Führe Ownership-Reset (0x00442040) aus…");
        try
        {
            var res = await Task.Run(() => _ioctl.ResetOwnership(SelectedDevice));
            IsExpertConfirmed = false;
            ExpertConfirmText = string.Empty;
            WbioStatusText = _wbioController.GetStatus().text;

            if (res.Success)
            {
                MessageBox.Show(
                    "Ownership-Reset wurde ausgeführt!\n\n" +
                    "Bitte ziehe den USB-Stick jetzt einmal kurz ab, stecke ihn nach 3 Sekunden wieder ein " +
                    "und klicke dann auf „Status & Chip prüfen“.",
                    "Ownership-Reset ausgeführt",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information);
            }
            else
            {
                MessageBox.Show(
                    $"Ownership-Reset fehlgeschlagen:\n{res.ErrorMessage}",
                    "Ownership-Reset Fehler",
                    MessageBoxButton.OK,
                    MessageBoxImage.Error);
            }
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private async Task DeleteFingerAsync(EnrolledFingerItem? item)
    {
        if (item is null || SelectedDevice is null || IsBusy)
            return;

        var confirm = MessageBox.Show(
            $"„{item.FingerName}“ (Unit #{item.UnitId}, Slot 0x{item.SubFactor:X2}) wirklich löschen?",
            "Fingerabdruck löschen",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);

        if (confirm != MessageBoxResult.Yes)
            return;

        SetBusy(true, $"Lösche {item.FingerName}…");
        try
        {
            var (ok, msg) = await Task.Run(() => _winBio.DeleteCurrentUserFinger(item.UnitId, item.SubFactor));
            if (ok)
            {
                Log(LogLevel.Success, msg);
            }
            else
            {
                Log(LogLevel.Warning, $"WinBioDeleteTemplate fehlgeschlagen ({msg}).");
                if (SelectedDevice.SupportsSyna123Ioctls)
                {
                    var fallback = MessageBox.Show(
                        $"Standard-Löschen fehlgeschlagen:\n{msg}\n\nDirekt über den Treiber (IOCTL 0x00442034) versuchen?",
                        "Direkt-Löschung versuchen?",
                        MessageBoxButton.YesNo,
                        MessageBoxImage.Question);

                    if (fallback == MessageBoxResult.Yes)
                    {
                        var identity = _winBio.GetCurrentUserIdentity();
                        await Task.Run(() => _ioctl.DeleteFingerDirect(SelectedDevice, identity, item.SubFactor));
                    }
                }
            }

            await RefreshWinBioDataAsync(SelectedDevice);
            if (SelectedDevice.SupportsSyna123Ioctls)
                await QueryChipCountInternalAsync(SelectedDevice);
        }
        finally
        {
            SetBusy(false, string.Empty);
        }
    }

    private void ToggleIdentify()
    {
        if (IsIdentifying)
        {
            _identifyCts?.Cancel();
            return;
        }

        _identifyCts = new CancellationTokenSource();
        IsIdentifying = true;
        IdentifyStatusText = "Lege jetzt einen Finger auf den Sensor…";
        Log(LogLevel.Info, "Starte Finger-Test (WinBioIdentify) – warte auf Berührung…");

        var ct = _identifyCts.Token;
        _ = Task.Run(() => _winBio.IdentifyFinger(ct)).ContinueWith(t =>
        {
            var r = t.Result;
            IdentifyStatusText = r.message;
            Log(r.matched ? LogLevel.Success : (r.canceled ? LogLevel.Info : LogLevel.Warning), r.message);
            IsIdentifying = false;
            _identifyCts?.Dispose();
            _identifyCts = null;
        }, TaskScheduler.FromCurrentSynchronizationContext());
    }

    private void OpenWindowsHello()
    {
        try
        {
            Process.Start(new ProcessStartInfo("ms-settings:signinoptions") { UseShellExecute = true });
            Log(LogLevel.Info, "Windows-Hello-Anmeldeoptionen geöffnet.");
        }
        catch (Exception ex)
        {
            Log(LogLevel.Error, $"Konnte Windows-Einstellungen nicht öffnen: {ex.Message}");
        }
    }

    private void CopyLog()
    {
        var sb = new StringBuilder();
        foreach (var entry in Logs)
            sb.AppendLine(entry.Formatted);
        Clipboard.SetText(sb.ToString());
        Log(LogLevel.Info, "Diagnose-Protokoll in die Zwischenablage kopiert.");
    }

    private void SetBusy(bool busy, string message)
    {
        IsBusy = busy;
        BusyMessage = message;
    }

    private void Log(LogLevel level, string message)
    {
        var entry = new LogEntry { Level = level, Message = message };
        if (Application.Current?.Dispatcher?.CheckAccess() == true)
        {
            Logs.Add(entry);
        }
        else
        {
            Application.Current?.Dispatcher?.BeginInvoke(() => Logs.Add(entry));
        }
    }

    private bool SetField<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (EqualityComparer<T>.Default.Equals(field, value))
            return false;
        field = value;
        OnPropertyChanged(name);
        return true;
    }

    private void OnPropertyChanged([CallerMemberName] string? name = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
}
