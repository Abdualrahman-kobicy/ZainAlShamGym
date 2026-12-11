using System.Globalization;
using Microsoft.Data.Sqlite;
using ZainAlShamGym.Application.DTOs;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.Domain.Entities;
using ZainAlShamGym.Domain.Enums;

namespace ZainAlShamGym.Infrastructure.Persistence.Repositories;

public sealed class MemberRepository : IMemberRepository
{
    private const string IsoDateFormat = "yyyy-MM-dd";
    private const string IsoDateTimeFormat = "yyyy-MM-ddTHH:mm:ss.fff";

    private readonly SqliteConnectionFactory _connectionFactory;

    public MemberRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<Member>> GetAllAsync(CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT Id, FullName, PhoneNumber, FingerprintTemplate, RegistrationDate,
                   SubscriptionType, SubscriptionPrice, StartDate, ExpiryDate, IsActive, CreatedAt
            FROM Members
            ORDER BY Id DESC;
            """;

        var members = new List<Member>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            members.Add(MapMember(reader));
        }

        return members;
    }

    public async Task<IReadOnlyList<MemberFingerprintTemplateDto>> GetActiveTemplatesAsync(CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT Id, FullName, FingerprintTemplate
            FROM Members
            WHERE length(FingerprintTemplate) > 0
            ORDER BY Id ASC;
            """;

        var list = new List<MemberFingerprintTemplateDto>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var id = reader.GetInt32(0);
            var fullName = reader.GetString(1);
            var template = (byte[])reader[2];
            list.Add(new MemberFingerprintTemplateDto(id, fullName, template));
        }

        return list;
    }

    public async Task<Member?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT Id, FullName, PhoneNumber, FingerprintTemplate, RegistrationDate,
                   SubscriptionType, SubscriptionPrice, StartDate, ExpiryDate, IsActive, CreatedAt
            FROM Members
            WHERE Id = @id;
            """;
        cmd.Parameters.AddWithValue("@id", id);

        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await reader.ReadAsync(ct).ConfigureAwait(false) ? MapMember(reader) : null;
    }

    public async Task<IReadOnlyList<Member>> SearchAsync(
        string? searchTerm,
        MemberFilterStatus filter,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();

        var todayStr = DateTime.Today.ToString(IsoDateFormat, CultureInfo.InvariantCulture);
        var soonStr = DateTime.Today.AddDays(3).ToString(IsoDateFormat, CultureInfo.InvariantCulture);

        var whereClauses = new List<string>();
        if (!string.IsNullOrWhiteSpace(searchTerm))
        {
            whereClauses.Add("(FullName LIKE @term OR PhoneNumber LIKE @term)");
            cmd.Parameters.AddWithValue("@term", $"%{searchTerm.Trim()}%");
        }

        switch (filter)
        {
            case MemberFilterStatus.Active:
                whereClauses.Add("IsActive = 1 AND substr(ExpiryDate, 1, 10) >= @today");
                cmd.Parameters.AddWithValue("@today", todayStr);
                break;

            case MemberFilterStatus.Expired:
                whereClauses.Add("(IsActive = 0 OR substr(ExpiryDate, 1, 10) < @today)");
                cmd.Parameters.AddWithValue("@today", todayStr);
                break;

            case MemberFilterStatus.ExpiringSoon:
                whereClauses.Add("IsActive = 1 AND substr(ExpiryDate, 1, 10) >= @today AND substr(ExpiryDate, 1, 10) <= @soon");
                cmd.Parameters.AddWithValue("@today", todayStr);
                cmd.Parameters.AddWithValue("@soon", soonStr);
                break;

            case MemberFilterStatus.All:
            default:
                break;
        }

        var whereSql = whereClauses.Count > 0
            ? "WHERE " + string.Join(" AND ", whereClauses)
            : string.Empty;

        cmd.CommandText = $"""
            SELECT Id, FullName, PhoneNumber, FingerprintTemplate, RegistrationDate,
                   SubscriptionType, SubscriptionPrice, StartDate, ExpiryDate, IsActive, CreatedAt
            FROM Members
            {whereSql}
            ORDER BY Id DESC;
            """;

        var members = new List<Member>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            members.Add(MapMember(reader));
        }

        return members;
    }

    public async Task<DashboardKpiDto> GetDashboardKpisAsync(CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);

        var todayDate = DateTime.Today.ToString(IsoDateFormat, CultureInfo.InvariantCulture);
        var soonDate = DateTime.Today.AddDays(3).ToString(IsoDateFormat, CultureInfo.InvariantCulture);
        var todayStart = DateTime.Today.ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);
        var todayEnd = DateTime.Today.AddDays(1).AddMilliseconds(-1).ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT
                (SELECT COUNT(*) FROM AttendanceLogs
                 WHERE Status = @allowedStatus AND ScanTime >= @todayStart AND ScanTime <= @todayEnd),
                (SELECT COUNT(*) FROM Members
                 WHERE IsActive = 1 AND substr(ExpiryDate, 1, 10) >= @todayDate),
                (SELECT COUNT(*) FROM Members
                 WHERE IsActive = 0 OR substr(ExpiryDate, 1, 10) < @todayDate),
                (SELECT COUNT(*) FROM Members
                 WHERE IsActive = 1 AND substr(ExpiryDate, 1, 10) >= @todayDate AND substr(ExpiryDate, 1, 10) <= @soonDate);
            """;

        cmd.Parameters.AddWithValue("@allowedStatus", AttendanceStatusExtensions.AllowedCode);
        cmd.Parameters.AddWithValue("@todayStart", todayStart);
        cmd.Parameters.AddWithValue("@todayEnd", todayEnd);
        cmd.Parameters.AddWithValue("@todayDate", todayDate);
        cmd.Parameters.AddWithValue("@soonDate", soonDate);

        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            return new DashboardKpiDto(
                reader.GetInt32(0),
                reader.GetInt32(1),
                reader.GetInt32(2),
                reader.GetInt32(3));
        }

        return new DashboardKpiDto(0, 0, 0, 0);
    }

    public async Task<int> RegisterMemberWithPaymentAsync(
        Member member,
        Payment initialPayment,
        PaymentMethod paymentMethod,
        string? paymentNote,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct).ConfigureAwait(false);

        try
        {
            await using var insertMemberCmd = connection.CreateCommand();
            insertMemberCmd.Transaction = transaction;
            insertMemberCmd.CommandText = """
                INSERT INTO Members (
                    FullName, PhoneNumber, FingerprintTemplate, RegistrationDate,
                    SubscriptionType, SubscriptionPrice, StartDate, ExpiryDate, IsActive, CreatedAt
                )
                VALUES (
                    @fullName, @phoneNumber, @template, @registrationDate,
                    @subscriptionType, @subscriptionPrice, @startDate, @expiryDate, @isActive, @createdAt
                );
                SELECT last_insert_rowid();
                """;

            insertMemberCmd.Parameters.AddWithValue("@fullName", member.FullName.Trim());
            insertMemberCmd.Parameters.AddWithValue("@phoneNumber", member.PhoneNumber.Trim());
            insertMemberCmd.Parameters.Add("@template", SqliteType.Blob).Value = member.FingerprintTemplate;
            insertMemberCmd.Parameters.AddWithValue("@registrationDate", FormatDateTime(member.RegistrationDate));
            insertMemberCmd.Parameters.AddWithValue("@subscriptionType", member.SubscriptionType.Trim());
            insertMemberCmd.Parameters.AddWithValue("@subscriptionPrice", (double)member.SubscriptionPrice);
            insertMemberCmd.Parameters.AddWithValue("@startDate", FormatDate(member.StartDate));
            insertMemberCmd.Parameters.AddWithValue("@expiryDate", FormatDate(member.ExpiryDate));
            insertMemberCmd.Parameters.AddWithValue("@isActive", member.IsActive ? 1 : 0);
            insertMemberCmd.Parameters.AddWithValue("@createdAt", FormatDateTime(member.CreatedAt));

            var newMemberId = Convert.ToInt32(await insertMemberCmd.ExecuteScalarAsync(ct).ConfigureAwait(false), CultureInfo.InvariantCulture);
            member.Id = newMemberId;

            var normalizedNote = NormalizePaymentNote(paymentNote);
            initialPayment.MemberId = newMemberId;
            initialPayment.PaymentMethod = paymentMethod;
            initialPayment.Note = normalizedNote;

            await using var insertPaymentCmd = connection.CreateCommand();
            insertPaymentCmd.Transaction = transaction;
            insertPaymentCmd.CommandText = """
                INSERT INTO Payments (
                    MemberId, SubscriptionType, Amount, PaymentDate, PreviousExpiryDate, NewExpiryDate, PaymentMethod, Note
                )
                VALUES (
                    @memberId, @subscriptionType, @amount, @paymentDate, @previousExpiryDate, @newExpiryDate, @paymentMethod, @note
                );
                SELECT last_insert_rowid();
                """;

            insertPaymentCmd.Parameters.AddWithValue("@memberId", initialPayment.MemberId);
            insertPaymentCmd.Parameters.AddWithValue("@subscriptionType", initialPayment.SubscriptionType.Trim());
            insertPaymentCmd.Parameters.AddWithValue("@amount", (double)initialPayment.Amount);
            insertPaymentCmd.Parameters.AddWithValue("@paymentDate", FormatDateTime(initialPayment.PaymentDate));
            insertPaymentCmd.Parameters.AddWithValue(
                "@previousExpiryDate",
                initialPayment.PreviousExpiryDate.HasValue
                    ? FormatDate(initialPayment.PreviousExpiryDate.Value)
                    : DBNull.Value);
            insertPaymentCmd.Parameters.AddWithValue("@newExpiryDate", FormatDate(initialPayment.NewExpiryDate));
            insertPaymentCmd.Parameters.AddWithValue("@paymentMethod", paymentMethod.ToDatabaseValue());
            insertPaymentCmd.Parameters.AddWithValue("@note", normalizedNote is null ? DBNull.Value : normalizedNote);

            initialPayment.Id = Convert.ToInt32(await insertPaymentCmd.ExecuteScalarAsync(ct).ConfigureAwait(false), CultureInfo.InvariantCulture);

            await transaction.CommitAsync(ct).ConfigureAwait(false);
            return newMemberId;
        }
        catch
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            throw;
        }
    }

    public async Task RenewSubscriptionAsync(
        int memberId,
        string subscriptionType,
        decimal amount,
        DateTime newStartDate,
        DateTime newExpiryDate,
        PaymentMethod paymentMethod,
        string? paymentNote,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct).ConfigureAwait(false);

        try
        {
            string? previousExpiry = null;
            await using (var selectCmd = connection.CreateCommand())
            {
                selectCmd.Transaction = transaction;
                selectCmd.CommandText = "SELECT ExpiryDate FROM Members WHERE Id = @id;";
                selectCmd.Parameters.AddWithValue("@id", memberId);
                var result = await selectCmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
                if (result is null || result == DBNull.Value)
                {
                    throw new InvalidOperationException($"لم يتم العثور على اللاعب برقم المعرف {memberId}.");
                }

                previousExpiry = Convert.ToString(result, CultureInfo.InvariantCulture);
            }

            await using (var updateCmd = connection.CreateCommand())
            {
                updateCmd.Transaction = transaction;
                updateCmd.CommandText = """
                    UPDATE Members
                    SET SubscriptionType = @subscriptionType,
                        SubscriptionPrice = @amount,
                        StartDate = @startDate,
                        ExpiryDate = @expiryDate,
                        IsActive = 1
                    WHERE Id = @id;
                    """;

                updateCmd.Parameters.AddWithValue("@id", memberId);
                updateCmd.Parameters.AddWithValue("@subscriptionType", subscriptionType.Trim());
                updateCmd.Parameters.AddWithValue("@amount", (double)amount);
                updateCmd.Parameters.AddWithValue("@startDate", FormatDate(newStartDate));
                updateCmd.Parameters.AddWithValue("@expiryDate", FormatDate(newExpiryDate));

                await updateCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            var normalizedNote = NormalizePaymentNote(paymentNote);

            await using (var paymentCmd = connection.CreateCommand())
            {
                paymentCmd.Transaction = transaction;
                paymentCmd.CommandText = """
                    INSERT INTO Payments (
                        MemberId, SubscriptionType, Amount, PaymentDate, PreviousExpiryDate, NewExpiryDate, PaymentMethod, Note
                    )
                    VALUES (
                        @memberId, @subscriptionType, @amount, @paymentDate, @previousExpiryDate, @newExpiryDate, @paymentMethod, @note
                    );
                    """;

                paymentCmd.Parameters.AddWithValue("@memberId", memberId);
                paymentCmd.Parameters.AddWithValue("@subscriptionType", subscriptionType.Trim());
                paymentCmd.Parameters.AddWithValue("@amount", (double)amount);
                paymentCmd.Parameters.AddWithValue("@paymentDate", FormatDateTime(DateTime.Now));
                paymentCmd.Parameters.AddWithValue(
                    "@previousExpiryDate",
                    string.IsNullOrWhiteSpace(previousExpiry) ? DBNull.Value : previousExpiry);
                paymentCmd.Parameters.AddWithValue("@newExpiryDate", FormatDate(newExpiryDate));
                paymentCmd.Parameters.AddWithValue("@paymentMethod", paymentMethod.ToDatabaseValue());
                paymentCmd.Parameters.AddWithValue("@note", normalizedNote is null ? DBNull.Value : normalizedNote);

                await paymentCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
            }

            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            throw;
        }
    }

    private static string? NormalizePaymentNote(string? note)
    {
        if (string.IsNullOrWhiteSpace(note))
        {
            return null;
        }

        var trimmed = note.Trim();
        return trimmed.Length > 250 ? trimmed[..250] : trimmed;
    }

    public async Task UpdateInfoAsync(
        int memberId,
        string fullName,
        string phoneNumber,
        bool isActive,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE Members
            SET FullName = @fullName,
                PhoneNumber = @phoneNumber,
                IsActive = @isActive
            WHERE Id = @id;
            """;

        cmd.Parameters.AddWithValue("@id", memberId);
        cmd.Parameters.AddWithValue("@fullName", fullName.Trim());
        cmd.Parameters.AddWithValue("@phoneNumber", phoneNumber.Trim());
        cmd.Parameters.AddWithValue("@isActive", isActive ? 1 : 0);

        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task UpdateMemberDetailsAsync(
        int memberId,
        string fullName,
        string phoneNumber,
        string subscriptionType,
        decimal subscriptionPrice,
        DateTime startDate,
        DateTime expiryDate,
        bool isActive,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE Members
            SET FullName = @fullName,
                PhoneNumber = @phoneNumber,
                SubscriptionType = @subscriptionType,
                SubscriptionPrice = @subscriptionPrice,
                StartDate = @startDate,
                ExpiryDate = @expiryDate,
                IsActive = @isActive
            WHERE Id = @id;
            """;

        cmd.Parameters.AddWithValue("@id", memberId);
        cmd.Parameters.AddWithValue("@fullName", fullName.Trim());
        cmd.Parameters.AddWithValue("@phoneNumber", phoneNumber.Trim());
        cmd.Parameters.AddWithValue("@subscriptionType", subscriptionType.Trim());
        cmd.Parameters.AddWithValue("@subscriptionPrice", (double)subscriptionPrice);
        cmd.Parameters.AddWithValue("@startDate", FormatDate(startDate));
        cmd.Parameters.AddWithValue("@expiryDate", FormatDate(expiryDate));
        cmd.Parameters.AddWithValue("@isActive", isActive ? 1 : 0);

        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task UpdateFingerprintTemplateAsync(
        int memberId,
        byte[] fingerprintTemplate,
        CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE Members
            SET FingerprintTemplate = @template
            WHERE Id = @id;
            """;

        cmd.Parameters.AddWithValue("@id", memberId);
        cmd.Parameters.Add("@template", SqliteType.Blob).Value = fingerprintTemplate;

        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task DeleteAsync(int memberId, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM Members WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@id", memberId);

        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private static Member MapMember(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        FullName = reader.GetString(1),
        PhoneNumber = reader.GetString(2),
        FingerprintTemplate = reader.IsDBNull(3) ? Array.Empty<byte>() : (byte[])reader[3],
        RegistrationDate = ParseDate(reader.GetString(4)),
        SubscriptionType = reader.GetString(5),
        SubscriptionPrice = Convert.ToDecimal(reader.GetDouble(6)),
        StartDate = ParseDate(reader.GetString(7)),
        ExpiryDate = ParseDate(reader.GetString(8)),
        IsActive = reader.GetInt32(9) == 1,
        CreatedAt = ParseDate(reader.GetString(10))
    };

    private static string FormatDate(DateTime value) =>
        value.ToString(IsoDateFormat, CultureInfo.InvariantCulture);

    private static string FormatDateTime(DateTime value) =>
        value.ToString(IsoDateTimeFormat, CultureInfo.InvariantCulture);

    private static DateTime ParseDate(string value) =>
        DateTime.Parse(value, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal);
}
