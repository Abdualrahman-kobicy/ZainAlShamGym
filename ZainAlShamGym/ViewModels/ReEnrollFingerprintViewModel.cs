using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ZainAlShamGym.Application.DTOs;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.Domain.Entities;
using ZainAlShamGym.Helpers;

namespace ZainAlShamGym.ViewModels;

public partial class ReEnrollFingerprintViewModel : ObservableObject
{
    private readonly IMemberRepository _memberRepository;
    private readonly IFingerprintService _fingerprintService;
    private readonly IAudioAlertService _audioAlertService;

    private Member? _member;
    private CancellationTokenSource? _enrollCts;
    private byte[]? _mergedTemplate;
    private bool _isInitialized;

    public ReEnrollFingerprintViewModel(
        IMemberRepository memberRepository,
        IFingerprintService fingerprintService,
        IAudioAlertService audioAlertService)
    {
        _memberRepository = memberRepository;
        _fingerprintService = fingerprintService;
        _audioAlertService = audioAlertService;
    }

    public Action<bool>? RequestClose { get; set; }

    [ObservableProperty]
    private string _memberName = string.Empty;

    [ObservableProperty]
    private string _memberPhone = string.Empty;

    [ObservableProperty]
    private int _enrollmentStep;

    [ObservableProperty]
    private string _enrollmentStatusMessage = "يرجى وضع الإصبع على الحساس (1/3)...";

    [ObservableProperty]
    private bool _isEnrollmentCompleted;

    [ObservableProperty]
    private bool _isEnrollmentFailed;

    [ObservableProperty]
    private bool _isEnrolling;

    [ObservableProperty]
    private bool _isSaving;

    [ObservableProperty]
    private BitmapSource? _fingerprintPreview;

    [ObservableProperty]
    private string? _errorMessage;

    public bool Step1Done => EnrollmentStep >= 1;
    public bool Step2Done => EnrollmentStep >= 2;
    public bool Step3Done => EnrollmentStep >= 3;
    public string EnrollmentStepBadge => $"{EnrollmentStep} / 3";

    partial void OnEnrollmentStepChanged(int value)
    {
        OnPropertyChanged(nameof(Step1Done));
        OnPropertyChanged(nameof(Step2Done));
        OnPropertyChanged(nameof(Step3Done));
        OnPropertyChanged(nameof(EnrollmentStepBadge));
    }

    public void Initialize(Member member)
    {
        if (_isInitialized)
        {
            return;
        }

        _isInitialized = true;
        _member = member;
        MemberName = member.FullName;
        MemberPhone = member.PhoneNumber;

        _fingerprintService.PauseIdentification();
        _fingerprintService.EnrollmentProgress += OnEnrollmentProgress;
        _ = StartEnrollmentAsync();
    }

    private async Task StartEnrollmentAsync()
    {
        _enrollCts?.Cancel();
        _enrollCts?.Dispose();
        _enrollCts = new CancellationTokenSource();
        var ct = _enrollCts.Token;

        ErrorMessage = null;
        IsEnrolling = true;
        IsEnrollmentCompleted = false;
        IsEnrollmentFailed = false;
        _mergedTemplate = null;
        EnrollmentStep = 0;

        try
        {
            var merged = await _fingerprintService.EnrollAsync(initialTapTemplate: null, ct);
            _mergedTemplate = merged;
            EnrollmentStep = 3;
            IsEnrollmentCompleted = true;
            IsEnrollmentFailed = false;
            EnrollmentStatusMessage = "تم تسجيل البصمة الجديدة بنجاح (3/3) — اضغط حفظ لتحديث بصمة اللاعب";
            await _audioAlertService.PlaySuccessAsync(ct);
        }
        catch (OperationCanceledException)
        {
            // Closed or restarted.
        }
        catch (Exception ex)
        {
            IsEnrollmentFailed = true;
            IsEnrollmentCompleted = false;
            EnrollmentStatusMessage = ex.Message;
            ErrorMessage = ex.Message;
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
        _ = StartEnrollmentAsync();
    }

    [RelayCommand]
    private async Task SaveNewFingerprintAsync()
    {
        if (_member is null || _mergedTemplate is not { Length: > 0 } || !IsEnrollmentCompleted)
        {
            ErrorMessage = "يرجى إكمال مسح البصمة 3 مرات (3/3) أولاً.";
            return;
        }

        IsSaving = true;
        ErrorMessage = null;
        try
        {
            await _memberRepository.UpdateFingerprintTemplateAsync(_member.Id, _mergedTemplate);
            await _fingerprintService.AddOrUpdateTemplateAsync(_member.Id, _mergedTemplate);
            await _audioAlertService.PlaySuccessAsync();
            RequestClose?.Invoke(true);
        }
        catch (Exception ex)
        {
            ErrorMessage = $"فشل تحديث البصمة: {ex.Message}";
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
        _fingerprintService.ResumeIdentification();
        _enrollCts?.Cancel();
        _enrollCts?.Dispose();
        _enrollCts = null;
    }
}
