using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ZainAlShamGym.Application.Configuration;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.Infrastructure.Biometrics;
using ZainAlShamGym.Infrastructure.Persistence;
using ZainAlShamGym.Infrastructure.Persistence.Repositories;
using ZainAlShamGym.Infrastructure.Services;
using ZainAlShamGym.ViewModels;
using ZainAlShamGym.Views;

namespace ZainAlShamGym;

public partial class App : System.Windows.Application
{
    private const string SingleInstanceMutexName = @"Local\ZainAlShamGym_SingleInstance_Mutex";
    private const int SwRestore = 9;

    private static readonly object LogFileLock = new();

    private ServiceProvider? _serviceProvider;
    private Mutex? _singleInstanceMutex;
    private bool _ownsMutex;

    public App()
    {
        DispatcherUnhandledException += OnDispatcherUnhandledException;
        AppDomain.CurrentDomain.UnhandledException += OnCurrentDomainUnhandledException;
        TaskScheduler.UnobservedTaskException += OnUnobservedTaskException;
    }

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (!TryAcquireSingleInstanceLock())
        {
            if (!TryBringExistingInstanceToForeground())
            {
                MessageBox.Show(
                    "تطبيق نادي زين الشام الرياضي يعمل بالفعل في نافذة أخرى.",
                    "نادي زين الشام الرياضي",
                    MessageBoxButton.OK,
                    MessageBoxImage.Information,
                    MessageBoxResult.OK,
                    MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading);
            }

            Shutdown(0);
            return;
        }

        try
        {
            var settingsPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
            if (!File.Exists(settingsPath))
            {
                LogRawMessageToFile(
                    "StartupWarning",
                    $"appsettings.json was not found at '{settingsPath}'. Starting with built-in safe default settings.");
            }

            var configuration = new ConfigurationBuilder()
                .SetBasePath(AppContext.BaseDirectory)
                .AddJsonFile("appsettings.json", optional: true, reloadOnChange: true)
                .Build();

            var services = new ServiceCollection();
            ConfigureServices(services, configuration);
            _serviceProvider = services.BuildServiceProvider();

            var logger = _serviceProvider.GetRequiredService<ILogger<App>>();

            var dbInitializer = _serviceProvider.GetRequiredService<DatabaseInitializer>();
            await dbInitializer.InitializeAsync();

            var memberRepository = _serviceProvider.GetRequiredService<IMemberRepository>();
            var savedTemplates = await memberRepository.GetActiveTemplatesAsync();

            var mainWindow = _serviceProvider.GetRequiredService<MainWindow>();
            MainWindow = mainWindow;
            mainWindow.Show();
            mainWindow.Activate();

            var fingerprintService = _serviceProvider.GetRequiredService<IFingerprintService>();
            try
            {
                await fingerprintService.InitializeAndStartAsync();
                var loadedCount = await fingerprintService.LoadTemplatesAsync(savedTemplates);

                logger.LogInformation(
                    "Startup complete. Loaded {LoadedCount}/{TotalTemplates} fingerprint templates.",
                    loadedCount,
                    savedTemplates.Count);
            }
            catch (Exception sdkEx)
            {
                logger.LogError(sdkEx, "Non-fatal fingerprint SDK initialization error during startup.");
                LogErrorToFile("FingerprintStartup", sdkEx);

                var liveCheckIn = _serviceProvider.GetService<LiveCheckInViewModel>();
                liveCheckIn?.ShowToast(
                    $"تعذر تهيئة جهاز البصمة عند التشغيل (يعمل التطبيق بدون توقف): {sdkEx.Message}",
                    isError: true,
                    durationSeconds: 6);
            }
        }
        catch (Exception ex)
        {
            LogErrorToFile("FatalStartup", ex);

            MessageBox.Show(
                $"تعذر تشغيل تطبيق نادي زين الشام الرياضي:\n{ex.Message}\n\nتم حفظ تفاصيل الخطأ في:\n{GetPrimaryLogFilePath()}",
                "خطأ في التشغيل",
                MessageBoxButton.OK,
                MessageBoxImage.Error,
                MessageBoxResult.OK,
                MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading);

            ReleaseSingleInstanceLock();
            Shutdown(-1);
        }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_serviceProvider is not null)
        {
            try
            {
                var fingerprintService = _serviceProvider.GetService<IFingerprintService>();
                fingerprintService?.Dispose();
            }
            catch (Exception ex)
            {
                LogErrorToFile("OnExit.FingerprintDispose", ex);
            }

            try
            {
                SqliteConnection.ClearAllPools();
            }
            catch (Exception ex)
            {
                LogErrorToFile("OnExit.SqliteClearAllPools", ex);
            }

            try
            {
                _serviceProvider.Dispose();
            }
            catch (Exception ex)
            {
                LogErrorToFile("OnExit.ServiceProviderDispose", ex);
            }

            _serviceProvider = null;
        }

        ReleaseSingleInstanceLock();
        base.OnExit(e);
    }

    private bool TryAcquireSingleInstanceLock()
    {
        try
        {
            _singleInstanceMutex = new Mutex(initiallyOwned: false, name: SingleInstanceMutexName);
            try
            {
                _ownsMutex = _singleInstanceMutex.WaitOne(0, exitContext: false);
            }
            catch (AbandonedMutexException)
            {
                // Previous instance terminated abnormally; we now safely own the mutex.
                _ownsMutex = true;
            }

            if (!_ownsMutex)
            {
                _singleInstanceMutex.Dispose();
                _singleInstanceMutex = null;
            }

            return _ownsMutex;
        }
        catch (Exception ex)
        {
            LogErrorToFile("SingleInstanceMutex", ex);
            // Do not block launch if OS mutex creation fails unexpectedly.
            return true;
        }
    }

    private void ReleaseSingleInstanceLock()
    {
        var mutex = Interlocked.Exchange(ref _singleInstanceMutex, null);
        if (mutex is null)
        {
            return;
        }

        try
        {
            if (_ownsMutex)
            {
                mutex.ReleaseMutex();
                _ownsMutex = false;
            }
        }
        catch
        {
            // Ignore if already released or abandoned.
        }
        finally
        {
            mutex.Dispose();
        }
    }

    private static bool TryBringExistingInstanceToForeground()
    {
        try
        {
            using var current = Process.GetCurrentProcess();
            var others = Process.GetProcessesByName(current.ProcessName);
            try
            {
                foreach (var proc in others)
                {
                    if (proc.Id == current.Id)
                    {
                        continue;
                    }

                    var handle = proc.MainWindowHandle;
                    if (handle != IntPtr.Zero)
                    {
                        ShowWindow(handle, SwRestore);
                        SetForegroundWindow(handle);
                        return true;
                    }
                }
            }
            finally
            {
                foreach (var proc in others)
                {
                    proc.Dispose();
                }
            }
        }
        catch (Exception ex)
        {
            LogErrorToFile("BringToForeground", ex);
        }

        return false;
    }

    private static void ConfigureServices(IServiceCollection services, IConfiguration configuration)
    {
        services.AddLogging(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Information);
        });

        services.Configure<AppSettings>(configuration.GetSection("AppSettings"));
        services.Configure<FingerprintSettings>(configuration.GetSection("FingerprintSettings"));

        // Persistence & Backup
        services.AddSingleton<SqliteConnectionFactory>();
        services.AddSingleton<DatabaseInitializer>();
        services.AddSingleton<IMemberRepository, MemberRepository>();
        services.AddSingleton<ISubscriptionPlanRepository, SubscriptionPlanRepository>();
        services.AddSingleton<IPaymentRepository, PaymentRepository>();
        services.AddSingleton<IAttendanceRepository, AttendanceRepository>();
        services.AddSingleton<IBackupService, BackupService>();

        // Audio & Biometric Hardware Abstraction
        services.AddSingleton<IAudioAlertService, AudioAlertService>();
        services.AddSingleton<Zkfp2SdkAdapter>();
        services.AddSingleton<IFingerprintService, ZKTecoLive10RService>();

        // ViewModels
        services.AddSingleton<LiveCheckInViewModel>();
        services.AddSingleton<MembersDirectoryViewModel>();
        services.AddSingleton<ReportsLogsViewModel>();
        services.AddSingleton<SettingsBackupViewModel>();
        services.AddSingleton<MainViewModel>();
        services.AddTransient<RegisterMemberViewModel>();
        services.AddTransient<RenewSubscriptionViewModel>();
        services.AddTransient<EditMemberViewModel>();
        services.AddTransient<ReEnrollFingerprintViewModel>();

        // Windows
        services.AddSingleton<MainWindow>();
        services.AddTransient<RegisterMemberWindow>();
        services.AddTransient<RenewSubscriptionWindow>();
        services.AddTransient<EditMemberWindow>();
        services.AddTransient<ReEnrollFingerprintWindow>();
    }

    private static void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        LogErrorToFile("DispatcherUnhandledException", e.Exception);

        MessageBox.Show(
            $"حدث خطأ غير متوقع:\n{e.Exception.Message}",
            "نادي زين الشام الرياضي",
            MessageBoxButton.OK,
            MessageBoxImage.Warning,
            MessageBoxResult.OK,
            MessageBoxOptions.RightAlign | MessageBoxOptions.RtlReading);

        e.Handled = true;
    }

    private static void OnCurrentDomainUnhandledException(object sender, UnhandledExceptionEventArgs e)
    {
        if (e.ExceptionObject is Exception ex)
        {
            LogErrorToFile($"AppDomainUnhandledException (IsTerminating={e.IsTerminating})", ex);
        }
        else
        {
            LogRawMessageToFile(
                $"AppDomainUnhandledException (IsTerminating={e.IsTerminating})",
                e.ExceptionObject?.ToString() ?? "Unknown non-CLS exception");
        }
    }

    private static void OnUnobservedTaskException(object? sender, UnobservedTaskExceptionEventArgs e)
    {
        LogErrorToFile("TaskScheduler.UnobservedTaskException", e.Exception);
        e.SetObserved();
    }

    internal static void LogErrorToFile(string context, Exception ex)
    {
        var sb = new StringBuilder();
        sb.AppendLine($"[{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)}] [{context}]");

        var depth = 0;
        for (var current = ex; current is not null; current = current.InnerException)
        {
            var prefix = depth == 0 ? "Exception" : $"InnerException[{depth}]";
            sb.AppendLine($"{prefix}: {current.GetType().FullName}: {current.Message}");
            if (!string.IsNullOrWhiteSpace(current.StackTrace))
            {
                sb.AppendLine(current.StackTrace);
            }
            depth++;
        }

        sb.AppendLine(new string('-', 72));
        WriteLogText(sb.ToString());
    }

    private static void LogRawMessageToFile(string context, string message)
    {
        var entry =
            $"[{DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture)}] [{context}]{Environment.NewLine}" +
            $"{message}{Environment.NewLine}{new string('-', 72)}{Environment.NewLine}";
        WriteLogText(entry);
    }

    private static string GetPrimaryLogFilePath() =>
        Path.Combine(AppContext.BaseDirectory, "crash.log");

    private static void WriteLogText(string content)
    {
        lock (LogFileLock)
        {
            var candidates = new[]
            {
                GetPrimaryLogFilePath(),
                Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "ZainAlShamGym",
                    "crash.log")
            };

            foreach (var logPath in candidates)
            {
                try
                {
                    var dir = Path.GetDirectoryName(logPath);
                    if (!string.IsNullOrWhiteSpace(dir) && !Directory.Exists(dir))
                    {
                        Directory.CreateDirectory(dir);
                    }

                    File.AppendAllText(logPath, content, Encoding.UTF8);
                    return;
                }
                catch
                {
                    // Try fallback log path if BaseDirectory is read-only.
                }
            }
        }
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(IntPtr hWnd);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);
}
