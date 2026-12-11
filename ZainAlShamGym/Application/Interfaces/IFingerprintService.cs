using ZainAlShamGym.Application.DTOs;

namespace ZainAlShamGym.Application.Interfaces;

public interface IFingerprintService : IDisposable, IAsyncDisposable
{
    bool IsConnected { get; }
    bool IsScanning { get; }
    bool IsEnrolling { get; }
    bool IsIdentificationPaused { get; }
    FingerprintConnectionStatus CurrentStatus { get; }

    event EventHandler<FingerprintConnectionStatus>? ConnectionStateChanged;
    event EventHandler<FingerprintScanResult>? FingerprintScanned;
    event EventHandler<FingerprintEnrollmentProgress>? EnrollmentProgress;

    Task<bool> InitializeAndStartAsync(CancellationToken ct = default);
    Task<bool> ReconnectAsync(CancellationToken ct = default);
    Task StopAsync();

    void PauseIdentification();
    void ResumeIdentification();

    Task<int> LoadTemplatesAsync(IEnumerable<MemberFingerprintTemplateDto> templates, CancellationToken ct = default);
    Task<bool> AddOrUpdateTemplateAsync(int memberId, byte[] template, CancellationToken ct = default);
    Task<bool> RemoveTemplateAsync(int memberId, CancellationToken ct = default);
    Task<int> GetLoadedTemplateCountAsync(CancellationToken ct = default);

    Task<byte[]> EnrollAsync(byte[]? initialTapTemplate = null, CancellationToken ct = default);
    void CancelEnrollment();
}
