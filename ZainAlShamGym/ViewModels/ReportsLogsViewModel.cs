using System.Collections.ObjectModel;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using ZainAlShamGym.Application.DTOs;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.Domain.Enums;

namespace ZainAlShamGym.ViewModels;

public sealed record AttendanceStatusFilterOption(string Label, AttendanceStatus? Value)
{
    public override string ToString() => Label;
}

public partial class ReportsLogsViewModel : ObservableObject, IDisposable
{
    private readonly IAttendanceRepository _attendanceRepository;
    private readonly IPaymentRepository _paymentRepository;
    private readonly ILogger<ReportsLogsViewModel> _logger;

    private CancellationTokenSource? _noteSearchDebounceCts;
    private CancellationTokenSource? _loadCts;
    private bool _suppressAutoReload;
    private int _disposed;

    public ReportsLogsViewModel(
        IAttendanceRepository attendanceRepository,
        IPaymentRepository paymentRepository,
        ILogger<ReportsLogsViewModel> logger)
    {
        _attendanceRepository = attendanceRepository;
        _paymentRepository = paymentRepository;
        _logger = logger;

        AttendanceStatusOptions = new List<AttendanceStatusFilterOption>
        {
            new("كل الحالات", null),
            new("مسموح بالدخول", AttendanceStatus.Allowed),
            new("ممنوع (اشتراك منتهي)", AttendanceStatus.DeniedExpired),
            new("ممنوع (حساب مجمّد)", AttendanceStatus.DeniedInactive)
        };
        _selectedAttendanceFilter = AttendanceStatusOptions[0];
    }

    public ObservableCollection<AttendanceLogDetailDto> AttendanceLogs { get; } = new();
    public ObservableCollection<PaymentDetailDto> Payments { get; } = new();
    public IReadOnlyList<AttendanceStatusFilterOption> AttendanceStatusOptions { get; }

    [ObservableProperty]
    private DateTime _fromDate = new(DateTime.Today.Year, DateTime.Today.Month, 1);

    [ObservableProperty]
    private DateTime _toDate = DateTime.Today;

    [ObservableProperty]
    private AttendanceStatusFilterOption _selectedAttendanceFilter;

    [ObservableProperty]
    private string _attendanceNoteSearch = string.Empty;

    [ObservableProperty]
    private decimal _todayRevenue;

    [ObservableProperty]
    private decimal _monthRevenue;

    [ObservableProperty]
    private decimal _filteredPeriodRevenue;

    [ObservableProperty]
    private decimal _cashRevenue;

    [ObservableProperty]
    private decimal _electronicRevenue;

    [ObservableProperty]
    private int _transactionCount;

    [ObservableProperty]
    private int _attendanceCount;

    [ObservableProperty]
    private int _allowedCount;

    [ObservableProperty]
    private int _deniedCount;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private string? _errorMessage;

    public DateTime? FromDateInput
    {
        get => FromDate;
        set
        {
            if (value.HasValue)
            {
                if (FromDate.Date != value.Value.Date)
                {
                    FromDate = value.Value.Date;
                }
                else
                {
                    OnPropertyChanged(nameof(FromDateInput));
                }
            }
            else
            {
                ScheduleDatePropertyRefresh(nameof(FromDateInput));
            }
        }
    }

    public DateTime? ToDateInput
    {
        get => ToDate;
        set
        {
            if (value.HasValue)
            {
                if (ToDate.Date != value.Value.Date)
                {
                    ToDate = value.Value.Date;
                }
                else
                {
                    OnPropertyChanged(nameof(ToDateInput));
                }
            }
            else
            {
                ScheduleDatePropertyRefresh(nameof(ToDateInput));
            }
        }
    }

    public string TodayRevenueDisplay => $"{TodayRevenue:N0} ل.س";
    public string MonthRevenueDisplay => $"{MonthRevenue:N0} ل.س";
    public string FilteredRevenueDisplay => $"{FilteredPeriodRevenue:N0} ل.س";
    public string CashRevenueDisplay => $"{CashRevenue:N0} ل.س";
    public string ElectronicRevenueDisplay => $"{ElectronicRevenue:N0} ل.س";

    partial void OnTodayRevenueChanged(decimal value) => OnPropertyChanged(nameof(TodayRevenueDisplay));
    partial void OnMonthRevenueChanged(decimal value) => OnPropertyChanged(nameof(MonthRevenueDisplay));
    partial void OnFilteredPeriodRevenueChanged(decimal value) => OnPropertyChanged(nameof(FilteredRevenueDisplay));
    partial void OnCashRevenueChanged(decimal value) => OnPropertyChanged(nameof(CashRevenueDisplay));
    partial void OnElectronicRevenueChanged(decimal value) => OnPropertyChanged(nameof(ElectronicRevenueDisplay));

    partial void OnFromDateChanged(DateTime value)
    {
        OnPropertyChanged(nameof(FromDateInput));
        if (!_suppressAutoReload)
        {
            _ = LoadReportsAsync();
        }
    }

    partial void OnToDateChanged(DateTime value)
    {
        OnPropertyChanged(nameof(ToDateInput));
        if (!_suppressAutoReload)
        {
            _ = LoadReportsAsync();
        }
    }

    partial void OnSelectedAttendanceFilterChanged(AttendanceStatusFilterOption value)
    {
        if (!_suppressAutoReload)
        {
            _ = LoadReportsAsync();
        }
    }

    partial void OnAttendanceNoteSearchChanged(string value)
    {
        if (_suppressAutoReload)
        {
            return;
        }

        _noteSearchDebounceCts?.Cancel();
        _noteSearchDebounceCts?.Dispose();
        _noteSearchDebounceCts = new CancellationTokenSource();
        var ct = _noteSearchDebounceCts.Token;

        _ = DebouncedReloadAttendanceAsync(ct);
    }

    private async Task DebouncedReloadAttendanceAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(300, ct);
            await LoadReportsAsync();
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer keystroke.
        }
    }

    [RelayCommand]
    public async Task LoadReportsAsync()
    {
        _loadCts?.Cancel();
        _loadCts?.Dispose();
        var loadCts = new CancellationTokenSource();
        _loadCts = loadCts;
        var ct = loadCts.Token;

        IsLoading = true;
        ErrorMessage = null;

        try
        {
            var effectiveFrom = FromDate.Date <= ToDate.Date ? FromDate.Date : ToDate.Date;
            var effectiveTo = ToDate.Date >= FromDate.Date ? ToDate.Date : FromDate.Date;
            var noteQuery = string.IsNullOrWhiteSpace(AttendanceNoteSearch) ? null : AttendanceNoteSearch.Trim();

            var logsTask = _attendanceRepository.GetLogsByDateRangeAsync(
                effectiveFrom,
                effectiveTo,
                SelectedAttendanceFilter?.Value,
                noteQuery,
                ct);
            var paymentsTask = _paymentRepository.GetByDateRangeAsync(effectiveFrom, effectiveTo, ct);
            var summaryTask = _paymentRepository.GetRevenueSummaryAsync(effectiveFrom, effectiveTo, ct);

            await Task.WhenAll(logsTask, paymentsTask, summaryTask);
            ct.ThrowIfCancellationRequested();

            var logs = await logsTask;
            var payments = await paymentsTask;
            var summary = await summaryTask;

            AttendanceLogs.Clear();
            foreach (var item in logs)
            {
                AttendanceLogs.Add(item);
            }

            Payments.Clear();
            foreach (var payment in payments)
            {
                Payments.Add(payment);
            }

            TodayRevenue = summary.TodayRevenue;
            MonthRevenue = summary.MonthRevenue;
            FilteredPeriodRevenue = summary.FilteredPeriodRevenue;
            CashRevenue = summary.CashRevenue;
            ElectronicRevenue = summary.ElectronicRevenue;
            TransactionCount = summary.TransactionCount;

            AttendanceCount = AttendanceLogs.Count;
            AllowedCount = AttendanceLogs.Count(a => a.Status == AttendanceStatus.Allowed);
            DeniedCount = AttendanceLogs.Count(a => a.Status is AttendanceStatus.DeniedExpired or AttendanceStatus.DeniedInactive);
        }
        catch (OperationCanceledException)
        {
            // Superseded by a newer filter/search request.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load reports and logs.");
            ErrorMessage = $"تعذر تحميل التقارير: {ex.Message}";
        }
        finally
        {
            if (ReferenceEquals(_loadCts, loadCts))
            {
                IsLoading = false;
            }
        }
    }

    [RelayCommand]
    private async Task SetTodayRangeAsync()
    {
        _suppressAutoReload = true;
        FromDate = DateTime.Today;
        ToDate = DateTime.Today;
        _suppressAutoReload = false;
        await LoadReportsAsync();
    }

    [RelayCommand]
    private async Task SetThisMonthRangeAsync()
    {
        _suppressAutoReload = true;
        FromDate = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        ToDate = DateTime.Today;
        _suppressAutoReload = false;
        await LoadReportsAsync();
    }

    [RelayCommand]
    private async Task SetAllTimeRangeAsync()
    {
        _suppressAutoReload = true;
        FromDate = new DateTime(2020, 1, 1);
        ToDate = DateTime.Today;
        _suppressAutoReload = false;
        await LoadReportsAsync();
    }

    private void ScheduleDatePropertyRefresh(string propertyName)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            OnPropertyChanged(propertyName);
            return;
        }

        _ = dispatcher.BeginInvoke(
            DispatcherPriority.ContextIdle,
            new Action(() => OnPropertyChanged(propertyName)));
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _noteSearchDebounceCts?.Cancel();
        _noteSearchDebounceCts?.Dispose();
        _noteSearchDebounceCts = null;

        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = null;

        GC.SuppressFinalize(this);
    }
}
