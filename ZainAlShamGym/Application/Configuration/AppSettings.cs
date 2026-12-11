using System.IO;

namespace ZainAlShamGym.Application.Configuration;

public sealed class AppSettings
{
    public string GymName { get; set; } = "نادي زين الشام الرياضي";
    public string DatabaseFileName { get; set; } = "ZainAlShamGym.db";
    public string DataDirectory { get; set; } = string.Empty;
    public string BackupDirectory { get; set; } = "Backups";
    public int BackupRetentionCount { get; set; } = 30;
    public bool EnableDailyExitBackup { get; set; } = true;

    public string ResolveDataDirectory()
    {
        if (!string.IsNullOrWhiteSpace(DataDirectory))
        {
            return Path.IsPathRooted(DataDirectory)
                ? DataDirectory
                : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, DataDirectory));
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZainAlShamGym",
            "Data");
    }

    public string ResolveDatabasePath() => Path.Combine(ResolveDataDirectory(), DatabaseFileName);

    public string ResolveBackupDirectory()
    {
        if (Path.IsPathRooted(BackupDirectory))
        {
            return BackupDirectory;
        }

        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ZainAlShamGym",
            string.IsNullOrWhiteSpace(BackupDirectory) ? "Backups" : BackupDirectory);
    }
}
