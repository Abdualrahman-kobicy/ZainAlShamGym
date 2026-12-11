using System.IO;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using ZainAlShamGym.Application.Configuration;

namespace ZainAlShamGym.Infrastructure.Persistence;

public sealed class SqliteConnectionFactory
{
    private readonly string _databasePath;
    private readonly string _connectionString;

    public SqliteConnectionFactory(IOptions<AppSettings> appSettings)
    {
        var settings = appSettings.Value;
        _databasePath = settings.ResolveDatabasePath();
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = _databasePath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared,
            Pooling = true
        }.ToString();
    }

    public string DatabasePath => _databasePath;

    public async Task<SqliteConnection> CreateOpenConnectionAsync(CancellationToken ct = default)
    {
        var directory = Path.GetDirectoryName(_databasePath);
        if (!string.IsNullOrWhiteSpace(directory) && !Directory.Exists(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var connection = new SqliteConnection(_connectionString);
        await connection.OpenAsync(ct).ConfigureAwait(false);

        await using var pragmaCommand = connection.CreateCommand();
        pragmaCommand.CommandText = "PRAGMA foreign_keys = ON; PRAGMA busy_timeout = 5000;";
        await pragmaCommand.ExecuteNonQueryAsync(ct).ConfigureAwait(false);

        return connection;
    }
}
