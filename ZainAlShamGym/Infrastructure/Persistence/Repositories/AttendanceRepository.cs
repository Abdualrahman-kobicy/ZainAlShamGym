using System.Globalization;
using Microsoft.Data.Sqlite;
using ZainAlShamGym.Application.DTOs;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.Domain.Entities;
using ZainAlShamGym.Domain.Enums;

namespace ZainAlShamGym.Infrastructure.Persistence.Repositories;

public sealed class AttendanceRepository : IAttendanceRepository
{
    private const string IsoDateTimeFormat = "yyyy-MM-ddTHH:mm:ss.fff";

    private readonly SqliteConnectionFactory _connectionFactory;

    public AttendanceRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<int> LogAttendanceAsync(AttendanceLog log, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO AttendanceLogs (MemberId, ScanTime, Status, Note)
            VALUES (@memberId, @scanTime, @status, @note);
            SELECT last_insert_rowid();
            """;

        cmd.Parameters.AddWithValue("@memberId", log.MemberId);
        cmd.Parameters.AddWithValue("@scanTime", log.ScanTime.ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture));
        cmd.Parameters.AddWithValue("@status", log.Status.ToDatabaseValue());
        cmd.Parameters.AddWithValue("@note", string.IsNullOrWhiteSpace(log.Note) ? DBNull.Value : log.Note);

        var id = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false), CultureInfo.InvariantCulture);
        log.Id = id;
        return id;
    }

    public async Task<bool> HasRecentLogAsync(
        int memberId,
        TimeSpan window,
        AttendanceStatus status,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();

        var cutoff = DateTime.Now.Subtract(window).ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);

        cmd.CommandText = """
            SELECT EXISTS(
                SELECT 1 FROM AttendanceLogs
                WHERE MemberId = @memberId
                  AND Status = @status
                  AND ScanTime >= @cutoff
            );
            """;
        cmd.Parameters.AddWithValue("@memberId", memberId);
        cmd.Parameters.AddWithValue("@status", status.ToDatabaseValue());
        cmd.Parameters.AddWithValue("@cutoff", cutoff);

        var exists = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false), CultureInfo.InvariantCulture);
        return exists == 1;
    }

    public async Task<(int Count, DateTime? LastEntryAt)> GetTodayAllowedSummaryAsync(
        int memberId,
        DateTime localDate,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();

        var dayStart = localDate.Date.ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);
        var dayEnd = localDate.Date.AddDays(1).ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);

        cmd.CommandText = """
            SELECT COUNT(*), MAX(ScanTime)
            FROM AttendanceLogs
            WHERE MemberId = @memberId
              AND Status = @status
              AND ScanTime >= @dayStart
              AND ScanTime < @dayEnd;
            """;
        cmd.Parameters.AddWithValue("@memberId", memberId);
        cmd.Parameters.AddWithValue("@status", AttendanceStatusExtensions.AllowedCode);
        cmd.Parameters.AddWithValue("@dayStart", dayStart);
        cmd.Parameters.AddWithValue("@dayEnd", dayEnd);

        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var count = reader.GetInt32(0);
            DateTime? lastEntryAt = reader.IsDBNull(1)
                ? null
                : DateTime.Parse(reader.GetString(1), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal);
            return (count, lastEntryAt);
        }

        return (0, null);
    }

    public async Task<IReadOnlyList<AttendanceLogDetailDto>> GetLogsByDateRangeAsync(
        DateTime fromDate,
        DateTime toDate,
        AttendanceStatus? statusFilter = null,
        string? noteSearch = null,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();

        var fromStr = fromDate.Date.ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);
        var toStr = toDate.Date.AddDays(1).AddMilliseconds(-1).ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);

        var statusClause = statusFilter.HasValue ? "AND a.Status = @status" : string.Empty;
        var hasNoteSearch = !string.IsNullOrWhiteSpace(noteSearch);
        var searchClause = hasNoteSearch ? "AND (a.Note LIKE @q OR m.FullName LIKE @q)" : string.Empty;

        cmd.CommandText = $"""
            SELECT a.Id, a.MemberId, m.FullName, m.PhoneNumber, m.SubscriptionType,
                   m.ExpiryDate, a.ScanTime, a.Status, a.Note
            FROM AttendanceLogs a
            INNER JOIN Members m ON m.Id = a.MemberId
            WHERE a.ScanTime >= @fromDate AND a.ScanTime <= @toDate
            {statusClause}
            {searchClause}
            ORDER BY a.ScanTime DESC, a.Id DESC;
            """;

        cmd.Parameters.AddWithValue("@fromDate", fromStr);
        cmd.Parameters.AddWithValue("@toDate", toStr);
        if (statusFilter.HasValue)
        {
            cmd.Parameters.AddWithValue("@status", statusFilter.Value.ToDatabaseValue());
        }

        if (hasNoteSearch && noteSearch is not null)
        {
            cmd.Parameters.AddWithValue("@q", $"%{noteSearch.Trim()}%");
        }

        var results = new List<AttendanceLogDetailDto>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            results.Add(new AttendanceLogDetailDto
            {
                Id = reader.GetInt32(0),
                MemberId = reader.GetInt32(1),
                MemberName = reader.GetString(2),
                PhoneNumber = reader.GetString(3),
                SubscriptionType = reader.GetString(4),
                ExpiryDate = DateTime.Parse(reader.GetString(5), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal),
                ScanTime = DateTime.Parse(reader.GetString(6), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal),
                Status = AttendanceStatusExtensions.FromDatabaseValue(reader.GetString(7)),
                Note = reader.IsDBNull(8) ? null : reader.GetString(8)
            });
        }

        return results;
    }

    public async Task<int> GetTodayAllowedCountAsync(CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();

        var todayStart = DateTime.Today.ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);
        var todayEnd = DateTime.Today.AddDays(1).AddMilliseconds(-1).ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);

        cmd.CommandText = """
            SELECT COUNT(*) FROM AttendanceLogs
            WHERE Status = @status AND ScanTime >= @todayStart AND ScanTime <= @todayEnd;
            """;
        cmd.Parameters.AddWithValue("@status", AttendanceStatusExtensions.AllowedCode);
        cmd.Parameters.AddWithValue("@todayStart", todayStart);
        cmd.Parameters.AddWithValue("@todayEnd", todayEnd);

        return Convert.ToInt32(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false), CultureInfo.InvariantCulture);
    }
}
