using System.ComponentModel;
using System.Windows;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.ViewModels;

namespace ZainAlShamGym.Views;

public partial class MainWindow : Window
{
    private readonly MainViewModel _viewModel;
    private readonly IFingerprintService _fingerprintService;
    private readonly IBackupService _backupService;
    private readonly ILogger<MainWindow> _logger;

    private bool _isShuttingDown;
    private bool _cleanupCompleted;

    public MainWindow(
        MainViewModel viewModel,
        IFingerprintService fingerprintService,
        IBackupService backupService,
        ILogger<MainWindow> logger)
    {
        InitializeComponent();
        _viewModel = viewModel;
        _fingerprintService = fingerprintService;
        _backupService = backupService;
        _logger = logger;

        DataContext = viewModel;
        Loaded += OnLoadedAsync;
    }

    private async void OnLoadedAsync(object sender, RoutedEventArgs e)
    {
        Loaded -= OnLoadedAsync;
        try
        {
            await _viewModel.InitializeAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed while initializing MainViewModel on window load.");
            App.LogErrorToFile("MainWindow.OnLoadedAsync", ex);
        }
    }

    protected override async void OnClosing(CancelEventArgs e)
    {
        if (_cleanupCompleted)
        {
            base.OnClosing(e);
            return;
        }

        e.Cancel = true;

        if (_isShuttingDown)
        {
            return;
        }

        _isShuttingDown = true;

        try
        {
            try
            {
                await _fingerprintService.StopAsync().WaitAsync(TimeSpan.FromSeconds(8));
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Non-fatal error stopping fingerprint service on window close.");
                App.LogErrorToFile("MainWindow.StopFingerprint", ex);
                if (System.Windows.Application.Current is App app)
                {
                    app.MarkShutdownCleanupFailed(ex);
                }
            }

            _viewModel.Dispose();

            try
            {
                using var backupCts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
                await _backupService.CreateDailyExitBackupAsync(backupCts.Token)
                    .WaitAsync(TimeSpan.FromSeconds(8));
            }
            catch (TimeoutException ex)
            {
                _logger.LogWarning(ex, "Daily exit backup did not finish before shutdown timed out.");
                App.LogErrorToFile("MainWindow.ExitBackupTimeout", ex);
                if (System.Windows.Application.Current is App app)
                {
                    app.MarkShutdownCleanupFailed(ex);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Non-fatal error creating daily exit backup on window close.");
                App.LogErrorToFile("MainWindow.ExitBackup", ex);
            }

            try
            {
                SqliteConnection.ClearAllPools();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Non-fatal error clearing SQLite pools on window close.");
                App.LogErrorToFile("MainWindow.ClearSqlitePools", ex);
            }
        }
        finally
        {
            _cleanupCompleted = true;
            Close();
            System.Windows.Application.Current?.Shutdown();
        }
    }
}
