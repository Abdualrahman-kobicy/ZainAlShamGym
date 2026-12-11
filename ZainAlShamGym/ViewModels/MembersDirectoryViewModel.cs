using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.Domain.Entities;
using ZainAlShamGym.Domain.Enums;
using ZainAlShamGym.Views;

namespace ZainAlShamGym.ViewModels;

public sealed class MemberRowItem
{
    public MemberRowItem(Member member)
    {
        Source = member;
    }

    public Member Source { get; }
    public int Id => Source.Id;
    public string FullName => Source.FullName;
    public string PhoneNumber => Source.PhoneNumber;
    public string SubscriptionType => Source.SubscriptionType;
    public decimal SubscriptionPrice => Source.SubscriptionPrice;
    public string PriceDisplay => $"{Source.SubscriptionPrice:N0}";
    public string StartDateFormatted => Source.StartDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public string ExpiryDateFormatted => Source.ExpiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    public string StatusArabic => Source.StatusArabic;
    public bool IsValid => Source.IsSubscriptionValid;
    public bool IsExpiringSoon => Source.IsExpiringSoon;
    public bool IsExpired => !Source.IsSubscriptionValid;

    public string DaysSummary => !Source.IsActive
        ? "مجمّد"
        : Source.IsSubscriptionValid
            ? $"متبقي {Source.RemainingDays} يوم"
            : $"متأخر {Source.OverdueDays} يوم";
}

public partial class MembersDirectoryViewModel : ObservableObject, IDisposable
{
    private readonly IMemberRepository _memberRepository;
    private readonly IFingerprintService _fingerprintService;
    private readonly LiveCheckInViewModel _liveCheckInViewModel;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILogger<MembersDirectoryViewModel> _logger;

    private CancellationTokenSource? _toastCts;
    private CancellationTokenSource? _searchDebounceCts;
    private CancellationTokenSource? _loadCts;
    private int _disposed;

    public MembersDirectoryViewModel(
        IMemberRepository memberRepository,
        IFingerprintService fingerprintService,
        LiveCheckInViewModel liveCheckInViewModel,
        IServiceProvider serviceProvider,
        ILogger<MembersDirectoryViewModel> logger)
    {
        _memberRepository = memberRepository;
        _fingerprintService = fingerprintService;
        _liveCheckInViewModel = liveCheckInViewModel;
        _serviceProvider = serviceProvider;
        _logger = logger;
    }

    public ObservableCollection<MemberRowItem> Members { get; } = new();

    [ObservableProperty]
    private string _searchTerm = string.Empty;

    [ObservableProperty]
    private MemberFilterStatus _selectedFilter = MemberFilterStatus.All;

    [ObservableProperty]
    private bool _isLoading;

    [ObservableProperty]
    private int _totalDisplayedCount;

    [ObservableProperty]
    private string? _statusBannerMessage;

    [ObservableProperty]
    private bool _isStatusBannerVisible;

    [ObservableProperty]
    private bool _isStatusBannerError;

    public bool IsAllFilter
    {
        get => SelectedFilter == MemberFilterStatus.All;
        set { if (value) SelectedFilter = MemberFilterStatus.All; }
    }

    public bool IsActiveFilter
    {
        get => SelectedFilter == MemberFilterStatus.Active;
        set { if (value) SelectedFilter = MemberFilterStatus.Active; }
    }

    public bool IsExpiredFilter
    {
        get => SelectedFilter == MemberFilterStatus.Expired;
        set { if (value) SelectedFilter = MemberFilterStatus.Expired; }
    }

    public bool IsExpiringSoonFilter
    {
        get => SelectedFilter == MemberFilterStatus.ExpiringSoon;
        set { if (value) SelectedFilter = MemberFilterStatus.ExpiringSoon; }
    }

    partial void OnSearchTermChanged(string value)
    {
        _searchDebounceCts?.Cancel();
        _searchDebounceCts?.Dispose();
        _searchDebounceCts = new CancellationTokenSource();
        var ct = _searchDebounceCts.Token;

        _ = DebouncedLoadMembersAsync(ct);
    }

    private async Task DebouncedLoadMembersAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(200, ct);
            await LoadMembersAsync();
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer keystroke.
        }
    }

    partial void OnSelectedFilterChanged(MemberFilterStatus value)
    {
        OnPropertyChanged(nameof(IsAllFilter));
        OnPropertyChanged(nameof(IsActiveFilter));
        OnPropertyChanged(nameof(IsExpiredFilter));
        OnPropertyChanged(nameof(IsExpiringSoonFilter));
        _ = LoadMembersAsync();
    }

    [RelayCommand]
    public async Task LoadMembersAsync()
    {
        if (Volatile.Read(ref _disposed) == 1)
        {
            return;
        }

        _loadCts?.Cancel();
        _loadCts?.Dispose();
        var loadCts = new CancellationTokenSource();
        _loadCts = loadCts;
        var ct = loadCts.Token;

        IsLoading = true;
        try
        {
            var results = await _memberRepository.SearchAsync(SearchTerm, SelectedFilter, ct);
            ct.ThrowIfCancellationRequested();

            Members.Clear();
            foreach (var member in results)
            {
                Members.Add(new MemberRowItem(member));
            }
            TotalDisplayedCount = Members.Count;
        }
        catch (OperationCanceledException)
        {
            // Superseded by newer search or filter request.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load members list.");
            ShowBanner($"تعذر تحميل قائمة اللاعبين: {ex.Message}", isError: true);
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
    private async Task EditMemberAsync(MemberRowItem? row)
    {
        if (row is null)
        {
            return;
        }

        _fingerprintService.PauseIdentification();
        try
        {
            var window = _serviceProvider.GetRequiredService<EditMemberWindow>();
            window.Owner = System.Windows.Application.Current?.MainWindow;
            await window.InitializeAsync(row.Source);

            if (window.ShowDialog() == true)
            {
                await Task.WhenAll(LoadMembersAsync(), _liveCheckInViewModel.RefreshKpisAsync());
                ShowBanner($"تم تحديث بيانات اللاعب \"{row.FullName}\" بنجاح ✓");
            }
        }
        finally
        {
            _fingerprintService.ResumeIdentification();
        }
    }

    [RelayCommand]
    private async Task RenewMemberAsync(MemberRowItem? row)
    {
        if (row is null)
        {
            return;
        }

        _fingerprintService.PauseIdentification();
        try
        {
            var window = _serviceProvider.GetRequiredService<RenewSubscriptionWindow>();
            window.Owner = System.Windows.Application.Current?.MainWindow;
            await window.InitializeAsync(row.Source);

            if (window.ShowDialog() == true)
            {
                await Task.WhenAll(LoadMembersAsync(), _liveCheckInViewModel.RefreshKpisAsync());
                ShowBanner($"تم تجديد اشتراك اللاعب \"{row.FullName}\" بنجاح ✓");
            }
        }
        finally
        {
            _fingerprintService.ResumeIdentification();
        }
    }

    [RelayCommand]
    private async Task ReEnrollFingerprintAsync(MemberRowItem? row)
    {
        if (row is null)
        {
            return;
        }

        var window = _serviceProvider.GetRequiredService<ReEnrollFingerprintWindow>();
        window.Owner = System.Windows.Application.Current?.MainWindow;
        window.Initialize(row.Source);

        if (window.ShowDialog() == true)
        {
            await LoadMembersAsync();
            ShowBanner($"تم تحديث بصمة اللاعب \"{row.FullName}\" في قاعدة البيانات والذاكرة بنجاح ✓");
        }
    }

    [RelayCommand]
    private async Task DeleteMemberAsync(MemberRowItem? row)
    {
        if (row is null)
        {
            return;
        }

        var confirm = MessageBox.Show(
            $"هل أنت متأكد من حذف اللاعب \"{row.FullName}\" نهائياً؟\nسيتم حذف بياناته وبصمته من الجهاز وسجلاته المرتبطة.",
            "تأكيد حذف اللاعب",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No,
            MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            await _memberRepository.DeleteAsync(row.Id);
            await _fingerprintService.RemoveTemplateAsync(row.Id);
            await Task.WhenAll(LoadMembersAsync(), _liveCheckInViewModel.RefreshKpisAsync());
            ShowBanner($"تم حذف اللاعب \"{row.FullName}\" وإزالة بصمته من الذاكرة ✓");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to delete MemberId {MemberId}.", row.Id);
            ShowBanner($"تعذر حذف اللاعب: {ex.Message}", isError: true);
        }
    }

    private void ShowBanner(string message, bool isError = false)
    {
        _toastCts?.Cancel();
        _toastCts?.Dispose();
        _toastCts = new CancellationTokenSource();
        var ct = _toastCts.Token;

        StatusBannerMessage = message;
        IsStatusBannerError = isError;
        IsStatusBannerVisible = true;

        _ = HideBannerAfterDelayAsync(ct);
    }

    private async Task HideBannerAfterDelayAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(4), ct);
            IsStatusBannerVisible = false;
        }
        catch (OperationCanceledException)
        {
            // Replaced by newer banner.
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        _toastCts?.Cancel();
        _toastCts?.Dispose();
        _toastCts = null;

        _searchDebounceCts?.Cancel();
        _searchDebounceCts?.Dispose();
        _searchDebounceCts = null;

        _loadCts?.Cancel();
        _loadCts?.Dispose();
        _loadCts = null;

        GC.SuppressFinalize(this);
    }
}
