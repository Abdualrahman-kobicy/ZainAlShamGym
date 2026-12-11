using System.Collections.ObjectModel;
using System.Globalization;
using System.Windows.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.Domain.Entities;

namespace ZainAlShamGym.ViewModels;

public partial class EditMemberViewModel : ObservableObject
{
    private readonly IMemberRepository _memberRepository;
    private readonly ISubscriptionPlanRepository _planRepository;

    private Member? _member;
    private bool _isInitializing;

    public EditMemberViewModel(
        IMemberRepository memberRepository,
        ISubscriptionPlanRepository planRepository)
    {
        _memberRepository = memberRepository;
        _planRepository = planRepository;
    }

    public Action<bool>? RequestClose { get; set; }
    public ObservableCollection<SubscriptionPlanOption> Plans { get; } = new();

    [ObservableProperty]
    private int _memberId;

    [ObservableProperty]
    private string _fullName = string.Empty;

    [ObservableProperty]
    private string _phoneNumber = string.Empty;

    [ObservableProperty]
    private SubscriptionPlanOption? _selectedPlan;

    [ObservableProperty]
    private bool _isCustomPlanSelected;

    [ObservableProperty]
    private string _customDurationDaysText = "30";

    [ObservableProperty]
    private string _subscriptionType = string.Empty;

    [ObservableProperty]
    private string _subscriptionPriceText = string.Empty;

    [ObservableProperty]
    private DateTime _startDate = DateTime.Today;

    [ObservableProperty]
    private DateTime _expiryDate = DateTime.Today;

    public DateTime? StartDateInput
    {
        get => StartDate;
        set
        {
            if (value.HasValue)
            {
                StartDate = value.Value.Date;
            }
            else
            {
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(
                    DispatcherPriority.ContextIdle,
                    new Action(() => OnPropertyChanged(nameof(StartDateInput))));
            }
        }
    }

    public DateTime? ExpiryDateInput
    {
        get => ExpiryDate;
        set
        {
            if (value.HasValue)
            {
                ExpiryDate = value.Value.Date;
            }
            else
            {
                System.Windows.Application.Current?.Dispatcher.BeginInvoke(
                    DispatcherPriority.ContextIdle,
                    new Action(() => OnPropertyChanged(nameof(ExpiryDateInput))));
            }
        }
    }

    [ObservableProperty]
    private bool _isActive = true;

    [ObservableProperty]
    private string _remainingDaysPreview = "—";

    [ObservableProperty]
    private bool _isPreviewActiveValid;

    [ObservableProperty]
    private string? _validationError;

    [ObservableProperty]
    private bool _isSaving;

    partial void OnSelectedPlanChanged(SubscriptionPlanOption? value)
    {
        if (value is null)
        {
            return;
        }

        IsCustomPlanSelected = value.IsCustom;

        if (_isInitializing)
        {
            return;
        }

        if (!value.IsCustom)
        {
            SubscriptionType = value.Name;
            SubscriptionPriceText = value.DefaultPrice.ToString("0.##", CultureInfo.InvariantCulture);
            CustomDurationDaysText = value.DurationDays.ToString(CultureInfo.InvariantCulture);

            var newStart = DateTime.Today;
            StartDate = newStart;
            ExpiryDate = newStart.AddDays(value.DurationDays);
        }
        else
        {
            if (int.TryParse(NormalizeDigits(CustomDurationDaysText).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var days)
                && days is >= 1 and <= 3650)
            {
                var newStart = DateTime.Today;
                StartDate = newStart;
                ExpiryDate = newStart.AddDays(days);
                SubscriptionType = $"مخصص ({days} يوم)";
            }
        }
    }

    partial void OnCustomDurationDaysTextChanged(string value)
    {
        if (_isInitializing || !IsCustomPlanSelected)
        {
            return;
        }

        if (int.TryParse(NormalizeDigits(value).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var days)
            && days is >= 1 and <= 3650)
        {
            ExpiryDate = StartDate.Date.AddDays(days);
            SubscriptionType = $"مخصص ({days} يوم)";
        }
    }

    partial void OnStartDateChanged(DateTime value)
    {
        OnPropertyChanged(nameof(StartDateInput));

        if (_isInitializing)
        {
            return;
        }

        if (SelectedPlan is { IsCustom: false })
        {
            ExpiryDate = value.Date.AddDays(SelectedPlan.DurationDays);
        }
        else if (IsCustomPlanSelected
                 && int.TryParse(NormalizeDigits(CustomDurationDaysText).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var days)
                 && days is >= 1 and <= 3650)
        {
            ExpiryDate = value.Date.AddDays(days);
        }
    }

    partial void OnExpiryDateChanged(DateTime value)
    {
        OnPropertyChanged(nameof(ExpiryDateInput));
        UpdateRemainingDaysPreview();
    }

    partial void OnIsActiveChanged(bool value)
    {
        UpdateRemainingDaysPreview();
    }

    public async Task InitializeAsync(Member member)
    {
        _isInitializing = true;
        try
        {
            _member = member;
            MemberId = member.Id;
            FullName = member.FullName;
            PhoneNumber = member.PhoneNumber;
            SubscriptionType = member.SubscriptionType;
            SubscriptionPriceText = member.SubscriptionPrice.ToString("0.##", CultureInfo.InvariantCulture);
            StartDate = member.StartDate.Date;
            ExpiryDate = member.ExpiryDate.Date;
            IsActive = member.IsActive;

            var existingDays = Math.Max(1, (member.ExpiryDate.Date - member.StartDate.Date).Days);
            CustomDurationDaysText = existingDays.ToString(CultureInfo.InvariantCulture);

            var dbPlans = await _planRepository.GetAllAsync(activeOnly: false);
            Plans.Clear();

            foreach (var plan in dbPlans.Where(p => p.IsActive || string.Equals(p.Name, member.SubscriptionType, StringComparison.OrdinalIgnoreCase)))
            {
                Plans.Add(new SubscriptionPlanOption(
                    plan.Id,
                    plan.Name,
                    plan.DurationDays,
                    plan.DefaultPrice,
                    IsCustom: false));
            }

            var matchedPlan = Plans.FirstOrDefault(p =>
                string.Equals(p.Name, member.SubscriptionType, StringComparison.OrdinalIgnoreCase));

            if (matchedPlan is null && !string.IsNullOrWhiteSpace(member.SubscriptionType))
            {
                matchedPlan = new SubscriptionPlanOption(
                    Id: 0,
                    Name: member.SubscriptionType,
                    DurationDays: existingDays,
                    DefaultPrice: member.SubscriptionPrice,
                    IsCustom: false);
                Plans.Insert(0, matchedPlan);
            }

            Plans.Add(new SubscriptionPlanOption(
                Id: -1,
                Name: "مدة مخصصة (تحديد عدد الأيام)",
                DurationDays: existingDays,
                DefaultPrice: member.SubscriptionPrice,
                IsCustom: true));

            SelectedPlan = matchedPlan ?? Plans.FirstOrDefault();
            IsCustomPlanSelected = SelectedPlan?.IsCustom == true;
        }
        finally
        {
            _isInitializing = false;
        }

        UpdateRemainingDaysPreview();
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (_member is null)
        {
            return;
        }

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

        var trimmedType = (SelectedPlan is not null && !SelectedPlan.IsCustom
                ? SelectedPlan.Name
                : SubscriptionType)
            .Trim();
        if (string.IsNullOrWhiteSpace(trimmedType))
        {
            ValidationError = "يرجى تحديد نوع الاشتراك.";
            return;
        }

        if (IsCustomPlanSelected)
        {
            if (!int.TryParse(NormalizeDigits(CustomDurationDaysText).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var customDays)
                || customDays is < 1 or > 3650)
            {
                ValidationError = "يرجى إدخال عدد أيام صحيح للاشتراك المخصص (من 1 إلى 3650 يوم).";
                return;
            }
            trimmedType = $"مخصص ({customDays} يوم)";
        }

        var normalizedPrice = NormalizeDigits(SubscriptionPriceText).Trim();
        if (!decimal.TryParse(normalizedPrice, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) || price < 0)
        {
            ValidationError = "يرجى إدخال سعر اشتراك صحيح.";
            return;
        }

        if (ExpiryDate.Date < StartDate.Date)
        {
            ValidationError = "تاريخ الانتهاء يجب أن يكون مساوياً أو بعد تاريخ البدء.";
            return;
        }

        IsSaving = true;
        try
        {
            await _memberRepository.UpdateMemberDetailsAsync(
                _member.Id,
                trimmedName,
                normalizedPhone,
                trimmedType,
                price,
                StartDate.Date,
                ExpiryDate.Date,
                IsActive);

            RequestClose?.Invoke(true);
        }
        catch (Exception ex)
        {
            ValidationError = $"تعذر حفظ التعديلات: {ex.Message}";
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

    private void UpdateRemainingDaysPreview()
    {
        if (!IsActive)
        {
            IsPreviewActiveValid = false;
            RemainingDaysPreview = "الحساب مجمّد (غير فعال)";
            return;
        }

        var diffDays = (ExpiryDate.Date - DateTime.Today).Days;
        if (diffDays >= 0)
        {
            IsPreviewActiveValid = true;
            RemainingDaysPreview = $"متبقي {diffDays} يوم";
        }
        else
        {
            IsPreviewActiveValid = false;
            RemainingDaysPreview = $"منتهي منذ {Math.Abs(diffDays)} يوم";
        }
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
