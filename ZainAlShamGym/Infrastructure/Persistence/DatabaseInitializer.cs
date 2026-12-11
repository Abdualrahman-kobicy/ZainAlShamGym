using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZainAlShamGym.Application.Configuration;

namespace ZainAlShamGym.Infrastructure.Persistence;

public sealed class DatabaseInitializer
{
    public const int TargetSchemaVersion = 1;

    private readonly SqliteConnectionFactory _connectionFactory;
    private readonly AppSettings _appSettings;
    private readonly ILogger<DatabaseInitializer> _logger;

    public DatabaseInitializer(
        SqliteConnectionFactory connectionFactory,
        IOptions<AppSettings> appSettings,
        ILogger<DatabaseInitializer> logger)
    {
        _connectionFactory = connectionFactory;
        _appSettings = appSettings.Value;
        _logger = logger;
    }

    public async Task InitializeAsync(CancellationToken ct = default)
    {
        var dbPath = _connectionFactory.DatabasePath;
        var dbExistedBefore = File.Exists(dbPath) && new FileInfo(dbPath).Length > 0;

        await using var connection = await _connectionFactory.CreateOpenConnectionAsync(ct).ConfigureAwait(false);

        await using (var walCommand = connection.CreateCommand())
        {
            walCommand.CommandText = "PRAGMA journal_mode = WAL; PRAGMA synchronous = NORMAL;";
            await walCommand.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        if (!dbExistedBefore)
        {
            await EnsureBaseSchemaAsync(connection, ct).ConfigureAwait(false);
            await SeedDefaultPlansAsync(connection, ct).ConfigureAwait(false);
            await SetUserVersionAsync(connection, transaction: null, TargetSchemaVersion, ct).ConfigureAwait(false);

            _logger.LogInformation(
                "Fresh SQLite database initialized at {DatabasePath} (schema v{SchemaVersion})",
                dbPath,
                TargetSchemaVersion);
            return;
        }

        var currentVersion = await GetUserVersionAsync(connection, ct).ConfigureAwait(false);
        if (currentVersion < TargetSchemaVersion)
        {
            var backupPath = await CreatePreMigrationBackupAsync(dbPath, currentVersion, TargetSchemaVersion, ct)
                .ConfigureAwait(false);
            _logger.LogInformation(
                "Created pre-migration SQLite online backup at {BackupPath} before migrating v{FromVersion} -> v{ToVersion}",
                backupPath,
                currentVersion,
                TargetSchemaVersion);
        }

        await EnsureBaseSchemaAsync(connection, ct).ConfigureAwait(false);

        if (currentVersion < 1)
        {
            await ApplyMigrationV1Async(connection, ct).ConfigureAwait(false);
            _logger.LogInformation("Applied database schema migration to v1.");
        }

        await SeedDefaultPlansAsync(connection, ct).ConfigureAwait(false);

        _logger.LogInformation(
            "SQLite database initialized at {DatabasePath} (schema v{SchemaVersion})",
            dbPath,
            TargetSchemaVersion);
    }

    private static async Task EnsureBaseSchemaAsync(SqliteConnection connection, CancellationToken ct)
    {
        const string schemaSql = """
            CREATE TABLE IF NOT EXISTS SubscriptionPlans (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Name TEXT NOT NULL,
                DurationDays INTEGER NOT NULL,
                DefaultPrice REAL NOT NULL,
                IsActive INTEGER NOT NULL DEFAULT 1
            );

            CREATE TABLE IF NOT EXISTS Members (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                FullName TEXT NOT NULL,
                PhoneNumber TEXT NOT NULL,
                FingerprintTemplate BLOB NOT NULL,
                RegistrationDate TEXT NOT NULL,
                SubscriptionType TEXT NOT NULL,
                SubscriptionPrice REAL NOT NULL,
                StartDate TEXT NOT NULL,
                ExpiryDate TEXT NOT NULL,
                IsActive INTEGER NOT NULL DEFAULT 1,
                CreatedAt TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS Payments (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                MemberId INTEGER NOT NULL,
                SubscriptionType TEXT NOT NULL,
                Amount REAL NOT NULL,
                PaymentDate TEXT NOT NULL,
                PreviousExpiryDate TEXT NULL,
                NewExpiryDate TEXT NOT NULL,
                PaymentMethod TEXT NOT NULL DEFAULT 'Cash',
                Note TEXT NULL,
                FOREIGN KEY (MemberId) REFERENCES Members(Id) ON DELETE CASCADE
            );

            CREATE TABLE IF NOT EXISTS AttendanceLogs (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                MemberId INTEGER NOT NULL,
                ScanTime TEXT NOT NULL,
                Status TEXT NOT NULL,
                Note TEXT NULL,
                StaffNote TEXT NULL,
                StaffNoteUpdatedAt TEXT NULL,
                FOREIGN KEY (MemberId) REFERENCES Members(Id) ON DELETE CASCADE
            );

            CREATE INDEX IF NOT EXISTS IX_Members_FullName ON Members(FullName);
            CREATE INDEX IF NOT EXISTS IX_Members_PhoneNumber ON Members(PhoneNumber);
            CREATE INDEX IF NOT EXISTS IX_Members_ExpiryDate ON Members(ExpiryDate);
            CREATE INDEX IF NOT EXISTS IX_Payments_MemberId ON Payments(MemberId);
            CREATE INDEX IF NOT EXISTS IX_Payments_PaymentDate ON Payments(PaymentDate);
            CREATE INDEX IF NOT EXISTS IX_AttendanceLogs_MemberId ON AttendanceLogs(MemberId);
            CREATE INDEX IF NOT EXISTS IX_AttendanceLogs_ScanTime ON AttendanceLogs(ScanTime);
            """;

        await using var schemaCommand = connection.CreateCommand();
        schemaCommand.CommandText = schemaSql;
        await schemaCommand.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private static async Task ApplyMigrationV1Async(SqliteConnection connection, CancellationToken ct)
    {
        await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(ct).ConfigureAwait(false);
        try
        {
            await EnsureColumnExistsAsync(
                connection,
                transaction,
                tableName: "AttendanceLogs",
                columnName: "StaffNote",
                columnDefinitionSql: "TEXT NULL",
                ct).ConfigureAwait(false);

            await EnsureColumnExistsAsync(
                connection,
                transaction,
                tableName: "AttendanceLogs",
                columnName: "StaffNoteUpdatedAt",
                columnDefinitionSql: "TEXT NULL",
                ct).ConfigureAwait(false);

            await EnsureColumnExistsAsync(
                connection,
                transaction,
                tableName: "Payments",
                columnName: "PaymentMethod",
                columnDefinitionSql: "TEXT NOT NULL DEFAULT 'Cash'",
                ct).ConfigureAwait(false);

            await EnsureColumnExistsAsync(
                connection,
                transaction,
                tableName: "Payments",
                columnName: "Note",
                columnDefinitionSql: "TEXT NULL",
                ct).ConfigureAwait(false);

            await SetUserVersionAsync(connection, transaction, version: 1, ct).ConfigureAwait(false);
            await transaction.CommitAsync(ct).ConfigureAwait(false);
        }
        catch
        {
            await transaction.RollbackAsync(ct).ConfigureAwait(false);
            throw;
        }
    }

    private static async Task EnsureColumnExistsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string tableName,
        string columnName,
        string columnDefinitionSql,
        CancellationToken ct)
    {
        var columnExists = await ColumnExistsAsync(connection, transaction, tableName, columnName, ct).ConfigureAwait(false);
        if (columnExists)
        {
            return;
        }

        await using var alterCmd = connection.CreateCommand();
        alterCmd.Transaction = transaction;
        alterCmd.CommandText = $"ALTER TABLE {tableName} ADD COLUMN {columnName} {columnDefinitionSql};";
        await alterCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private static async Task<bool> ColumnExistsAsync(
        SqliteConnection connection,
        SqliteTransaction transaction,
        string tableName,
        string columnName,
        CancellationToken ct)
    {
        await using var infoCmd = connection.CreateCommand();
        infoCmd.Transaction = transaction;
        infoCmd.CommandText = $"PRAGMA table_info({tableName});";

        await using var reader = await infoCmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            var existingName = reader.GetString(1);
            if (string.Equals(existingName, columnName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static async Task<int> GetUserVersionAsync(SqliteConnection connection, CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.CommandText = "PRAGMA user_version;";
        var result = await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false);
        return Convert.ToInt32(result, CultureInfo.InvariantCulture);
    }

    private static async Task SetUserVersionAsync(
        SqliteConnection connection,
        SqliteTransaction? transaction,
        int version,
        CancellationToken ct)
    {
        await using var cmd = connection.CreateCommand();
        cmd.Transaction = transaction;
        cmd.CommandText = $"PRAGMA user_version = {version};";
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    private async Task<string> CreatePreMigrationBackupAsync(
        string sourceDatabasePath,
        int fromVersion,
        int toVersion,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var backupDir = _appSettings.ResolveBackupDirectory();
        if (!Directory.Exists(backupDir))
        {
            Directory.CreateDirectory(backupDir);
        }

        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture);
        var fileName = $"ZainAlShamGym_PreMigration_v{fromVersion}_to_v{toVersion}_{timestamp}.db";
        var destinationPath = Path.Combine(backupDir, fileName);

        if (File.Exists(destinationPath))
        {
            File.Delete(destinationPath);
        }

        var sourceConnStr = new SqliteConnectionStringBuilder
        {
            DataSource = sourceDatabasePath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString();

        var destConnStr = new SqliteConnectionStringBuilder
        {
            DataSource = destinationPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Pooling = false
        }.ToString();

        await using var sourceConn = new SqliteConnection(sourceConnStr);
        await using var destConn = new SqliteConnection(destConnStr);

        await sourceConn.OpenAsync(ct).ConfigureAwait(false);
        await destConn.OpenAsync(ct).ConfigureAwait(false);

        sourceConn.BackupDatabase(destConn);

        return destinationPath;
    }

    private static async Task SeedDefaultPlansAsync(SqliteConnection connection, CancellationToken ct)
    {
        await using var countCmd = connection.CreateCommand();
        countCmd.CommandText = "SELECT COUNT(*) FROM SubscriptionPlans;";
        var count = Convert.ToInt64(await countCmd.ExecuteScalarAsync(ct).ConfigureAwait(false), CultureInfo.InvariantCulture);
        if (count > 0)
        {
            return;
        }

        const string insertSql = """
            INSERT INTO SubscriptionPlans (Name, DurationDays, DefaultPrice, IsActive) VALUES
            ('شهري (30 يوم)', 30, 150.0, 1),
            ('3 أشهر (90 يوم)', 90, 400.0, 1),
            ('6 أشهر (180 يوم)', 180, 750.0, 1),
            ('سنوي (365 يوم)', 365, 1400.0, 1);
            """;

        await using var insertCmd = connection.CreateCommand();
        insertCmd.CommandText = insertSql;
        await insertCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }
}
