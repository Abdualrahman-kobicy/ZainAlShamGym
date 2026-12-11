using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZainAlShamGym.Application.DTOs;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.Domain.Entities;
using ZainAlShamGym.Domain.Enums;
using ZainAlShamGym.Helpers;

namespace ZainAlShamGym.ViewModels;

public sealed record SubscriptionPlanOption(
    int Id,
    string Name,
    int DurationDays,
    decimal DefaultPrice,
    bool IsCustom)
{
    public override string ToString() => IsCustom
        ? Name
        : $"{Name} — {DefaultPrice:N0} ل.س";
}

public partial class RegisterMemberViewModel : ObservableObject
{
    private readonly ISubscriptionPlanRepository _planRepository;
    private readonly IMemberRepository _memberRepository;
    private readonly IFingerprintService _fingerprintService;
    private readonly IAudioAlertService _audioAlertService;

    private CancellationTokenSource? _enrollCts;
    private byte[]? _mergedTemplate;
    private byte[]? _initialTapTemplate;
    private bool _isInitialized;

    public RegisterMemberViewModel(
        ISubscriptionPlanRepository planRepository,
        IMemberRepository memberRepository,
        IFingerprintService fingerprintService,
        IAudioAlertService audioAlertService)
    {
        _planRepository = planRepository;
        _memberRepository = memberRepository;
        _fingerprintService = fingerprintService;
        _audioAlertService = audioAlertService;

        RegistrationDate = DateTime.Now;
        RegistrationDateDisplay = RegistrationDate.ToString("yyyy-MM-dd  HH:mm", CultureInfo.InvariantCulture);
    }

    public Action<bool>? RequestClose { get; set; }
    public Member? SavedMember { get; private set; }

    public ObservableCollection<SubscriptionPlanOption> Plans { get; } = new();

    [ObservableProperty]
    private string _fullName = string.Empty;

    [ObservableProperty]
    private string _phoneNumber = string.Empty;

    [ObservableProperty]
    private DateTime _registrationDate;

    [ObservableProperty]
    private string _registrationDateDisplay = string.Empty;

    [ObservableProperty]
    private SubscriptionPlanOption? _selectedPlan;

    [ObservableProperty]
    private bool _isCustomPlanSelected;

    [ObservableProperty]
    private string _customDurationDaysText = "30";

    [ObservableProperty]
    private string _subscriptionPriceText = "150";

    [ObservableProperty]
    private string _startDateDisplay = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    [ObservableProperty]
    private string _expiryDateDisplay = DateTime.Today.AddDays(30).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    [ObservableProperty]
    private int _enrollmentStep;

    [ObservableProperty]
    private string _enrollmentStatusMessage = "جاري تحضير مسح البصمة (1/3)...";

    [ObservableProperty]
    private bool _isEnrollmentCompleted;

    [ObservableProperty]
    private bool _isEnrollmentFailed;

    [ObservableProperty]
    private bool _isEnrolling;

    [ObservableProperty]
    private BitmapSource? _fingerprintPreview;

    [ObservableProperty]
    private string? _validationError;

    [ObservableProperty]
    private bool _isSaving;

    [ObservableProperty]
    private PaymentMethod _selectedPaymentMethod = PaymentMethod.Cash;

    [ObservableProperty]
    private string _paymentNote = string.Empty;

    public bool IsCashSelected
    {
        get => SelectedPaymentMethod == PaymentMethod.Cash;
        set
        {
            if (value)
            {
                SelectedPaymentMethod = PaymentMethod.Cash;
            }
        }
    }

    public bool IsElectronicSelected
    {
        get => SelectedPaymentMethod == PaymentMethod.Electronic;
        set
        {
            if (value)
            {
                SelectedPaymentMethod = PaymentMethod.Electronic;
            }
        }
    }

    public bool Step1Done => EnrollmentStep >= 1;
    public bool Step2Done => EnrollmentStep >= 2;
    public bool Step3Done => EnrollmentStep >= 3;
    public string EnrollmentStepBadge => $"{EnrollmentStep} / 3";

    partial void OnSelectedPaymentMethodChanged(PaymentMethod value)
    {
        OnPropertyChanged(nameof(IsCashSelected));
        OnPropertyChanged(nameof(IsElectronicSelected));
    }

    partial void OnEnrollmentStepChanged(int value)
    {
        OnPropertyChanged(nameof(Step1Done));
        OnPropertyChanged(nameof(Step2Done));
        OnPropertyChanged(nameof(Step3Done));
        OnPropertyChanged(nameof(EnrollmentStepBadge));
    }

    partial void OnSelectedPlanChanged(SubscriptionPlanOption? value)
    {
        if (value is null)
        {
            return;
        }

        IsCustomPlanSelected = value.IsCustom;
        if (!value.IsCustom)
        {
            SubscriptionPriceText = value.DefaultPrice.ToString("0.##", CultureInfo.InvariantCulture);
            CustomDurationDaysText = value.DurationDays.ToString(CultureInfo.InvariantCulture);
        }

        RecalculateDates();
    }

    partial void OnCustomDurationDaysTextChanged(string value)
    {
        if (IsCustomPlanSelected)
        {
            RecalculateDates();
        }
    }

    public async Task InitializeAsync(
        byte[]? initialTapTemplate,
        byte[]? initialImage,
        int imageWidth,
        int imageHeight)
    {
        if (_isInitialized)
        {
            return;
        }

        _isInitialized = true;
        _initialTapTemplate = initialTapTemplate;
        FingerprintPreview = FingerprintImageHelper.ToBitmapSource(initialImage, imageWidth, imageHeight);

        await LoadPlansAsync();

        _fingerprintService.EnrollmentProgress += OnEnrollmentProgress;
        _ = StartEnrollmentInternalAsync(initialTapTemplate);
    }

    private async Task LoadPlansAsync()
    {
        var dbPlans = await _planRepository.GetAllAsync(activeOnly: true);
        Plans.Clear();

        foreach (var plan in dbPlans)
        {
            Plans.Add(new SubscriptionPlanOption(
                plan.Id,
                plan.Name,
                plan.DurationDays,
                plan.DefaultPrice,
                IsCustom: false));
        }

        Plans.Add(new SubscriptionPlanOption(
            Id: -1,
            Name: "مدة مخصصة (تحديد عدد الأيام)",
            DurationDays: 30,
            DefaultPrice: 0m,
            IsCustom: true));

        SelectedPlan = Plans.FirstOrDefault();
    }

    private async Task StartEnrollmentInternalAsync(byte[]? initialTapTemplate)
    {
        _enrollCts?.Cancel();
        _enrollCts?.Dispose();
        _enrollCts = new CancellationTokenSource();
        var ct = _enrollCts.Token;

        IsEnrolling = true;
        IsEnrollmentCompleted = false;
        IsEnrollmentFailed = false;
        _mergedTemplate = null;
        EnrollmentStep = initialTapTemplate is { Length: > 0 } ? 1 : 0;

        try
        {
            var merged = await _fingerprintService.EnrollAsync(initialTapTemplate, ct);
            _mergedTemplate = merged;
            EnrollmentStep = 3;
            IsEnrollmentCompleted = true;
            IsEnrollmentFailed = false;
            EnrollmentStatusMessage = "تم تسجيل البصمة بنجاح (3/3) — يمكنك حفظ بيانات اللاعب الآن";
            await _audioAlertService.PlaySuccessAsync(ct);
        }
        catch (OperationCanceledException)
        {
            // Modal closed or enrollment restarted.
        }
        catch (Exception ex)
        {
            IsEnrollmentFailed = true;
            IsEnrollmentCompleted = false;
            EnrollmentStatusMessage = ex.Message;
            await _audioAlertService.PlayErrorAsync();
        }
        finally
        {
            IsEnrolling = false;
        }
    }

    private void OnEnrollmentProgress(object? sender, FingerprintEnrollmentProgress progress)
    {
        var dispatcher = System.Windows.Application.Current?.Dispatcher;
        if (dispatcher is null)
        {
            ApplyProgress(progress);
            return;
        }

        _ = dispatcher.InvokeAsync(() => ApplyProgress(progress));
    }

    private void ApplyProgress(FingerprintEnrollmentProgress progress)
    {
        if (progress.CurrentStep > EnrollmentStep)
        {
            _ = _audioAlertService.PlayTapAsync();
        }

        EnrollmentStep = progress.CurrentStep;
        EnrollmentStatusMessage = progress.StatusMessage;
        IsEnrollmentFailed = progress.IsFailed;

        if (progress.FingerprintImage is { Length: > 0 } && progress.ImageWidth > 0 && progress.ImageHeight > 0)
        {
            FingerprintPreview = FingerprintImageHelper.ToBitmapSource(
                progress.FingerprintImage,
                progress.ImageWidth,
                progress.ImageHeight);
        }

        if (progress.IsCompleted && progress.MergedTemplate is { Length: > 0 })
        {
            _mergedTemplate = progress.MergedTemplate;
            IsEnrollmentCompleted = true;
        }
    }

    [RelayCommand]
    private void RestartEnrollment()
    {
        _initialTapTemplate = null;
        _ = StartEnrollmentInternalAsync(null);
    }

    [RelayCommand]
    private async Task SaveMemberAsync()
    {
        ValidationError = null;

        var trimmedName = FullName.Trim();
        if (trimmedName.Length < 2)
        {
            ValidationError = "يرجى إدخال الاسم الكامل للاعب (حرفين على الأقل).";
            return;
        }

        var normalizedPhone = NormalizeDigits(PhoneNumber).Trim();
        if (!IsValidPhoneNumber(normalizedPhone))
        {
            ValidationError = "يرجى إدخال رقم جوال صحيح يحتوي على أرقام فقط (7 إلى 15 خانة).";
            return;
        }

        if (SelectedPlan is null)
        {
            ValidationError = "يرجى اختيار نوع الاشتراك.";
            return;
        }

        if (!TryGetDurationDays(out var durationDays))
        {
            ValidationError = "يرجى إدخال عدد أيام صحيح للاشتراك (من 1 إلى 3650 يوم).";
            return;
        }

        var normalizedPrice = NormalizeDigits(SubscriptionPriceText).Trim();
        if (!decimal.TryParse(normalizedPrice, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) || price < 0)
        {
            ValidationError = "يرجى إدخال سعر اشتراك صحيح.";
            return;
        }

        if (_mergedTemplate is not { Length: > 0 } || !IsEnrollmentCompleted)
        {
            ValidationError = "يرجى إكمال مسح البصمة 3 مرات (3/3) قبل حفظ اللاعب.";
            return;
        }

        IsSaving = true;
        try
        {
            var startDate = DateTime.Today;
            var expiryDate = startDate.AddDays(durationDays);
            var subscriptionLabel = SelectedPlan.IsCustom
                ? $"مخصص ({durationDays} يوم)"
                : SelectedPlan.Name;

            var member = new Member
            {
                FullName = trimmedName,
                PhoneNumber = normalizedPhone,
                FingerprintTemplate = _mergedTemplate,
                RegistrationDate = RegistrationDate,
                SubscriptionType = subscriptionLabel,
                SubscriptionPrice = price,
                StartDate = startDate,
                ExpiryDate = expiryDate,
                IsActive = true,
                CreatedAt = DateTime.Now
            };

            var normalizedPaymentNote = string.IsNullOrWhiteSpace(PaymentNote) ? null : PaymentNote.Trim();
            if (normalizedPaymentNote is { Length: > 250 })
            {
                normalizedPaymentNote = normalizedPaymentNote[..250];
            }

            var payment = new Payment
            {
                SubscriptionType = subscriptionLabel,
                Amount = price,
                PaymentDate = DateTime.Now,
                PreviousExpiryDate = null,
                NewExpiryDate = expiryDate,
                PaymentMethod = SelectedPaymentMethod,
                Note = normalizedPaymentNote
            };

            var newMemberId = await _memberRepository.RegisterMemberWithPaymentAsync(
                member,
                payment,
                SelectedPaymentMethod,
                normalizedPaymentNote);
            member.Id = newMemberId;

            await _fingerprintService.AddOrUpdateTemplateAsync(newMemberId, _mergedTemplate);
            await _audioAlertService.PlaySuccessAsync();

            SavedMember = member;
            RequestClose?.Invoke(true);
        }
        catch (Exception ex)
        {
            ValidationError = $"حدث خطأ أثناء حفظ بيانات اللاعب: {ex.Message}";
            await _audioAlertService.PlayErrorAsync();
        }
        finally
        {
            IsSaving = false;
        }
    }

    [RelayCommand]
    private void Cancel()
    {
        Cleanup();
        RequestClose?.Invoke(false);
    }

    public void Cleanup()
    {
        _fingerprintService.EnrollmentProgress -= OnEnrollmentProgress;
        _fingerprintService.CancelEnrollment();
        _enrollCts?.Cancel();
        _enrollCts?.Dispose();
        _enrollCts = null;
    }

    private void RecalculateDates()
    {
        var startDate = DateTime.Today;
        StartDateDisplay = startDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        if (TryGetDurationDays(out var days))
        {
            ExpiryDateDisplay = startDate.AddDays(days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }
        else
        {
            ExpiryDateDisplay = "—";
        }
    }

    private bool TryGetDurationDays(out int durationDays)
    {
        if (SelectedPlan is not null && !SelectedPlan.IsCustom)
        {
            durationDays = SelectedPlan.DurationDays;
            return durationDays > 0;
        }

        var normalized = NormalizeDigits(CustomDurationDaysText).Trim();
        return int.TryParse(normalized, NumberStyles.Integer, CultureInfo.InvariantCulture, out durationDays)
               && durationDays is >= 1 and <= 3650;
    }

    private static bool IsValidPhoneNumber(string phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return false;
        }

        var digitsOnly = phone.StartsWith('+') ? phone[1..] : phone;
        return digitsOnly.Length is >= 7 and <= 15 && digitsOnly.All(char.IsAsciiDigit);
    }

    private static string NormalizeDigits(string input)
    {
        if (string.IsNullOrEmpty(input))
        {
            return string.Empty;
        }

        var chars = input.ToCharArray();
        for (var i = 0; i < chars.Length; i++)
        {
            if (chars[i] is >= '\u0660' and <= '\u0669')
            {
                chars[i] = (char)('0' + (chars[i] - '\u0660'));
            }
            else if (chars[i] is >= '\u06F0' and <= '\u06F9')
            {
                chars[i] = (char)('0' + (chars[i] - '\u06F0'));
            }
        }

        return new string(chars);
    }
}
