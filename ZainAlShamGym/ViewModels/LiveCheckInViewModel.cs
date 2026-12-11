using System.Globalization;
using System.Windows;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZainAlShamGym.Application.Configuration;
using ZainAlShamGym.Application.DTOs;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.Domain.Entities;
using ZainAlShamGym.Domain.Enums;
using ZainAlShamGym.Helpers;
using ZainAlShamGym.Views;

namespace ZainAlShamGym.ViewModels;

public enum CheckInVisualState
{
    Idle,
    Allowed,
    Denied
}

public partial class LiveCheckInViewModel : ObservableObject, IDisposable
{
    private readonly IFingerprintService _fingerprintService;
    private readonly IMemberRepository _memberRepository;
    private readonly IAttendanceRepository _attendanceRepository;
    private readonly IAudioAlertService _audioAlertService;
    private readonly IServiceProvider _serviceProvider;
    private readonly IOptionsMonitor<FingerprintSettings> _fingerprintSettingsMonitor;
    private readonly ILogger<LiveCheckInViewModel> _logger;
    private readonly SemaphoreSlim _scanGate = new(1, 1);

    private CancellationTokenSource? _autoResetCts;
    private CancellationTokenSource? _toastCts;
    private bool _isInitialized;
    private bool _isModalOpen;
    private int _disposed;

    public LiveCheckInViewModel(
        IFingerprintService fingerprintService,
        IMemberRepository memberRepository,
        IAttendanceRepository attendanceRepository,
        IAudioAlertService audioAlertService,
        IServiceProvider serviceProvider,
        IOptionsMonitor<FingerprintSettings> fingerprintSettingsMonitor,
        ILogger<LiveCheckInViewModel> logger)
    {
        _fingerprintService = fingerprintService;
        _memberRepository = memberRepository;
        _attendanceRepository = attendanceRepository;
        _audioAlertService = audioAlertService;
        _serviceProvider = serviceProvider;
        _fingerprintSettingsMonitor = fingerprintSettingsMonitor;
        _logger = logger;
    }

    [ObservableProperty]
    private int _todayCheckInsCount;

    [ObservableProperty]
    private int _activeMembersCount;

    [ObservableProperty]
    private int _expiredMembersCount;

    [ObservableProperty]
    private int _expiringSoonCount;

    [ObservableProperty]
    private CheckInVisualState _visualState = CheckInVisualState.Idle;

    [ObservableProperty]
    private string _primaryMessage = "جاهز لاستقبال البصمة...";

    [ObservableProperty]
    private string _secondaryMessage = "ضع إصبع اللاعب على قارئ البصمة للتحقق التلقائي أو تسجيل لاعب جديد";

    [ObservableProperty]
    private string _memberName = string.Empty;

    [ObservableProperty]
    private string _subscriptionType = string.Empty;

    [ObservableProperty]
    private string _expiryDateDisplay = string.Empty;

    [ObservableProperty]
    private string _daysMetricLabel = string.Empty;

    [ObservableProperty]
    private string _daysMetricValue = string.Empty;

    [ObservableProperty]
    private string _scanTimeDisplay = string.Empty;

    [ObservableProperty]
    private BitmapSource? _fingerprintPreview;

    [ObservableProperty]
    private Member? _deniedMember;

    [ObservableProperty]
    private bool _isRepeatEntryToday;

    [ObservableProperty]
    private string? _repeatEntryNotice;

    [ObservableProperty]
    private string? _toastMessage;

    [ObservableProperty]
    private bool _isToastVisible;

    [ObservableProperty]
    private bool _isToastError;

    [ObservableProperty]
    private int _autoResetRemainingSeconds;

    [ObservableProperty]
    private int _autoResetTotalSeconds;

    public bool IsIdleState => VisualState == CheckInVisualState.Idle;
    public bool IsAllowedState => VisualState == CheckInVisualState.Allowed;
    public bool IsDeniedState => VisualState == CheckInVisualState.Denied;
    public bool HasDeniedMember => IsDeniedState && DeniedMember is not null;
    public bool HasActiveCountdown => !IsIdleState && AutoResetRemainingSeconds > 0 && AutoResetTotalSeconds > 0;
    public string AutoResetCountdownText => AutoResetRemainingSeconds > 0
        ? $"العودة التلقائية خلال {AutoResetRemainingSeconds} ث • جاهز للبصمة التالية فوراً"
        : string.Empty;

    partial void OnVisualStateChanged(CheckInVisualState value)
    {
        OnPropertyChanged(nameof(IsIdleState));
        OnPropertyChanged(nameof(IsAllowedState));
        OnPropertyChanged(nameof(IsDeniedState));
        OnPropertyChanged(nameof(HasDeniedMember));
        OnPropertyChanged(nameof(HasActiveCountdown));
    }

    partial void OnDeniedMemberChanged(Member? value)
    {
        OnPropertyChanged(nameof(HasDeniedMember));
    }

    partial void OnAutoResetRemainingSecondsChanged(int value)
    {
        OnPropertyChanged(nameof(HasActiveCountdown));
        OnPropertyChanged(nameof(AutoResetCountdownText));
    }

    partial void OnAutoResetTotalSecondsChanged(int value)
    {
        OnPropertyChanged(nameof(HasActiveCountdown));
    }

    public async Task InitializeAsync()
    {
        if (!_isInitialized)
        {
            _fingerprintService.FingerprintScanned += OnFingerprintScanned;
            _isInitialized = true;
        }

        await RefreshKpisAsync();
    }

    public async Task RefreshKpisAsync()
    {
        try
        {
            var kpis = await _memberRepository.GetDashboardKpisAsync();
            TodayCheckInsCount = kpis.TodayCheckInsCount;
            ActiveMembersCount = kpis.ActiveMembersCount;
            ExpiredMembersCount = kpis.ExpiredMembersCount;
            ExpiringSoonCount = kpis.ExpiringSoonCount;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to refresh dashboard KPIs.");
        }
    }

    public void ShowToast(string message, bool isError = false, int durationSeconds = 4)
    {
        _toastCts?.Cancel();
        _toastCts?.Dispose();
        _toastCts = new CancellationTokenSource();
        var ct = _toastCts.Token;

        ToastMessage = message;
        IsToastError = isError;
        IsToastVisible = true;

        _ = HideToastAfterDelayAsync(durationSeconds, ct);
    }

    private async Task HideToastAfterDelayAsync(int seconds, CancellationToken ct)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(seconds), ct);
            IsToastVisible = false;
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer toast.
        }
    }

    private void OnFingerprintScanned(object? sender, FingerprintScanResult result)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            return;
        }

        _ = dispatcher.InvokeAsync(() => HandleFingerprintScanAsync(result));
    }

    private async Task HandleFingerprintScanAsync(FingerprintScanResult result)
    {
        if (_isModalOpen || Volatile.Read(ref _disposed) == 1)
        {
            return;
        }

        await _scanGate.WaitAsync();
        try
        {
            if (_isModalOpen || Volatile.Read(ref _disposed) == 1)
            {
                return;
            }

            CancelAutoResetTimer();
            ResetRepeatEntryNotice();

            if (!result.IsMatched || !result.MemberId.HasValue)
            {
                await HandleUnregisteredFingerAsync(result);
                return;
            }

            var member = await _memberRepository.GetByIdAsync(result.MemberId.Value);
            if (member is null)
            {
                _logger.LogWarning(
                    "Matched MemberId {MemberId} not found in SQLite; removing stale template.",
                    result.MemberId.Value);
                await _fingerprintService.RemoveTemplateAsync(result.MemberId.Value);
                if (VisualState != CheckInVisualState.Idle)
                {
                    ResetToIdle();
                }
                return;
            }

            FingerprintPreview = FingerprintImageHelper.ToBitmapSource(
                result.FingerprintImage,
                result.ImageWidth,
                result.ImageHeight);

            if (member.IsSubscriptionValid)
            {
                await HandleAllowedMemberAsync(member, result);
            }
            else
            {
                await HandleExpiredMemberAsync(member, result);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error while processing scanned fingerprint.");
            ShowToast($"حدث خطأ أثناء معالجة البصمة: {ex.Message}", isError: true);
        }
        finally
        {
            _scanGate.Release();
        }
    }

    private async Task HandleUnregisteredFingerAsync(FingerprintScanResult result)
    {
        if (VisualState != CheckInVisualState.Idle)
        {
            ResetToIdle();
        }

        _isModalOpen = true;
        _fingerprintService.PauseIdentification();

        try
        {
            await _audioAlertService.PlayTapAsync();

            var registerWindow = _serviceProvider.GetRequiredService<RegisterMemberWindow>();
            registerWindow.Owner = System.Windows.Application.Current?.MainWindow;

            await registerWindow.InitializeEnrollmentAsync(
                result.CapturedTemplate,
                result.FingerprintImage,
                result.ImageWidth,
                result.ImageHeight);

            var saved = registerWindow.ShowDialog() == true;
            if (saved && registerWindow.ViewModel.SavedMember is { } member)
            {
                await RefreshKpisAsync();
                ShowToast($"تم تسجيل اللاعب \"{member.FullName}\" وتفعيل البصمة بنجاح ✓");
            }
        }
        finally
        {
            _fingerprintService.CancelEnrollment();
            _fingerprintService.ResumeIdentification();
            _isModalOpen = false;
        }
    }

    private async Task HandleAllowedMemberAsync(Member member, FingerprintScanResult result)
    {
        DeniedMember = null;
        MemberName = member.FullName;
        SubscriptionType = member.SubscriptionType;
        ExpiryDateDisplay = member.ExpiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        DaysMetricLabel = "الأيام المتبقية";
        DaysMetricValue = $"{member.RemainingDays} يوم";
        ScanTimeDisplay = result.ScannedAt.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        PrimaryMessage = "يسمح للاعب بدخول التمرين - ليس عليه أي ذمة مالية";
        SecondaryMessage = member.IsExpiringSoon
            ? $"تنبيه: اشتراك اللاعب ينتهي خلال {member.RemainingDays} يوم"
            : "تم التحقق من صلاحية الاشتراك بنجاح — تمريناً موفقاً";
        VisualState = CheckInVisualState.Allowed;

        await _audioAlertService.PlaySuccessAsync();
        await LogAllowedEntryWithRepeatNoticeAsync(
            member.Id,
            result.ScannedAt,
            $"دخول مسموح (مطابقة {result.MatchScore})");

        await RefreshKpisAsync();
        ScheduleAutoReset(GetAllowedAutoResetSeconds());
    }

    private async Task HandleExpiredMemberAsync(Member member, FingerprintScanResult result)
    {
        ResetRepeatEntryNotice();
        DeniedMember = member;
        MemberName = member.FullName;
        SubscriptionType = member.SubscriptionType;
        ExpiryDateDisplay = member.ExpiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        DaysMetricLabel = "أيام التأخير";
        DaysMetricValue = $"{member.OverdueDays} يوم";
        ScanTimeDisplay = result.ScannedAt.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
        PrimaryMessage = "لا يسمح للاعب بالدخول - يترتب عليه ذمة مالية";
        SecondaryMessage = member.IsActive
            ? "الاشتراك منتهي — اضغط على \"تجديد الاشتراك الآن\" لتجديد الاشتراك فوراً"
            : "حساب اللاعب غير فعال / مجمّد حالياً";
        VisualState = CheckInVisualState.Denied;

        var status = !member.IsActive
            ? AttendanceStatus.DeniedInactive
            : AttendanceStatus.DeniedExpired;
        var systemNote = !member.IsActive
            ? "دخول مرفوض - الحساب مجمّد"
            : "دخول مرفوض - الاشتراك منتهي";

        await _audioAlertService.PlayErrorAsync();
        await TryLogDeniedAttendanceAsync(
            member.Id,
            result.ScannedAt,
            status,
            systemNote);

        await RefreshKpisAsync();
        ScheduleAutoReset(GetDeniedAutoResetSeconds());
    }

    private async Task LogAllowedEntryWithRepeatNoticeAsync(
        int memberId,
        DateTime scanTime,
        string baseSystemNote)
    {
        try
        {
            var guardWindow = TimeSpan.FromMinutes(Math.Max(1, CurrentFingerprintSettings.DuplicateAttendanceGuardMinutes));
            var alreadyLogged = await _attendanceRepository.HasRecentLogAsync(
                memberId,
                guardWindow,
                AttendanceStatus.Allowed);

            var summary = await _attendanceRepository.GetTodayAllowedSummaryAsync(memberId, DateTime.Today);

            if (alreadyLogged)
            {
                _logger.LogDebug(
                    "Skipped duplicate Allowed attendance log for MemberId {MemberId} within guard window.",
                    memberId);

                if (summary.Count >= 2)
                {
                    IsRepeatEntryToday = true;
                    RepeatEntryNotice = BuildRepeatEntryNotice(summary.Count, summary.LastEntryAt);
                }
                else
                {
                    IsRepeatEntryToday = false;
                    RepeatEntryNotice = null;
                    if (summary.Count == 1)
                    {
                        SecondaryMessage = "تم تسجيل دخولك للتو — تمريناً موفقاً";
                    }
                }

                return;
            }

            string finalSystemNote;
            if (summary.Count >= 1)
            {
                var visitNumber = summary.Count + 1;
                var repeatLabel = BuildRepeatVisitLabel(visitNumber);
                IsRepeatEntryToday = true;
                RepeatEntryNotice = BuildRepeatEntryNotice(visitNumber, summary.LastEntryAt);
                finalSystemNote = $"{baseSystemNote} — {repeatLabel}";
            }
            else
            {
                IsRepeatEntryToday = false;
                RepeatEntryNotice = null;
                finalSystemNote = baseSystemNote;
            }

            await _attendanceRepository.LogAttendanceAsync(new AttendanceLog
            {
                MemberId = memberId,
                ScanTime = scanTime,
                Status = AttendanceStatus.Allowed,
                Note = finalSystemNote
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to log allowed attendance for MemberId {MemberId}.", memberId);
            ShowToast($"تعذر تسجيل حركة الدخول في قاعدة البيانات: {ex.Message}", isError: true);
        }
    }

    private async Task TryLogDeniedAttendanceAsync(
        int memberId,
        DateTime scanTime,
        AttendanceStatus status,
        string note)
    {
        try
        {
            var guardWindow = TimeSpan.FromMinutes(Math.Max(1, CurrentFingerprintSettings.DuplicateAttendanceGuardMinutes));
            var alreadyLogged = await _attendanceRepository.HasRecentLogAsync(memberId, guardWindow, status);
            if (alreadyLogged)
            {
                _logger.LogDebug(
                    "Skipped duplicate attendance log for MemberId {MemberId} with status {Status} within guard window.",
                    memberId,
                    status);
                return;
            }

            await _attendanceRepository.LogAttendanceAsync(new AttendanceLog
            {
                MemberId = memberId,
                ScanTime = scanTime,
                Status = status,
                Note = note
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to log denied attendance for MemberId {MemberId}.", memberId);
            ShowToast($"تعذر تسجيل حركة الدخول في قاعدة البيانات: {ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private async Task RenewDeniedMemberAsync()
    {
        if (DeniedMember is null || _isModalOpen)
        {
            return;
        }

        CancelAutoResetTimer();

        var memberToRenew = DeniedMember;
        _isModalOpen = true;
        _fingerprintService.PauseIdentification();

        try
        {
            var renewWindow = _serviceProvider.GetRequiredService<RenewSubscriptionWindow>();
            renewWindow.Owner = System.Windows.Application.Current?.MainWindow;
            await renewWindow.InitializeAsync(memberToRenew);

            var renewed = renewWindow.ShowDialog() == true;
            if (renewed && renewWindow.ViewModel.RenewedMember is { } updatedMember)
            {
                var now = DateTime.Now;
                ResetRepeatEntryNotice();

                DeniedMember = null;
                MemberName = updatedMember.FullName;
                SubscriptionType = updatedMember.SubscriptionType;
                ExpiryDateDisplay = updatedMember.ExpiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                DaysMetricLabel = "الأيام المتبقية";
                DaysMetricValue = $"{updatedMember.RemainingDays} يوم";
                ScanTimeDisplay = now.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
                PrimaryMessage = "يسمح للاعب بدخول التمرين - ليس عليه أي ذمة مالية";
                SecondaryMessage = "تم تجديد الاشتراك وتحصيل الدفعة بنجاح — أهلاً بك في نادي زين الشام الرياضي";
                VisualState = CheckInVisualState.Allowed;

                await LogAllowedEntryWithRepeatNoticeAsync(
                    updatedMember.Id,
                    now,
                    "دخول مسموح بعد التجديد");

                await RefreshKpisAsync();
                ShowToast($"تم تجديد اشتراك \"{updatedMember.FullName}\" حتى {ExpiryDateDisplay} ✓");
                ScheduleAutoReset(GetAllowedAutoResetSeconds());
            }
            else
            {
                ScheduleAutoReset(GetDeniedAutoResetSeconds());
            }
        }
        finally
        {
            _fingerprintService.ResumeIdentification();
            _isModalOpen = false;
        }
    }

    [RelayCommand]
    private void ResetToIdle()
    {
        CancelAutoResetTimer();
        ResetRepeatEntryNotice();
        DeniedMember = null;
        MemberName = string.Empty;
        SubscriptionType = string.Empty;
        ExpiryDateDisplay = string.Empty;
        DaysMetricLabel = string.Empty;
        DaysMetricValue = string.Empty;
        ScanTimeDisplay = string.Empty;
        FingerprintPreview = null;
        PrimaryMessage = "جاهز لاستقبال البصمة...";
        SecondaryMessage = "ضع إصبع اللاعب على قارئ البصمة للتحقق التلقائي أو تسجيل لاعب جديد";
        VisualState = CheckInVisualState.Idle;
    }

    private void ResetRepeatEntryNotice()
    {
        IsRepeatEntryToday = false;
        RepeatEntryNotice = null;
    }

    private static string BuildRepeatVisitLabel(int visitNumber) => visitNumber switch
    {
        2 => "دخول ثاني لليوم",
        3 => "دخول ثالث لليوم",
        _ => $"دخول رقم {visitNumber} لليوم"
    };

    private static string BuildRepeatEntryNotice(int visitNumber, DateTime? lastEntryAt)
    {
        var label = BuildRepeatVisitLabel(visitNumber);
        return lastEntryAt.HasValue
            ? $"{label} — آخر دخول الساعة {FormatArabicTime(lastEntryAt.Value)}"
            : label;
    }

    private static string FormatArabicTime(DateTime time)
    {
        var hour12 = time.Hour % 12;
        if (hour12 == 0)
        {
            hour12 = 12;
        }

        var period = time.Hour < 12 ? "ص" : "م";
        return $"{hour12:00}:{time.Minute:00} {period}";
    }

    private FingerprintSettings CurrentFingerprintSettings => _fingerprintSettingsMonitor.CurrentValue;

    private int GetAllowedAutoResetSeconds() => CurrentFingerprintSettings.GetAllowedAutoResetSeconds();

    private int GetDeniedAutoResetSeconds() => CurrentFingerprintSettings.GetDeniedAutoResetSeconds();

    private void ScheduleAutoReset(int seconds)
    {
        CancelAutoResetTimer();

        var cts = new CancellationTokenSource();
        _autoResetCts = cts;
        _ = AutoResetAfterDelayAsync(seconds, cts);
    }

    private async Task AutoResetAfterDelayAsync(int seconds, CancellationTokenSource cts)
    {
        var ct = cts.Token;
        try
        {
            AutoResetTotalSeconds = seconds;
            AutoResetRemainingSeconds = seconds;

            for (var remaining = seconds; remaining > 0; remaining--)
            {
                if (ct.IsCancellationRequested || !ReferenceEquals(_autoResetCts, cts))
                {
                    return;
                }

                AutoResetRemainingSeconds = remaining;
                await Task.Delay(TimeSpan.FromSeconds(1), ct);
            }

            if (ct.IsCancellationRequested || !ReferenceEquals(_autoResetCts, cts) || _isModalOpen)
            {
                return;
            }

            ResetToIdle();
        }
        catch (OperationCanceledException)
        {
            // Cancelled due to a new scan, renewal dialog, or manual reset.
        }
    }

    private void CancelAutoResetTimer()
    {
        var cts = Interlocked.Exchange(ref _autoResetCts, null);
        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch
            {
                // Ignore if already canceled/disposed.
            }
            finally
            {
                cts.Dispose();
            }
        }

        AutoResetRemainingSeconds = 0;
        AutoResetTotalSeconds = 0;
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        if (_isInitialized)
        {
            _fingerprintService.FingerprintScanned -= OnFingerprintScanned;
        }

        CancelAutoResetTimer();
        _toastCts?.Cancel();
        _toastCts?.Dispose();
        _scanGate.Dispose();
        GC.SuppressFinalize(this);
    }
}
