using ZainAlShamGym.Domain.Enums;

namespace ZainAlShamGym.Application.DTOs;

public sealed record FingerprintConnectionStatus(
    FingerprintConnectionState State,
    int DeviceCount,
    int LoadedTemplatesCount,
    string StatusMessage,
    string? LastError = null)
{
    public string DisplayText => State.ToArabicDisplay();
}
