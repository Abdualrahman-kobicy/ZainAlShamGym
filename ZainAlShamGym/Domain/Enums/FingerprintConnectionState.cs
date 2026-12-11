namespace ZainAlShamGym.Domain.Enums;

public enum FingerprintConnectionState
{
    Disconnected,
    Connecting,
    Connected,
    SdkMissing,
    Error
}

public static class FingerprintConnectionStateExtensions
{
    public static string ToArabicDisplay(this FingerprintConnectionState state)
    {
        return state switch
        {
            FingerprintConnectionState.Connected => "متصل (Live10R)",
            FingerprintConnectionState.Connecting => "جاري الاتصال بالجهاز...",
            FingerprintConnectionState.SdkMissing => "ملفات SDK غير متوفرة",
            FingerprintConnectionState.Error => "خطأ في جهاز البصمة",
            FingerprintConnectionState.Disconnected => "غير متصل",
            _ => "غير معروف"
        };
    }
}
