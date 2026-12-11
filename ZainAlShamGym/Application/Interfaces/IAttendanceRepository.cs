using ZainAlShamGym.Application.DTOs;
using ZainAlShamGym.Domain.Entities;
using ZainAlShamGym.Domain.Enums;

namespace ZainAlShamGym.Application.Interfaces;

public interface IAttendanceRepository
{
    Task<int> LogAttendanceAsync(AttendanceLog log, CancellationToken ct = default);
    Task<bool> HasRecentLogAsync(int memberId, TimeSpan window, AttendanceStatus status, CancellationToken ct = default);
    Task<(int Count, DateTime? LastEntryAt)> GetTodayAllowedSummaryAsync(
        int memberId,
        DateTime localDate,
        CancellationToken ct = default);
    Task<IReadOnlyList<AttendanceLogDetailDto>> GetLogsByDateRangeAsync(
        DateTime fromDate,
        DateTime toDate,
        AttendanceStatus? statusFilter = null,
        string? noteSearch = null,
        CancellationToken ct = default);
    Task<int> GetTodayAllowedCountAsync(CancellationToken ct = default);
}
