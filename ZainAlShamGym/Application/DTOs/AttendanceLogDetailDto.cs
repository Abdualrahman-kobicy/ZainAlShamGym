using ZainAlShamGym.Domain.Enums;

namespace ZainAlShamGym.Application.DTOs;

public sealed class AttendanceLogDetailDto
{
    public int Id { get; set; }
    public int MemberId { get; set; }
    public string MemberName { get; set; } = string.Empty;
    public string PhoneNumber { get; set; } = string.Empty;
    public string SubscriptionType { get; set; } = string.Empty;
    public DateTime ExpiryDate { get; set; }
    public DateTime ScanTime { get; set; }
    public AttendanceStatus Status { get; set; }
    public string? Note { get; set; }

    public bool IsRepeatEntryToday =>
        !string.IsNullOrWhiteSpace(Note)
        && (Note.Contains("دخول ثاني لليوم", StringComparison.Ordinal)
            || Note.Contains("دخول ثالث لليوم", StringComparison.Ordinal)
            || (Note.Contains("دخول رقم ", StringComparison.Ordinal) && Note.Contains(" لليوم", StringComparison.Ordinal)));

    public string StatusDisplay => Status.ToArabicDisplay();
    public string ScanTimeFormatted => ScanTime.ToString("yyyy-MM-dd HH:mm:ss");
}
