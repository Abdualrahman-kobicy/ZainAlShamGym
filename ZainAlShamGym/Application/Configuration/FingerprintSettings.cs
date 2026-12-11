namespace ZainAlShamGym.Application.Configuration;

public sealed class FingerprintSettings
{
    public const int DefaultAllowedAutoResetSeconds = 7;
    public const int DefaultDeniedAutoResetSeconds = 10;
    public const int MinAutoResetSeconds = 3;
    public const int MaxAutoResetSeconds = 30;

    public int DeviceIndex { get; set; }
    public int DebounceCooldownSeconds { get; set; } = 3;
    public int AllowedAutoResetSeconds { get; set; } = DefaultAllowedAutoResetSeconds;
    public int DeniedAutoResetSeconds { get; set; } = DefaultDeniedAutoResetSeconds;
    public int AutoReconnectIntervalSeconds { get; set; } = 5;
    public int DuplicateAttendanceGuardMinutes { get; set; } = 1;
    public string SdkAssemblyPath { get; set; } = "libzkfpcsharp.dll";

    public int GetAllowedAutoResetSeconds() =>
        NormalizeAutoResetSeconds(AllowedAutoResetSeconds, DefaultAllowedAutoResetSeconds);

    public int GetDeniedAutoResetSeconds() =>
        NormalizeAutoResetSeconds(DeniedAutoResetSeconds, DefaultDeniedAutoResetSeconds);

    private static int NormalizeAutoResetSeconds(int configuredValue, int fallbackDefault) =>
        configuredValue <= 0
            ? fallbackDefault
            : Math.Clamp(configuredValue, MinAutoResetSeconds, MaxAutoResetSeconds);
}
