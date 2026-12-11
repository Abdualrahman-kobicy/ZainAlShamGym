using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using ZainAlShamGym.Application.DTOs;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.Domain.Entities;
using ZainAlShamGym.Infrastructure.Persistence;

namespace ZainAlShamGym.ViewModels;

public partial class SettingsBackupViewModel : ObservableObject
{
    private readonly ISubscriptionPlanRepository _planRepository;
    private readonly IBackupService _backupService;
    private readonly IMemberRepository _memberRepository;
    private readonly IFingerprintService _fingerprintService;
    private readonly IAudioAlertService _audioAlertService;
    private readonly SqliteConnectionFactory _connectionFactory;
    private readonly DatabaseInitializer _databaseInitializer;
    private readonly ILogger<SettingsBackupViewModel> _logger;

    private int? _editingPlanId;

    public SettingsBackupViewModel(
        ISubscriptionPlanRepository planRepository,
        IBackupService backupService,
        IMemberRepository memberRepository,
        IFingerprintService fingerprintService,
        IAudioAlertService audioAlertService,
        SqliteConnectionFactory connectionFactory,
        DatabaseInitializer databaseInitializer,
        ILogger<SettingsBackupViewModel> logger)
    {
        _planRepository = planRepository;
        _backupService = backupService;
        _memberRepository = memberRepository;
        _fingerprintService = fingerprintService;
        _audioAlertService = audioAlertService;
        _connectionFactory = connectionFactory;
        _databaseInitializer = databaseInitializer;
        _logger = logger;

        DatabasePath = _connectionFactory.DatabasePath;
        BackupDirectoryPath = _backupService.GetBackupDirectory();
    }

    public Action<bool>? OnAudioMuteSynced { get; set; }

    public ObservableCollection<SubscriptionPlan> Plans { get; } = new();
    public ObservableCollection<BackupFileInfoDto> Backups { get; } = new();

    [ObservableProperty]
    private string _databasePath = string.Empty;

    [ObservableProperty]
    private string _backupDirectoryPath = string.Empty;

    // Plan Editor Fields
    [ObservableProperty]
    private string _planName = string.Empty;

    [ObservableProperty]
    private string _planDurationDaysText = "30";

    [ObservableProperty]
    private string _planDefaultPriceText = "150";

    [ObservableProperty]
    private bool _planIsActive = true;

    [ObservableProperty]
    private bool _isEditingPlan;

    // Audio Settings
    [ObservableProperty]
    private bool _isMuted;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private string? _statusMessage;

    [ObservableProperty]
    private bool _isStatusError;

    [ObservableProperty]
    private bool _isStatusVisible;

    public string PlanFormTitle => IsEditingPlan ? "تعديل باقة الاشتراك" : "إضافة باقة اشتراك جديدة";
    public string PlanSaveButtonText => IsEditingPlan ? "حفظ التعديلات" : "إضافة الباقة";

    partial void OnIsEditingPlanChanged(bool value)
    {
        OnPropertyChanged(nameof(PlanFormTitle));
        OnPropertyChanged(nameof(PlanSaveButtonText));
    }

    partial void OnIsMutedChanged(bool value)
    {
        _audioAlertService.IsMuted = value;
        OnAudioMuteSynced?.Invoke(value);
    }

    public async Task LoadAsync()
    {
        try
        {
            IsMuted = _audioAlertService.IsMuted;

            await Task.WhenAll(LoadPlansAsync(), LoadBackupsAsync());
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load settings and backups.");
            ShowStatus($"تعذر تحميل الإعدادات والنسخ الاحتياطية: {ex.Message}", isError: true);
        }
    }

    private async Task LoadPlansAsync()
    {
        var list = await _planRepository.GetAllAsync(activeOnly: false);
        Plans.Clear();
        foreach (var plan in list)
        {
            Plans.Add(plan);
        }
    }

    private async Task LoadBackupsAsync()
    {
        var files = await _backupService.GetAvailableBackupsAsync();
        Backups.Clear();
        foreach (var file in files)
        {
            Backups.Add(file);
        }
    }

    [RelayCommand]
    private async Task SavePlanAsync()
    {
        var trimmedName = PlanName.Trim();
        if (trimmedName.Length < 2)
        {
            ShowStatus("يرجى إدخال اسم باقة صحيح.", isError: true);
            return;
        }

        if (!int.TryParse(NormalizeDigits(PlanDurationDaysText).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var days)
            || days is < 1 or > 3650)
        {
            ShowStatus("يرجى إدخال عدد أيام صحيح (من 1 إلى 3650).", isError: true);
            return;
        }

        if (!decimal.TryParse(NormalizeDigits(PlanDefaultPriceText).Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var price)
            || price < 0)
        {
            ShowStatus("يرجى إدخال سعر صحيح للباقة.", isError: true);
            return;
        }

        try
        {
            if (_editingPlanId.HasValue)
            {
                await _planRepository.UpdateAsync(new SubscriptionPlan
                {
                    Id = _editingPlanId.Value,
                    Name = trimmedName,
                    DurationDays = days,
                    DefaultPrice = price,
                    IsActive = PlanIsActive
                });

                ShowStatus($"تم تحديث الباقة \"{trimmedName}\" بنجاح ✓");
            }
            else
            {
                await _planRepository.CreateAsync(new SubscriptionPlan
                {
                    Name = trimmedName,
                    DurationDays = days,
                    DefaultPrice = price,
                    IsActive = PlanIsActive
                });

                ShowStatus($"تمت إضافة الباقة \"{trimmedName}\" بنجاح ✓");
            }

            ClearPlanForm();
            await LoadPlansAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save subscription plan.");
            ShowStatus($"تعذر حفظ الباقة: {ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private void EditPlan(SubscriptionPlan? plan)
    {
        if (plan is null)
        {
            return;
        }

        _editingPlanId = plan.Id;
        PlanName = plan.Name;
        PlanDurationDaysText = plan.DurationDays.ToString(CultureInfo.InvariantCulture);
        PlanDefaultPriceText = plan.DefaultPrice.ToString("0.##", CultureInfo.InvariantCulture);
        PlanIsActive = plan.IsActive;
        IsEditingPlan = true;
    }

    [RelayCommand]
    private void ClearPlanForm()
    {
        _editingPlanId = null;
        PlanName = string.Empty;
        PlanDurationDaysText = "30";
        PlanDefaultPriceText = "150";
        PlanIsActive = true;
        IsEditingPlan = false;
    }

    [RelayCommand]
    private async Task TogglePlanActiveAsync(SubscriptionPlan? plan)
    {
        if (plan is null)
        {
            return;
        }

        try
        {
            plan.IsActive = !plan.IsActive;
            await _planRepository.UpdateAsync(plan);
            await LoadPlansAsync();
            ShowStatus(plan.IsActive
                ? $"تم تفعيل الباقة \"{plan.Name}\" ✓"
                : $"تم تعطيل الباقة \"{plan.Name}\"");
        }
        catch (Exception ex)
        {
            ShowStatus($"تعذر تغيير حالة الباقة: {ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private async Task DeletePlanAsync(SubscriptionPlan? plan)
    {
        if (plan is null)
        {
            return;
        }

        var confirm = MessageBox.Show(
            $"هل تريد حذف باقة \"{plan.Name}\"؟",
            "تأكيد حذف الباقة",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No,
            MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        try
        {
            await _planRepository.DeleteAsync(plan.Id);
            if (_editingPlanId == plan.Id)
            {
                ClearPlanForm();
            }
            await LoadPlansAsync();
            ShowStatus($"تم حذف الباقة \"{plan.Name}\" ✓");
        }
        catch (Exception ex)
        {
            ShowStatus($"تعذر حذف الباقة: {ex.Message}", isError: true);
        }
    }

    [RelayCommand]
    private Task TestSuccessAudioAsync() => _audioAlertService.PlaySuccessAsync();

    [RelayCommand]
    private Task TestErrorAudioAsync() => _audioAlertService.PlayErrorAsync();

    [RelayCommand]
    private async Task CreateManualBackupAsync()
    {
        IsBusy = true;
        try
        {
            var createdPath = await _backupService.CreateManualBackupAsync();
            await LoadBackupsAsync();
            ShowStatus($"تم إنشاء نسخة احتياطية بنجاح: {Path.GetFileName(createdPath)} ✓");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Manual backup failed.");
            ShowStatus($"فشل إنشاء النسخة الاحتياطية: {ex.Message}", isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ExportBackupAsAsync()
    {
        var dialog = new SaveFileDialog
        {
            Title = "حفظ نسخة احتياطية من قاعدة بيانات نادي زين الشام الرياضي",
            Filter = "SQLite Database (*.db)|*.db",
            FileName = $"ZainAlShamGym_Export_{DateTime.Now:yyyyMMdd_HHmm}.db",
            InitialDirectory = BackupDirectoryPath
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await _backupService.CreateManualBackupAsync(dialog.FileName);
            await LoadBackupsAsync();
            ShowStatus($"تم تصدير النسخة الاحتياطية إلى {dialog.FileName} ✓");
        }
        catch (Exception ex)
        {
            ShowStatus($"فشل تصدير النسخة الاحتياطية: {ex.Message}", isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task RestoreFromExternalFileAsync()
    {
        var dialog = new OpenFileDialog
        {
            Title = "اختر ملف النسخة الاحتياطية للاستعادة",
            Filter = "SQLite Database (*.db)|*.db",
            InitialDirectory = BackupDirectoryPath
        };

        if (dialog.ShowDialog() != true)
        {
            return;
        }

        await ExecuteRestoreAsync(dialog.FileName, Path.GetFileName(dialog.FileName));
    }

    [RelayCommand]
    private async Task RestoreBackupAsync(BackupFileInfoDto? backup)
    {
        if (backup is null)
        {
            return;
        }

        await ExecuteRestoreAsync(backup.FullPath, backup.FileName);
    }

    private async Task ExecuteRestoreAsync(string filePath, string displayName)
    {
        var confirm = MessageBox.Show(
            $"هل أنت متأكد من استعادة النسخة الاحتياطية:\n{displayName}\n\n" +
            "سيتم استبدال قاعدة البيانات الحالية (مع أخذ نسخة وقائية تلقائية قبل الاستعادة) وإعادة تحميل جميع بصمات اللاعبين.",
            "تأكيد استعادة النسخة الاحتياطية",
            MessageBoxButton.YesNo,
            MessageBoxImage.Warning,
            MessageBoxResult.No,
            MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading);

        if (confirm != MessageBoxResult.Yes)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await _backupService.RestoreBackupAsync(filePath);
            await _databaseInitializer.InitializeAsync();

            var templates = await _memberRepository.GetActiveTemplatesAsync();
            var loaded = await _fingerprintService.LoadTemplatesAsync(templates);

            await Task.WhenAll(LoadPlansAsync(), LoadBackupsAsync());
            ShowStatus($"تمت استعادة النسخة بنجاح وإعادة تحميل {loaded} بصمة في الذاكرة ✓");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Database restore failed from {FilePath}", filePath);
            ShowStatus($"فشلت عملية الاستعادة: {ex.Message}", isError: true);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void ShowStatus(string message, bool isError = false)
    {
        StatusMessage = message;
        IsStatusError = isError;
        IsStatusVisible = true;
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
