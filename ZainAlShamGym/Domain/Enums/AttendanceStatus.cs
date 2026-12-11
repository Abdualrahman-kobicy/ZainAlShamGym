namespace ZainAlShamGym.Domain.Enums;

public enum AttendanceStatus
{
    Allowed,
    DeniedExpired,
    DeniedInactive
}

public static class AttendanceStatusExtensions
{
    public const string AllowedCode = "Allowed";
    public const string DeniedExpiredCode = "Denied_Expired";
    public const string DeniedInactiveCode = "Denied_Inactive";

    public static string ToDatabaseValue(this AttendanceStatus status) => status switch
    {
        AttendanceStatus.Allowed => AllowedCode,
        AttendanceStatus.DeniedExpired => DeniedExpiredCode,
        AttendanceStatus.DeniedInactive => DeniedInactiveCode,
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, null)
    };

    public static AttendanceStatus FromDatabaseValue(string value) => value switch
    {
        AllowedCode => AttendanceStatus.Allowed,
        DeniedExpiredCode => AttendanceStatus.DeniedExpired,
        DeniedInactiveCode => AttendanceStatus.DeniedInactive,
        _ => AttendanceStatus.DeniedExpired
    };

    public static string ToArabicDisplay(this AttendanceStatus status) => status switch
    {
        AttendanceStatus.Allowed => "مسموح بالدخول",
        AttendanceStatus.DeniedExpired => "ممنوع (اشتراك منتهي)",
        AttendanceStatus.DeniedInactive => "ممنوع (حساب مجمّد)",
        _ => "غير معروف"
    };
}
