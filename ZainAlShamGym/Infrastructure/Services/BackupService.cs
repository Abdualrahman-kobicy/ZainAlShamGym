using System.Globalization;
using System.IO;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZainAlShamGym.Application.Configuration;
using ZainAlShamGym.Application.DTOs;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.Infrastructure.Persistence;

namespace ZainAlShamGym.Infrastructure.Services;

public sealed class BackupService : IBackupService
{
    private const string DailyPrefix = "ZainAlShamGym_Daily_";
    private const string ManualPrefix = "ZainAlShamGym_Manual_";

    private readonly SqliteConnectionFactory _connectionFactory;
    private readonly AppSettings _appSettings;
    private readonly ILogger<BackupService> _logger;

    public BackupService(
        SqliteConnectionFactory connectionFactory,
        IOptions<AppSettings> appSettings,
        ILogger<BackupService> logger)
    {
        _connectionFactory = connectionFactory;
        _appSettings = appSettings.Value;
        _logger = logger;
    }

    public string GetBackupDirectory()
    {
        var dir = _appSettings.ResolveBackupDirectory();
        if (!Directory.Exists(dir))
        {
            Directory.CreateDirectory(dir);
        }
        return dir;
    }

    public async Task<string> CreateManualBackupAsync(string? destinationFilePath = null, CancellationToken ct = default)
    {
        var targetPath = string.IsNullOrWhiteSpace(destinationFilePath)
            ? Path.Combine(
                GetBackupDirectory(),
                $"{ManualPrefix}{DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}.db")
            : destinationFilePath;

        var targetDir = Path.GetDirectoryName(targetPath);
        if (!string.IsNullOrWhiteSpace(targetDir) && !Directory.Exists(targetDir))
        {
            Directory.CreateDirectory(targetDir);
        }

        await ExecuteSqliteBackupAsync(_connectionFactory.DatabasePath, targetPath, ct).ConfigureAwait(false);
        _logger.LogInformation("Manual backup created at {BackupPath}", targetPath);
        return targetPath;
    }

    public async Task<string?> CreateDailyExitBackupAsync(CancellationToken ct = default)
    {
        if (!_appSettings.EnableDailyExitBackup)
        {
            return null;
        }

        if (!File.Exists(_connectionFactory.DatabasePath))
        {
            return null;
        }

        var backupDir = GetBackupDirectory();
        var dailyFileName = $"{DailyPrefix}{DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture)}.db";
        var targetPath = Path.Combine(backupDir, dailyFileName);

        await ExecuteSqliteBackupAsync(_connectionFactory.DatabasePath, targetPath, ct).ConfigureAwait(false);
        PruneOldDailyBackups(backupDir, Math.Max(1, _appSettings.BackupRetentionCount));

        _logger.LogInformation("Daily exit backup saved at {BackupPath}", targetPath);
        return targetPath;
    }

    public async Task RestoreBackupAsync(string backupFilePath, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(backupFilePath) || !File.Exists(backupFilePath))
        {
            throw new FileNotFoundException("ملف النسخة الاحتياطية غير موجود.", backupFilePath);
        }

        await ValidateBackupDatabaseAsync(backupFilePath, ct).ConfigureAwait(false);

        if (File.Exists(_connectionFactory.DatabasePath))
        {
            var preRestorePath = Path.Combine(
                GetBackupDirectory(),
                $"ZainAlShamGym_PreRestore_{DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture)}.db");
            await ExecuteSqliteBackupAsync(_connectionFactory.DatabasePath, preRestorePath, ct).ConfigureAwait(false);
        }

        SqliteConnection.ClearAllPools();
        DeleteSidecarIfExists($"{_connectionFactory.DatabasePath}-wal");
        DeleteSidecarIfExists($"{_connectionFactory.DatabasePath}-shm");
        await ExecuteSqliteBackupAsync(backupFilePath, _connectionFactory.DatabasePath, ct).ConfigureAwait(false);
        SqliteConnection.ClearAllPools();

        _logger.LogInformation("Database restored from {BackupFilePath}", backupFilePath);
    }

    public Task<IReadOnlyList<BackupFileInfoDto>> GetAvailableBackupsAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        var backupDir = GetBackupDirectory();
        var files = new DirectoryInfo(backupDir)
            .GetFiles("*.db", SearchOption.TopDirectoryOnly)
            .OrderByDescending(f => f.LastWriteTime)
            .Select(f => new BackupFileInfoDto
            {
                FileName = f.Name,
                FullPath = f.FullName,
                CreatedAt = f.LastWriteTime,
                SizeBytes = f.Length
            })
            .ToList();

        return Task.FromResult<IReadOnlyList<BackupFileInfoDto>>(files);
    }

    private static async Task ExecuteSqliteBackupAsync(
        string sourcePath,
        string destinationPath,
        CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();

        var destDir = Path.GetDirectoryName(destinationPath);
        if (!string.IsNullOrWhiteSpace(destDir) && !Directory.Exists(destDir))
        {
            Directory.CreateDirectory(destDir);
        }

        var tempPath = $"{destinationPath}.{Guid.NewGuid():N}.tmp";
        try
        {
            var sourceConnStr = new SqliteConnectionStringBuilder
            {
                DataSource = sourcePath,
                Mode = SqliteOpenMode.ReadOnly,
                Pooling = false
            }.ToString();

            var destConnStr = new SqliteConnectionStringBuilder
            {
                DataSource = tempPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false
            }.ToString();

            await using (var sourceConn = new SqliteConnection(sourceConnStr))
            await using (var destConn = new SqliteConnection(destConnStr))
            {
                await sourceConn.OpenAsync(ct).ConfigureAwait(false);
                await destConn.OpenAsync(ct).ConfigureAwait(false);

                sourceConn.BackupDatabase(destConn);
            }

            DeleteSidecarIfExists($"{tempPath}-wal");
            DeleteSidecarIfExists($"{tempPath}-shm");
            File.Move(tempPath, destinationPath, overwrite: true);
        }
        catch
        {
            try
            {
                DeleteSidecarIfExists(tempPath);
                DeleteSidecarIfExists($"{tempPath}-wal");
                DeleteSidecarIfExists($"{tempPath}-shm");
            }
            catch
            {
                // Ignore temp cleanup failure; surface original exception.
            }

            throw;
        }
    }

    private static async Task ValidateBackupDatabaseAsync(string backupFilePath, CancellationToken ct)
    {
        var connStr = new SqliteConnectionStringBuilder
        {
            DataSource = backupFilePath,
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false
        }.ToString();

        await using var connection = new SqliteConnection(connStr);
        await connection.OpenAsync(ct).ConfigureAwait(false);

        await using var cmd = connection.CreateCommand();
        cmd.CommandText = """
            SELECT COUNT(*) FROM sqlite_master
            WHERE type = 'table'
              AND name IN ('SubscriptionPlans', 'Members', 'Payments', 'AttendanceLogs');
            """;

        var tableCount = Convert.ToInt32(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false));
        if (tableCount < 4)
        {
            throw new InvalidDataException("ملف النسخة الاحتياطية غير صالح أو لا يحتوي على جداول قاعدة بيانات نادي زين الشام.");
        }
    }

    private void PruneOldDailyBackups(string backupDir, int keepCount)
    {
        try
        {
            var dailyBackups = new DirectoryInfo(backupDir)
                .GetFiles($"{DailyPrefix}*.db", SearchOption.TopDirectoryOnly)
                .OrderByDescending(f => f.Name, StringComparer.OrdinalIgnoreCase)
                .Skip(keepCount)
                .ToList();

            foreach (var oldFile in dailyBackups)
            {
                oldFile.Delete();
                _logger.LogInformation("Pruned old daily backup: {FileName}", oldFile.Name);
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed while pruning old daily backups in {BackupDir}", backupDir);
        }
    }

    private static void DeleteSidecarIfExists(string filePath)
    {
        if (File.Exists(filePath))
        {
            File.Delete(filePath);
        }
    }
}
