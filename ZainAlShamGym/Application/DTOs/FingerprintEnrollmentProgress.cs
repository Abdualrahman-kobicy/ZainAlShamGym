namespace ZainAlShamGym.Application.DTOs;

public sealed record FingerprintEnrollmentProgress(
    int CurrentStep,
    int TotalSteps,
    bool IsCompleted,
    bool IsFailed,
    string StatusMessage,
    byte[]? MergedTemplate = null,
    byte[]? FingerprintImage = null,
    int ImageWidth = 0,
    int ImageHeight = 0);
