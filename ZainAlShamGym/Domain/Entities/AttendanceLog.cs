using ZainAlShamGym.Domain.Enums;

namespace ZainAlShamGym.Domain.Entities;

public sealed class AttendanceLog
{
    public int Id { get; set; }
    public int MemberId { get; set; }
    public DateTime ScanTime { get; set; }
    public AttendanceStatus Status { get; set; }
    public string? Note { get; set; }
    public string? StaffNote { get; set; }
}
