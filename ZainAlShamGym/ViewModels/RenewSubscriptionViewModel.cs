using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.Domain.Entities;
using ZainAlShamGym.Domain.Enums;

namespace ZainAlShamGym.ViewModels;

public partial class RenewSubscriptionViewModel : ObservableObject
{
    private readonly ISubscriptionPlanRepository _planRepository;
    private readonly IMemberRepository _memberRepository;
    private readonly IAudioAlertService _audioAlertService;

    private Member? _member;

    public RenewSubscriptionViewModel(
        ISubscriptionPlanRepository planRepository,
        IMemberRepository memberRepository,
        IAudioAlertService audioAlertService)
    {
        _planRepository = planRepository;
        _memberRepository = memberRepository;
        _audioAlertService = audioAlertService;
    }

    public Action<bool>? RequestClose { get; set; }
    public Member? RenewedMember { get; private set; }

    public ObservableCollection<SubscriptionPlanOption> Plans { get; } = new();

    [ObservableProperty]
    private string _memberName = string.Empty;

    [ObservableProperty]
    private string _memberPhone = string.Empty;

    [ObservableProperty]
    private string _currentExpiryDisplay = string.Empty;

    [ObservableProperty]
    private string _currentStatusDisplay = string.Empty;

    [ObservableProperty]
    private SubscriptionPlanOption? _selectedPlan;

    [ObservableProperty]
    private bool _isCustomPlanSelected;

    [ObservableProperty]
    private string _customDurationDaysText = "30";

    [ObservableProperty]
    private string _amountText = "150";

    [ObservableProperty]
    private string _newStartDateDisplay = string.Empty;

    [ObservableProperty]
    private string _newExpiryDateDisplay = string.Empty;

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

    partial void OnSelectedPaymentMethodChanged(PaymentMethod value)
    {
        OnPropertyChanged(nameof(IsCashSelected));
        OnPropertyChanged(nameof(IsElectronicSelected));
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
            AmountText = value.DefaultPrice.ToString("0.##", CultureInfo.InvariantCulture);
            CustomDurationDaysText = value.DurationDays.ToString(CultureInfo.InvariantCulture);
        }

        RecalculateRenewalDates();
    }

    partial void OnCustomDurationDaysTextChanged(string value)
    {
        if (IsCustomPlanSelected)
        {
            RecalculateRenewalDates();
        }
    }

    public async Task InitializeAsync(Member member)
    {
        _member = member;
        MemberName = member.FullName;
        MemberPhone = member.PhoneNumber;
        CurrentExpiryDisplay = member.ExpiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        CurrentStatusDisplay = member.StatusArabic;
        SelectedPaymentMethod = PaymentMethod.Cash;
        PaymentNote = string.Empty;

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

        SelectedPlan = Plans.FirstOrDefault(p =>
            !p.IsCustom && string.Equals(p.Name, member.SubscriptionType, StringComparison.Ordinal))
            ?? Plans.FirstOrDefault();

        RecalculateRenewalDates();
    }

    [RelayCommand]
    private async Task ConfirmRenewalAsync()
    {
        if (_member is null)
        {
            return;
        }

        ValidationError = null;

        if (SelectedPlan is null)
        {
            ValidationError = "يرجى اختيار خطة التجديد.";
            return;
        }

        if (!TryGetDurationDays(out var durationDays))
        {
            ValidationError = "يرجى إدخال عدد أيام صحيح (من 1 إلى 3650 يوم).";
            return;
        }

        var normalizedAmount = NormalizeDigits(AmountText).Trim();
        if (!decimal.TryParse(normalizedAmount, NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) || amount < 0)
        {
            ValidationError = "يرجى إدخال قيمة مبلغ صحيحة.";
            return;
        }

        IsSaving = true;
        try
        {
            var (newStartDate, newExpiryDate) = ComputeRenewalDates(durationDays);
            var subscriptionLabel = SelectedPlan.IsCustom
                ? $"مخصص ({durationDays} يوم)"
                : SelectedPlan.Name;

            await _memberRepository.RenewSubscriptionAsync(
                _member.Id,
                subscriptionLabel,
                amount,
                newStartDate,
                newExpiryDate,
                SelectedPaymentMethod,
                PaymentNote);

            RenewedMember = await _memberRepository.GetByIdAsync(_member.Id);
            await _audioAlertService.PlaySuccessAsync();
            RequestClose?.Invoke(true);
        }
        catch (Exception ex)
        {
            ValidationError = $"فشل تجديد الاشتراك: {ex.Message}";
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
        RequestClose?.Invoke(false);
    }

    private void RecalculateRenewalDates()
    {
        if (!TryGetDurationDays(out var days))
        {
            NewStartDateDisplay = "—";
            NewExpiryDateDisplay = "—";
            return;
        }

        var (start, expiry) = ComputeRenewalDates(days);
        NewStartDateDisplay = start.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        NewExpiryDateDisplay = expiry.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    private (DateTime NewStart, DateTime NewExpiry) ComputeRenewalDates(int durationDays)
    {
        if (_member is not null && _member.IsSubscriptionValid)
        {
            return (_member.StartDate.Date, _member.ExpiryDate.Date.AddDays(durationDays));
        }

        var today = DateTime.Today;
        return (today, today.AddDays(durationDays));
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
