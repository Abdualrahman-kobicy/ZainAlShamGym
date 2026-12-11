using ZainAlShamGym.Application.DTOs;

namespace ZainAlShamGym.Application.Interfaces;

public interface IBackupService
{
    string GetBackupDirectory();
    Task<string> CreateManualBackupAsync(string? destinationFilePath = null, CancellationToken ct = default);
    Task<string?> CreateDailyExitBackupAsync(CancellationToken ct = default);
    Task RestoreBackupAsync(string backupFilePath, CancellationToken ct = default);
    Task<IReadOnlyList<BackupFileInfoDto>> GetAvailableBackupsAsync(CancellationToken ct = default);
}
