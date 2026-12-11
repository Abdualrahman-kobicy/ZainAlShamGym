using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZainAlShamGym.Application.Configuration;
using ZainAlShamGym.Application.DTOs;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.Domain.Enums;

namespace ZainAlShamGym.ViewModels;

public enum AppSection
{
    LiveCheckIn,
    Members,
    Reports,
    Settings
}

public partial class MainViewModel : ObservableObject, IDisposable
{
    private readonly IFingerprintService _fingerprintService;
    private readonly IMemberRepository _memberRepository;
    private readonly IAudioAlertService _audioAlertService;
    private readonly ILogger<MainViewModel> _logger;
    private readonly DispatcherTimer _clockTimer;

    private bool _isInitialized;
    private int _disposed;

    public MainViewModel(
        LiveCheckInViewModel liveCheckInViewModel,
        MembersDirectoryViewModel membersDirectoryViewModel,
        ReportsLogsViewModel reportsLogsViewModel,
        SettingsBackupViewModel settingsBackupViewModel,
        IFingerprintService fingerprintService,
        IMemberRepository memberRepository,
        IAudioAlertService audioAlertService,
        IOptions<AppSettings> appSettings,
        ILogger<MainViewModel> logger)
    {
        LiveCheckIn = liveCheckInViewModel;
        MembersDirectory = membersDirectoryViewModel;
        ReportsLogs = reportsLogsViewModel;
        SettingsBackup = settingsBackupViewModel;
        _fingerprintService = fingerprintService;
        _memberRepository = memberRepository;
        _audioAlertService = audioAlertService;
        _logger = logger;

        SettingsBackup.OnAudioMuteSynced = muted =>
        {
            if (IsMuted != muted)
            {
                IsMuted = muted;
            }
        };

        GymTitle = string.IsNullOrWhiteSpace(appSettings.Value.GymName)
            ? "نادي زين الشام الرياضي"
            : appSettings.Value.GymName;

        _clockTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _clockTimer.Tick += (_, _) => UpdateClock();
        UpdateClock();
    }

    public LiveCheckInViewModel LiveCheckIn { get; }
    public MembersDirectoryViewModel MembersDirectory { get; }
    public ReportsLogsViewModel ReportsLogs { get; }
    public SettingsBackupViewModel SettingsBackup { get; }
    public string GymTitle { get; }

    [ObservableProperty]
    private AppSection _currentSection = AppSection.LiveCheckIn;

    [ObservableProperty]
    private bool _isConnected;

    [ObservableProperty]
    private bool _isReconnecting;

    [ObservableProperty]
    private string _connectionBadgeText = "غير متصل";

    [ObservableProperty]
    private string _connectionStatusDetail = "جاري تهيئة جهاز البصمة...";

    [ObservableProperty]
    private int _loadedTemplatesCount;

    [ObservableProperty]
    private bool _isMuted;

    [ObservableProperty]
    private string _currentClockText = string.Empty;

    [ObservableProperty]
    private string _currentDateText = string.Empty;

    public bool IsLiveCheckInSelected
    {
        get => CurrentSection == AppSection.LiveCheckIn;
        set
        {
            if (value)
            {
                CurrentSection = AppSection.LiveCheckIn;
            }
        }
    }

    public bool IsMembersSelected
    {
        get => CurrentSection == AppSection.Members;
        set
        {
            if (value)
            {
                CurrentSection = AppSection.Members;
            }
        }
    }

    public bool IsReportsSelected
    {
        get => CurrentSection == AppSection.Reports;
        set
        {
            if (value)
            {
                CurrentSection = AppSection.Reports;
            }
        }
    }

    public bool IsSettingsSelected
    {
        get => CurrentSection == AppSection.Settings;
        set
        {
            if (value)
            {
                CurrentSection = AppSection.Settings;
            }
        }
    }

    public string MuteButtonText => IsMuted ? "تشغيل الصوت" : "كتم الصوت";

    partial void OnCurrentSectionChanged(AppSection value)
    {
        OnPropertyChanged(nameof(IsLiveCheckInSelected));
        OnPropertyChanged(nameof(IsMembersSelected));
        OnPropertyChanged(nameof(IsReportsSelected));
        OnPropertyChanged(nameof(IsSettingsSelected));

        switch (value)
        {
            case AppSection.LiveCheckIn:
                _ = LiveCheckIn.RefreshKpisAsync();
                break;
            case AppSection.Members:
                _ = MembersDirectory.LoadMembersAsync();
                break;
            case AppSection.Reports:
                _ = ReportsLogs.LoadReportsAsync();
                break;
            case AppSection.Settings:
                _ = SettingsBackup.LoadAsync();
                break;
        }
    }

    partial void OnIsMutedChanged(bool value)
    {
        _audioAlertService.IsMuted = value;
        if (SettingsBackup.IsMuted != value)
        {
            SettingsBackup.IsMuted = value;
        }
        OnPropertyChanged(nameof(MuteButtonText));
    }

    public async Task InitializeAsync()
    {
        if (!_isInitialized)
        {
            _fingerprintService.ConnectionStateChanged += OnConnectionStateChanged;
            _clockTimer.Start();
            _isInitialized = true;
        }

        ApplyConnectionStatus(_fingerprintService.CurrentStatus);
        await LiveCheckIn.InitializeAsync();
    }

    [RelayCommand]
    private async Task ReconnectScannerAsync()
    {
        if (IsReconnecting)
        {
            return;
        }

        IsReconnecting = true;
        try
        {
            var connected = await _fingerprintService.ReconnectAsync();
            if (connected)
            {
                var templates = await _memberRepository.GetActiveTemplatesAsync();
                await _fingerprintService.LoadTemplatesAsync(templates);
                LiveCheckIn.ShowToast("تم الاتصال بجهاز البصمة وتحديث الذاكرة بنجاح ✓");
            }
            else
            {
                LiveCheckIn.ShowToast(
                    _fingerprintService.CurrentStatus.LastError ?? "تعذر الاتصال بجهاز ZKTeco Live10R.",
                    isError: true);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Manual scanner reconnect failed.");
            LiveCheckIn.ShowToast($"فشل إعادة الاتصال: {ex.Message}", isError: true);
        }
        finally
        {
            IsReconnecting = false;
        }
    }

    [RelayCommand]
    private void ToggleMute()
    {
        IsMuted = !IsMuted;
    }

    private void OnConnectionStateChanged(object? sender, FingerprintConnectionStatus status)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            ApplyConnectionStatus(status);
            return;
        }

        _ = dispatcher.InvokeAsync(() => ApplyConnectionStatus(status));
    }

    private void ApplyConnectionStatus(FingerprintConnectionStatus status)
    {
        IsConnected = status.State == FingerprintConnectionState.Connected;
        LoadedTemplatesCount = status.LoadedTemplatesCount;
        ConnectionStatusDetail = status.StatusMessage;

        ConnectionBadgeText = status.State switch
        {
            FingerprintConnectionState.Connected => "متصل",
            FingerprintConnectionState.Connecting => "جاري الاتصال...",
            FingerprintConnectionState.SdkMissing => "SDK مفقود",
            _ => "غير متصل"
        };
    }

    private void UpdateClock()
    {
        var now = DateTime.Now;
        CurrentClockText = now.ToString("hh:mm:ss tt", new CultureInfo("ar-SY"));
        CurrentDateText = now.ToString("dddd، yyyy/MM/dd", new CultureInfo("ar-SY"));
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _clockTimer.Stop();
        if (_isInitialized)
        {
            _fingerprintService.ConnectionStateChanged -= OnConnectionStateChanged;
        }

        LiveCheckIn.Dispose();
        MembersDirectory.Dispose();
        ReportsLogs.Dispose();
        GC.SuppressFinalize(this);
    }
}
