using System.Globalization;
using Microsoft.Data.Sqlite;
using ZainAlShamGym.Application.DTOs;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.Domain.Enums;

namespace ZainAlShamGym.Infrastructure.Persistence.Repositories;

public sealed class PaymentRepository : IPaymentRepository
{
    private const string IsoDateTimeFormat = "yyyy-MM-ddTHH:mm:ss.fff";

    private readonly SqliteConnectionFactory _connectionFactory;

    public PaymentRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<PaymentDetailDto>> GetByDateRangeAsync(
        DateTime fromDate,
        DateTime toDate,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();

        var fromStr = fromDate.Date.ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);
        var toStr = toDate.Date.AddDays(1).AddMilliseconds(-1).ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);

        cmd.CommandText = """
            SELECT p.Id, p.MemberId, m.FullName, m.PhoneNumber, p.SubscriptionType,
                   p.Amount, p.PaymentDate, p.PreviousExpiryDate, p.NewExpiryDate,
                   p.PaymentMethod, p.Note
            FROM Payments p
            INNER JOIN Members m ON m.Id = p.MemberId
            WHERE p.PaymentDate >= @fromDate AND p.PaymentDate <= @toDate
            ORDER BY p.PaymentDate DESC, p.Id DESC;
            """;
        cmd.Parameters.AddWithValue("@fromDate", fromStr);
        cmd.Parameters.AddWithValue("@toDate", toStr);

        return await ReadDetailsAsync(cmd, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PaymentDetailDto>> GetByMemberIdAsync(
        int memberId,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT p.Id, p.MemberId, m.FullName, m.PhoneNumber, p.SubscriptionType,
                   p.Amount, p.PaymentDate, p.PreviousExpiryDate, p.NewExpiryDate,
                   p.PaymentMethod, p.Note
            FROM Payments p
            INNER JOIN Members m ON m.Id = p.MemberId
            WHERE p.MemberId = @memberId
            ORDER BY p.PaymentDate DESC, p.Id DESC;
            """;
        cmd.Parameters.AddWithValue("@memberId", memberId);

        return await ReadDetailsAsync(cmd, ct).ConfigureAwait(false);
    }

    public async Task<RevenueSummaryDto> GetRevenueSummaryAsync(
        DateTime fromDate,
        DateTime toDate,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();

        var todayStart = DateTime.Today.ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);
        var todayEnd = DateTime.Today.AddDays(1).AddMilliseconds(-1).ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);

        var monthStartDate = new DateTime(DateTime.Today.Year, DateTime.Today.Month, 1);
        var monthStart = monthStartDate.ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);
        var monthEnd = monthStartDate.AddMonths(1).AddMilliseconds(-1).ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);

        var rangeStart = fromDate.Date.ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);
        var rangeEnd = toDate.Date.AddDays(1).AddMilliseconds(-1).ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);

        cmd.CommandText = """
            SELECT
                COALESCE((SELECT SUM(Amount) FROM Payments WHERE PaymentDate >= @todayStart AND PaymentDate <= @todayEnd), 0.0),
                COALESCE((SELECT SUM(Amount) FROM Payments WHERE PaymentDate >= @monthStart AND PaymentDate <= @monthEnd), 0.0),
                COALESCE((SELECT SUM(Amount) FROM Payments WHERE PaymentDate >= @rangeStart AND PaymentDate <= @rangeEnd), 0.0),
                COALESCE((SELECT SUM(Amount) FROM Payments WHERE PaymentDate >= @rangeStart AND PaymentDate <= @rangeEnd AND (PaymentMethod IS NULL OR PaymentMethod <> @electronicMethod COLLATE NOCASE)), 0.0),
                COALESCE((SELECT SUM(Amount) FROM Payments WHERE PaymentDate >= @rangeStart AND PaymentDate <= @rangeEnd AND PaymentMethod = @electronicMethod COLLATE NOCASE), 0.0),
                (SELECT COUNT(*) FROM Payments WHERE PaymentDate >= @rangeStart AND PaymentDate <= @rangeEnd);
            """;

        cmd.Parameters.AddWithValue("@todayStart", todayStart);
        cmd.Parameters.AddWithValue("@todayEnd", todayEnd);
        cmd.Parameters.AddWithValue("@monthStart", monthStart);
        cmd.Parameters.AddWithValue("@monthEnd", monthEnd);
        cmd.Parameters.AddWithValue("@rangeStart", rangeStart);
        cmd.Parameters.AddWithValue("@rangeEnd", rangeEnd);
        cmd.Parameters.AddWithValue("@electronicMethod", PaymentMethodExtensions.ElectronicCode);

        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            return new RevenueSummaryDto(
                Convert.ToDecimal(reader.GetDouble(0)),
                Convert.ToDecimal(reader.GetDouble(1)),
                Convert.ToDecimal(reader.GetDouble(2)),
                Convert.ToDecimal(reader.GetDouble(3)),
                Convert.ToDecimal(reader.GetDouble(4)),
                reader.GetInt32(5));
        }

        return new RevenueSummaryDto(0m, 0m, 0m, 0m, 0m, 0);
    }

    private static async Task<IReadOnlyList<PaymentDetailDto>> ReadDetailsAsync(
        SqliteCommand cmd,
        CancellationToken ct)
    {
        var results = new List<PaymentDetailDto>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            results.Add(new PaymentDetailDto
            {
                Id = reader.GetInt32(0),
                MemberId = reader.GetInt32(1),
                MemberName = reader.GetString(2),
                PhoneNumber = reader.GetString(3),
                SubscriptionType = reader.GetString(4),
                Amount = Convert.ToDecimal(reader.GetDouble(5)),
                PaymentDate = DateTime.Parse(reader.GetString(6), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal),
                PreviousExpiryDate = reader.IsDBNull(7)
                    ? null
                    : DateTime.Parse(reader.GetString(7), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal),
                NewExpiryDate = DateTime.Parse(reader.GetString(8), CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal),
                PaymentMethod = reader.IsDBNull(9)
                    ? PaymentMethod.Cash
                    : PaymentMethodExtensions.FromDatabaseValue(reader.GetString(9)),
                Note = reader.IsDBNull(10) ? null : reader.GetString(10)
            });
        }

        return results;
    }
}
