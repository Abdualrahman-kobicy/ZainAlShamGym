using Microsoft.Data.Sqlite;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.Domain.Entities;

namespace ZainAlShamGym.Infrastructure.Persistence.Repositories;

public sealed class SubscriptionPlanRepository : ISubscriptionPlanRepository
{
    private readonly SqliteConnectionFactory _connectionFactory;

    public SubscriptionPlanRepository(SqliteConnectionFactory connectionFactory)
    {
        _connectionFactory = connectionFactory;
    }

    public async Task<IReadOnlyList<SubscriptionPlan>> GetAllAsync(bool activeOnly = false, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = activeOnly
            ? "SELECT Id, Name, DurationDays, DefaultPrice, IsActive FROM SubscriptionPlans WHERE IsActive = 1 ORDER BY DurationDays ASC, Id ASC;"
            : "SELECT Id, Name, DurationDays, DefaultPrice, IsActive FROM SubscriptionPlans ORDER BY DurationDays ASC, Id ASC;";

        var results = new List<SubscriptionPlan>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            results.Add(MapPlan(reader));
        }

        return results;
    }

    public async Task<SubscriptionPlan?> GetByIdAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "SELECT Id, Name, DurationDays, DefaultPrice, IsActive FROM SubscriptionPlans WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@id", id);

        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        return await reader.ReadAsync(ct).ConfigureAwait(false) ? MapPlan(reader) : null;
    }

    public async Task<int> CreateAsync(SubscriptionPlan plan, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            INSERT INTO SubscriptionPlans (Name, DurationDays, DefaultPrice, IsActive)
            VALUES (@name, @durationDays, @defaultPrice, @isActive);
            SELECT last_insert_rowid();
            """;
        cmd.Parameters.AddWithValue("@name", plan.Name.Trim());
        cmd.Parameters.AddWithValue("@durationDays", plan.DurationDays);
        cmd.Parameters.AddWithValue("@defaultPrice", (double)plan.DefaultPrice);
        cmd.Parameters.AddWithValue("@isActive", plan.IsActive ? 1 : 0);

        var id = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false));
        plan.Id = id;
        return id;
    }

    public async Task UpdateAsync(SubscriptionPlan plan, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            UPDATE SubscriptionPlans
            SET Name = @name,
                DurationDays = @durationDays,
                DefaultPrice = @defaultPrice,
                IsActive = @isActive
            WHERE Id = @id;
            """;
        cmd.Parameters.AddWithValue("@id", plan.Id);
        cmd.Parameters.AddWithValue("@name", plan.Name.Trim());
        cmd.Parameters.AddWithValue("@durationDays", plan.DurationDays);
        cmd.Parameters.AddWithValue("@defaultPrice", (double)plan.DefaultPrice);
        cmd.Parameters.AddWithValue("@isActive", plan.IsActive ? 1 : 0);

        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "DELETE FROM SubscriptionPlans WHERE Id = @id;";
        cmd.Parameters.AddWithValue("@id", id);

        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private static SubscriptionPlan MapPlan(SqliteDataReader reader) => new()
    {
        Id = reader.GetInt32(0),
        Name = reader.GetString(1),
        DurationDays = reader.GetInt32(2),
        DefaultPrice = Convert.ToDecimal(reader.GetDouble(3)),
        IsActive = reader.GetInt32(4) == 1
    };
}
