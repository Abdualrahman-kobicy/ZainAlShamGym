using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using ZainAlShamGym.Application.Configuration;
using ZainAlShamGym.Application.DTOs;
using ZainAlShamGym.Application.Interfaces;
using ZainAlShamGym.Domain.Enums;

namespace ZainAlShamGym.Infrastructure.Biometrics;

public sealed class ZKTecoLive10RService : IFingerprintService
{
    private readonly Zkfp2SdkAdapter _sdk;
    private readonly FingerprintSettings _settings;
    private readonly ILogger<ZKTecoLive10RService> _logger;

    private readonly SemaphoreSlim _lifecycleGate = new(1, 1);
    private readonly SemaphoreSlim _captureGate = new(1, 1);
    private readonly object _dbLock = new();
    private readonly object _stopLock = new();
    private readonly ConcurrentDictionary<int, byte[]> _cachedTemplates = new();

    private IntPtr _deviceHandle = IntPtr.Zero;
    private IntPtr _dbHandle = IntPtr.Zero;
    private bool _sdkInitialized;
    private int _imageWidth = ZKTecoSdkConstants.DefaultImageWidth;
    private int _imageHeight = ZKTecoSdkConstants.DefaultImageHeight;
    private int _imageSize = ZKTecoSdkConstants.DefaultImageWidth * ZKTecoSdkConstants.DefaultImageHeight;

    private CancellationTokenSource? _loopCts;
    private Task? _scanningTask;
    private Task? _stopTask;
    private CancellationTokenSource? _enrollmentCts;

    private volatile bool _isConnected;
    private volatile bool _isScanning;
    private volatile bool _isEnrolling;
    private volatile bool _isIdentificationPaused;
    private int _disposed;
    private int _shutdownStarted;
    private int _nativeCleanupFailed;

    // Anti-spam debounce state
    private int? _lastMatchedMemberId;
    private DateTime _lastMatchedScanUtc = DateTime.MinValue;
    private byte[]? _lastUnmatchedTemplate;
    private DateTime _lastUnmatchedScanUtc = DateTime.MinValue;

    private FingerprintConnectionStatus _currentStatus = new(
        FingerprintConnectionState.Disconnected,
        DeviceCount: 0,
        LoadedTemplatesCount: 0,
        StatusMessage: "جاري تهيئة قارئ البصمة...");

    public ZKTecoLive10RService(
        Zkfp2SdkAdapter sdk,
        IOptions<FingerprintSettings> settings,
        ILogger<ZKTecoLive10RService> logger)
    {
        _sdk = sdk;
        _settings = settings.Value;
        _logger = logger;
    }

    public bool IsConnected => _isConnected;
    public bool IsScanning => _isScanning;
    public bool IsEnrolling => _isEnrolling;
    public bool IsIdentificationPaused => _isIdentificationPaused;
    public FingerprintConnectionStatus CurrentStatus => _currentStatus;

    public event EventHandler<FingerprintConnectionStatus>? ConnectionStateChanged;
    public event EventHandler<FingerprintScanResult>? FingerprintScanned;
    public event EventHandler<FingerprintEnrollmentProgress>? EnrollmentProgress;

    public async Task<bool> InitializeAndStartAsync(CancellationToken ct = default)
    {
        ThrowIfDisposed();

        await _lifecycleGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var connected = await Task.Run(OpenHardwareInternal, ct).ConfigureAwait(false);

            if (_loopCts is null || _loopCts.IsCancellationRequested)
            {
                _loopCts?.Dispose();
                _loopCts = new CancellationTokenSource();
                _scanningTask = Task.Run(() => ScanningLoopAsync(_loopCts.Token), CancellationToken.None);
            }

            return connected;
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public async Task<bool> ReconnectAsync(CancellationToken ct = default)
    {
        ThrowIfDisposed();

        await _lifecycleGate.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            var connected = await Task.Run(() =>
            {
                return CloseHardwareInternal() && OpenHardwareInternal();
            }, ct).ConfigureAwait(false);

            if (_loopCts is null || _loopCts.IsCancellationRequested)
            {
                _loopCts?.Dispose();
                _loopCts = new CancellationTokenSource();
                _scanningTask = Task.Run(() => ScanningLoopAsync(_loopCts.Token), CancellationToken.None);
            }

            return connected;
        }
        finally
        {
            _lifecycleGate.Release();
        }
    }

    public Task StopAsync()
    {
        lock (_stopLock)
        {
            return _stopTask ??= StopCoreAsync();
        }
    }

    private async Task StopCoreAsync()
    {
        Interlocked.Exchange(ref _shutdownStarted, 1);
        CancelEnrollment();

        var cts = Volatile.Read(ref _loopCts);
        var cancellationSucceeded = true;
        if (cts is not null)
        {
            try
            {
                await cts.CancelAsync().ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                cancellationSucceeded = false;
                _logger.LogWarning(ex, "Failed to cancel the ZKTeco scanning loop during shutdown.");
            }
        }

        var task = Volatile.Read(ref _scanningTask);
        var scanningLoopStopped = task is null;
        if (task is not null)
        {
            try
            {
                await task.WaitAsync(TimeSpan.FromMilliseconds(1500)).ConfigureAwait(false);
                scanningLoopStopped = true;
            }
            catch (TimeoutException ex)
            {
                _logger.LogWarning(ex, "The ZKTeco scanning loop did not stop after cancellation; closing the device to interrupt native capture.");
            }
            catch (Exception ex)
            {
                scanningLoopStopped = task.IsCompleted;
                _logger.LogError(ex, "The ZKTeco scanning loop faulted during shutdown.");
            }
        }

        var lockAcquired = false;
        try
        {
            lockAcquired = await _lifecycleGate.WaitAsync(TimeSpan.FromMilliseconds(800)).ConfigureAwait(false);
        }
        catch (ObjectDisposedException ex)
        {
            throw new InvalidOperationException("The ZKTeco lifecycle gate was disposed before hardware shutdown completed.", ex);
        }

        if (!lockAcquired)
        {
            throw new TimeoutException("Timed out waiting for the ZKTeco lifecycle gate during shutdown.");
        }

        bool hardwareClosed;
        try
        {
            hardwareClosed = CloseHardwareInternal() &&
                             Volatile.Read(ref _nativeCleanupFailed) == 0;
            UpdateStatus(
                FingerprintConnectionState.Disconnected,
                deviceCount: 0,
                statusMessage: hardwareClosed
                    ? "تم إيقاف قارئ البصمة بأمان"
                    : "تعذر إغلاق جهاز البصمة بالكامل");
        }
        finally
        {
            _lifecycleGate.Release();
        }

        if (task is not null && !scanningLoopStopped)
        {
            try
            {
                await task.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false);
                scanningLoopStopped = true;
            }
            catch (TimeoutException ex)
            {
                _logger.LogWarning(ex, "The ZKTeco scanning loop remained active after closing the device.");
            }
            catch (Exception ex)
            {
                scanningLoopStopped = task.IsCompleted;
                _logger.LogError(ex, "The ZKTeco scanning loop faulted while the device was closing.");
            }
        }

        var captureReleased = false;
        try
        {
            if (await _captureGate.WaitAsync(TimeSpan.FromSeconds(2)).ConfigureAwait(false))
            {
                _captureGate.Release();
                captureReleased = true;
            }
        }
        catch (ObjectDisposedException ex)
        {
            _logger.LogError(ex, "The ZKTeco capture gate was disposed before active captures finished.");
        }

        if (scanningLoopStopped && captureReleased)
        {
            if (task is not null)
            {
                _ = Interlocked.CompareExchange(ref _scanningTask, null, task);
            }

            if (cts is not null &&
                ReferenceEquals(Interlocked.CompareExchange(ref _loopCts, null, cts), cts))
            {
                cts.Dispose();
            }
        }

        if (!cancellationSucceeded || !hardwareClosed || !scanningLoopStopped || !captureReleased)
        {
            throw new TimeoutException(
                "Fingerprint shutdown did not fully complete. The scanner loop, active capture, or native SDK handle may still be active.");
        }
    }

    public void PauseIdentification()
    {
        _isIdentificationPaused = true;
    }

    public void ResumeIdentification()
    {
        _isIdentificationPaused = false;
    }

    public Task<int> LoadTemplatesAsync(IEnumerable<MemberFingerprintTemplateDto> templates, CancellationToken ct = default)
    {
        ThrowIfDisposed();
        ct.ThrowIfCancellationRequested();

        _cachedTemplates.Clear();
        foreach (var item in templates)
        {
            ct.ThrowIfCancellationRequested();
            if (item.MemberId > 0 && item.FingerprintTemplate is { Length: > 0 })
            {
                _cachedTemplates[item.MemberId] = item.FingerprintTemplate;
            }
        }

        var loadedCount = ReloadTemplatesIntoSdkMemory();
        _logger.LogInformation("Loaded {LoadedCount} fingerprint templates into ZKTeco SDK cache.", loadedCount);

        UpdateStatus(
            _currentStatus.State,
            _currentStatus.DeviceCount,
            _currentStatus.StatusMessage,
            _currentStatus.LastError);

        return Task.FromResult(loadedCount);
    }

    public Task<bool> AddOrUpdateTemplateAsync(int memberId, byte[] template, CancellationToken ct = default)
    {
        ThrowIfDisposed();
        ct.ThrowIfCancellationRequested();

        if (memberId <= 0 || template is not { Length: > 0 })
        {
            return Task.FromResult(false);
        }

        _cachedTemplates[memberId] = template;

        bool added;
        lock (_dbLock)
        {
            if (_dbHandle == IntPtr.Zero)
            {
                added = false;
            }
            else
            {
                _sdk.DBDel(_dbHandle, memberId);
                var ret = _sdk.DBAdd(_dbHandle, memberId, template);
                added = ret == ZKTecoSdkConstants.ZKFP_ERR_OK;
                if (!added)
                {
                    _logger.LogWarning(
                        "Failed to add fingerprint template for MemberId {MemberId}: {Error}",
                        memberId,
                        ZKTecoSdkConstants.DescribeError(ret));
                }
            }
        }

        UpdateStatus(
            _currentStatus.State,
            _currentStatus.DeviceCount,
            _currentStatus.StatusMessage,
            _currentStatus.LastError);

        return Task.FromResult(added);
    }

    public Task<bool> RemoveTemplateAsync(int memberId, CancellationToken ct = default)
    {
        ThrowIfDisposed();
        ct.ThrowIfCancellationRequested();

        _cachedTemplates.TryRemove(memberId, out _);

        bool removed;
        lock (_dbLock)
        {
            if (_dbHandle == IntPtr.Zero)
            {
                removed = true;
            }
            else
            {
                var ret = _sdk.DBDel(_dbHandle, memberId);
                removed = ret == ZKTecoSdkConstants.ZKFP_ERR_OK || ret == ZKTecoSdkConstants.ZKFP_ERR_DEL_FINGER;
            }
        }

        UpdateStatus(
            _currentStatus.State,
            _currentStatus.DeviceCount,
            _currentStatus.StatusMessage,
            _currentStatus.LastError);

        return Task.FromResult(removed);
    }

    public Task<int> GetLoadedTemplateCountAsync(CancellationToken ct = default)
    {
        ct.ThrowIfCancellationRequested();

        lock (_dbLock)
        {
            if (_dbHandle != IntPtr.Zero)
            {
                var sdkCount = _sdk.DBCount(_dbHandle);
                if (sdkCount >= 0)
                {
                    return Task.FromResult(sdkCount);
                }
            }
        }

        return Task.FromResult(_cachedTemplates.Count);
    }

    public async Task<byte[]> EnrollAsync(byte[]? initialTapTemplate = null, CancellationToken ct = default)
    {
        ThrowIfDisposed();

        if (!_isConnected || _deviceHandle == IntPtr.Zero || _dbHandle == IntPtr.Zero)
        {
            throw new InvalidOperationException("جهاز البصمة غير متصل حالياً. يرجى التأكد من توصيل ZKTeco Live10R.");
        }

        CancelEnrollment();

        using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _enrollmentCts = linkedCts;
        var enrollCt = linkedCts.Token;

        _isEnrolling = true;
        var captureGateAcquired = false;

        try
        {
            await _captureGate.WaitAsync(enrollCt).ConfigureAwait(false);
            captureGateAcquired = true;

            var templates = new byte[3][];
            var startStep = 0;

            if (initialTapTemplate is { Length: > 0 })
            {
                templates[0] = (byte[])initialTapTemplate.Clone();
                startStep = 1;
                EmitEnrollmentProgress(
                    currentStep: 1,
                    totalSteps: 3,
                    isCompleted: false,
                    isFailed: false,
                    statusMessage: "تم التقاط البصمة الأولى (1/3) — ارفع إصبعك ثم ضعه للمرة الثانية");
                await Task.Delay(350, enrollCt).ConfigureAwait(false);
            }
            else
            {
                EmitEnrollmentProgress(
                    currentStep: 0,
                    totalSteps: 3,
                    isCompleted: false,
                    isFailed: false,
                    statusMessage: "يرجى وضع الإصبع على جهاز البصمة (1/3)");
            }

            for (var step = startStep; step < 3; step++)
            {
                enrollCt.ThrowIfCancellationRequested();

                var captured = await CaptureSingleTemplateForEnrollmentAsync(enrollCt).ConfigureAwait(false);
                templates[step] = captured.Template;

                var completedSteps = step + 1;
                var msg = completedSteps switch
                {
                    1 => "تم التقاط البصمة الأولى (1/3) — ارفع إصبعك ثم ضعه مجدداً",
                    2 => "تم التقاط البصمة الثانية (2/3) — ضع الإصبع للمرة الثالثة والأخيرة",
                    _ => "تم التقاط البصمات الثلاث (3/3) — جاري الدمج..."
                };

                EmitEnrollmentProgress(
                    currentStep: completedSteps,
                    totalSteps: 3,
                    isCompleted: false,
                    isFailed: false,
                    statusMessage: msg,
                    fingerprintImage: captured.Image,
                    imageWidth: _imageWidth,
                    imageHeight: _imageHeight);

                if (completedSteps < 3)
                {
                    await Task.Delay(450, enrollCt).ConfigureAwait(false);
                }
            }

            var mergedBuffer = new byte[ZKTecoSdkConstants.TemplateBufferSize];
            var mergedLen = mergedBuffer.Length;
            int mergeRet;

            lock (_dbLock)
            {
                if (_dbHandle == IntPtr.Zero)
                {
                    throw new InvalidOperationException("تم إغلاق ذاكرة البصمات أثناء التسجيل.");
                }

                mergeRet = _sdk.DBMerge(
                    _dbHandle,
                    templates[0],
                    templates[1],
                    templates[2],
                    mergedBuffer,
                    ref mergedLen);
            }

            if (mergeRet != ZKTecoSdkConstants.ZKFP_ERR_OK || mergedLen <= 0)
            {
                var errDesc = ZKTecoSdkConstants.DescribeError(mergeRet);
                TryPulseHardwareFeedback(success: false);
                EmitEnrollmentProgress(0, 3, isCompleted: false, isFailed: true, statusMessage: errDesc);
                throw new InvalidOperationException(errDesc);
            }

            var finalTemplate = new byte[mergedLen];
            Buffer.BlockCopy(mergedBuffer, 0, finalTemplate, 0, mergedLen);

            TryPulseHardwareFeedback(success: true);
            EmitEnrollmentProgress(
                currentStep: 3,
                totalSteps: 3,
                isCompleted: true,
                isFailed: false,
                statusMessage: "تم دمج البصمات الثلاث بنجاح (3/3)",
                mergedTemplate: finalTemplate);

            return finalTemplate;
        }
        catch (OperationCanceledException)
        {
            EmitEnrollmentProgress(0, 3, isCompleted: false, isFailed: false, statusMessage: "تم إلغاء تسجيل البصمة");
            throw;
        }
        finally
        {
            _isEnrolling = false;
            if (captureGateAcquired)
            {
                _captureGate.Release();
            }

            if (ReferenceEquals(_enrollmentCts, linkedCts))
            {
                _enrollmentCts = null;
            }
        }
    }

    public void CancelEnrollment()
    {
        var cts = Interlocked.Exchange(ref _enrollmentCts, null);
        if (cts is not null)
        {
            try
            {
                cts.Cancel();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Unable to cancel the active fingerprint enrollment.");
            }
        }
    }

    private async Task<(byte[] Template, byte[] Image)> CaptureSingleTemplateForEnrollmentAsync(CancellationToken ct)
    {
        var imgBuffer = new byte[_imageSize];
        var templateBuffer = new byte[ZKTecoSdkConstants.TemplateBufferSize];

        while (!ct.IsCancellationRequested)
        {
            if (!_isConnected || _deviceHandle == IntPtr.Zero)
            {
                throw new InvalidOperationException("انقطع الاتصال بجهاز البصمة أثناء التسجيل.");
            }

            var capture = await Task.Run(() =>
            {
                var size = templateBuffer.Length;
                var result = _sdk.AcquireFingerprint(_deviceHandle, imgBuffer, templateBuffer, ref size);
                return (Result: result, Size: size);
            }, ct).ConfigureAwait(false);

            if (capture.Result == ZKTecoSdkConstants.ZKFP_ERR_OK && capture.Size > 0)
            {
                var template = new byte[capture.Size];
                Buffer.BlockCopy(templateBuffer, 0, template, 0, capture.Size);

                var imageCopy = new byte[_imageSize];
                Buffer.BlockCopy(imgBuffer, 0, imageCopy, 0, _imageSize);

                return (template, imageCopy);
            }

            if (ZKTecoSdkConstants.IsDeviceDisconnectedError(capture.Result))
            {
                HandleUnexpectedDisconnect(capture.Result);
                throw new InvalidOperationException(ZKTecoSdkConstants.DescribeError(capture.Result));
            }

            if (capture.Result == ZKTecoSdkConstants.ZKFP_ERR_EXTRACT_FP)
            {
                EmitEnrollmentProgress(
                    currentStep: 0,
                    totalSteps: 3,
                    isCompleted: false,
                    isFailed: false,
                    statusMessage: "جودة البصمة غير كافية — يرجى تثبيت الإصبع بوضوح على الحساس");
            }

            await Task.Delay(80, ct).ConfigureAwait(false);
        }

        throw new OperationCanceledException(ct);
    }

    private async Task ScanningLoopAsync(CancellationToken ct)
    {
        _isScanning = true;
        var reconnectInterval = TimeSpan.FromSeconds(Math.Max(2, _settings.AutoReconnectIntervalSeconds));
        var lastReconnectAttemptUtc = DateTime.MinValue;

        try
        {
            while (!ct.IsCancellationRequested)
            {
                if (!_isConnected || _deviceHandle == IntPtr.Zero)
                {
                    if (_currentStatus.State != FingerprintConnectionState.SdkMissing &&
                        DateTime.UtcNow - lastReconnectAttemptUtc >= reconnectInterval)
                    {
                        lastReconnectAttemptUtc = DateTime.UtcNow;
                        if (await _lifecycleGate.WaitAsync(100, ct).ConfigureAwait(false))
                        {
                            try
                            {
                                if (!_isConnected)
                                {
                                    OpenHardwareInternal();
                                }
                            }
                            finally
                            {
                                _lifecycleGate.Release();
                            }
                        }
                    }

                    await Task.Delay(250, ct).ConfigureAwait(false);
                    continue;
                }

                if (_isEnrolling || _isIdentificationPaused)
                {
                    await Task.Delay(70, ct).ConfigureAwait(false);
                    continue;
                }

                if (!await _captureGate.WaitAsync(50, ct).ConfigureAwait(false))
                {
                    await Task.Delay(50, ct).ConfigureAwait(false);
                    continue;
                }

                try
                {
                    if (_isEnrolling || _isIdentificationPaused || !_isConnected || _deviceHandle == IntPtr.Zero)
                    {
                        continue;
                    }

                    var imgBuffer = new byte[_imageSize];
                    var templateBuffer = new byte[ZKTecoSdkConstants.TemplateBufferSize];
                    var templateLen = templateBuffer.Length;

                    var ret = _sdk.AcquireFingerprint(_deviceHandle, imgBuffer, templateBuffer, ref templateLen);
                    if (ret == ZKTecoSdkConstants.ZKFP_ERR_OK && templateLen > 0)
                    {
                        var capturedTemplate = new byte[templateLen];
                        Buffer.BlockCopy(templateBuffer, 0, capturedTemplate, 0, templateLen);

                        var imageCopy = new byte[_imageSize];
                        Buffer.BlockCopy(imgBuffer, 0, imageCopy, 0, _imageSize);

                        ProcessCapturedFingerprint(capturedTemplate, imageCopy);
                    }
                    else if (ZKTecoSdkConstants.IsDeviceDisconnectedError(ret))
                    {
                        HandleUnexpectedDisconnect(ret);
                    }
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Unexpected error inside ZKTeco scanning loop.");
                }
                finally
                {
                    _captureGate.Release();
                }

                await Task.Delay(80, ct).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException)
        {
            // Expected on shutdown.
        }
        finally
        {
            _isScanning = false;
        }
    }

    private void ProcessCapturedFingerprint(byte[] capturedTemplate, byte[] capturedImage)
    {
        var fid = 0;
        var score = 0;
        var isMatched = false;

        lock (_dbLock)
        {
            if (_dbHandle != IntPtr.Zero && !_cachedTemplates.IsEmpty)
            {
                var identifyRet = _sdk.DBIdentify(_dbHandle, capturedTemplate, ref fid, ref score);
                if (identifyRet == ZKTecoSdkConstants.ZKFP_ERR_OK && fid > 0)
                {
                    isMatched = true;
                }
            }
        }

        var nowUtc = DateTime.UtcNow;
        var cooldown = TimeSpan.FromSeconds(Math.Max(0, _settings.DebounceCooldownSeconds));

        if (cooldown > TimeSpan.Zero)
        {
            if (isMatched)
            {
                if (_lastMatchedMemberId == fid && nowUtc - _lastMatchedScanUtc < cooldown)
                {
                    _logger.LogDebug("Debounced repeated scan for MemberId {MemberId}.", fid);
                    return;
                }

                _lastMatchedMemberId = fid;
                _lastMatchedScanUtc = nowUtc;
            }
            else if (_lastUnmatchedTemplate is not null && nowUtc - _lastUnmatchedScanUtc < cooldown)
            {
                var sameFinger = false;
                lock (_dbLock)
                {
                    if (_dbHandle != IntPtr.Zero)
                    {
                        var matchScore = _sdk.DBMatch(_dbHandle, _lastUnmatchedTemplate, capturedTemplate);
                        sameFinger = matchScore > 0 || matchScore == ZKTecoSdkConstants.ZKFP_ERR_NOT_SUPPORT;
                    }
                }

                if (sameFinger)
                {
                    _logger.LogDebug("Debounced repeated unmatched finger scan.");
                    return;
                }
            }

            if (!isMatched)
            {
                _lastUnmatchedTemplate = capturedTemplate;
                _lastUnmatchedScanUtc = nowUtc;
            }
        }

        var result = new FingerprintScanResult(
            IsMatched: isMatched,
            MemberId: isMatched ? fid : null,
            MatchScore: isMatched ? score : 0,
            CapturedTemplate: capturedTemplate,
            FingerprintImage: capturedImage,
            ImageWidth: _imageWidth,
            ImageHeight: _imageHeight,
            ScannedAt: DateTime.Now);

        FingerprintScanned?.Invoke(this, result);
    }

    private bool OpenHardwareInternal()
    {
        try
        {
            return OpenHardwareCore();
        }
        catch (Exception ex)
        {
            _isConnected = false;
            _logger.LogError(ex, "Unhandled exception while opening ZKTeco Live10R hardware.");
            UpdateStatus(
                FingerprintConnectionState.Error,
                deviceCount: 0,
                statusMessage: "تعذر تهيئة جهاز البصمة",
                lastError: ex.Message);
            return false;
        }
    }

    private bool OpenHardwareCore()
    {
        if (Volatile.Read(ref _nativeCleanupFailed) != 0)
        {
            _isConnected = false;
            UpdateStatus(
                FingerprintConnectionState.Error,
                deviceCount: 0,
                statusMessage: "تعذر تحرير مقبض جهاز البصمة",
                lastError: "A previous ZKTeco handle could not be closed.");
            return false;
        }

        UpdateStatus(
            FingerprintConnectionState.Connecting,
            deviceCount: 0,
            statusMessage: "جاري الاتصال بجهاز ZKTeco Live10R...");

        if (!_sdk.TryEnsureLoaded(_settings.SdkAssemblyPath, out var sdkLoadError))
        {
            _isConnected = false;
            UpdateStatus(
                FingerprintConnectionState.SdkMissing,
                deviceCount: 0,
                statusMessage: "مكتبة ZKTeco SDK غير متوفرة",
                lastError: sdkLoadError);
            _logger.LogWarning("ZKTeco SDK load failed: {Error}", sdkLoadError);
            return false;
        }

        if (!_sdkInitialized)
        {
            var initRet = _sdk.Init();
            if (initRet != ZKTecoSdkConstants.ZKFP_ERR_OK &&
                initRet != ZKTecoSdkConstants.ZKFP_ERR_ALREADY_OPENED)
            {
                var err = !string.IsNullOrWhiteSpace(_sdk.LastLoadError)
                    ? _sdk.LastLoadError
                    : ZKTecoSdkConstants.DescribeError(initRet);
                var isNativeLoadFailure = initRet == ZKTecoSdkConstants.ZKFP_ERR_INITLIB &&
                                          !string.IsNullOrWhiteSpace(_sdk.LastLoadError);

                _isConnected = false;
                UpdateStatus(
                    isNativeLoadFailure ? FingerprintConnectionState.SdkMissing : FingerprintConnectionState.Error,
                    deviceCount: 0,
                    statusMessage: isNativeLoadFailure ? "مكتبة ZKTeco الأصلية غير متوافقة أو مفقودة" : "فشل تهيئة مكتبة البصمة",
                    lastError: err);
                _logger.LogWarning("zkfp2.Init failed with {Code}: {Error}", initRet, err);
                return false;
            }

            _sdkInitialized = true;
        }

        var deviceCount = _sdk.GetDeviceCount();
        if (deviceCount <= 0)
        {
            _isConnected = false;
            UpdateStatus(
                FingerprintConnectionState.Disconnected,
                deviceCount: 0,
                statusMessage: "جهاز البصمة غير متصل (تحقق من كابل USB)",
                lastError: ZKTecoSdkConstants.DescribeError(ZKTecoSdkConstants.ZKFP_ERR_NO_DEVICE));
            return false;
        }

        var targetIndex = _settings.DeviceIndex >= 0 && _settings.DeviceIndex < deviceCount
            ? _settings.DeviceIndex
            : 0;

        var devHandle = _sdk.OpenDevice(targetIndex);
        if (devHandle == IntPtr.Zero)
        {
            _isConnected = false;
            UpdateStatus(
                FingerprintConnectionState.Error,
                deviceCount: deviceCount,
                statusMessage: "تعذر فتح الاتصال بجهاز البصمة",
                lastError: ZKTecoSdkConstants.DescribeError(ZKTecoSdkConstants.ZKFP_ERR_OPEN));
            return false;
        }

        var dbHandle = _sdk.DBInit();
        if (dbHandle == IntPtr.Zero)
        {
            _deviceHandle = devHandle;
            CloseHardwareInternal();
            _isConnected = false;
            UpdateStatus(
                FingerprintConnectionState.Error,
                deviceCount: deviceCount,
                statusMessage: "تعذر تهيئة ذاكرة البصمات",
                lastError: ZKTecoSdkConstants.DescribeError(ZKTecoSdkConstants.ZKFP_ERR_MEMORY_NOT_ENOUGH));
            return false;
        }

        _deviceHandle = devHandle;
        lock (_dbLock)
        {
            _dbHandle = dbHandle;
        }

        ReadDeviceImageParameters(devHandle);
        var loadedCount = ReloadTemplatesIntoSdkMemory();

        _isConnected = true;
        UpdateStatus(
            FingerprintConnectionState.Connected,
            deviceCount: deviceCount,
            statusMessage: $"متصل بجهاز ZKTeco Live10R ({loadedCount} بصمة محمّلة)");

        _logger.LogInformation(
            "Connected to ZKTeco Live10R (index {DeviceIndex}, resolution {Width}x{Height}, templates {Count}).",
            targetIndex,
            _imageWidth,
            _imageHeight,
            loadedCount);

        return true;
    }

    private bool CloseHardwareInternal()
    {
        var succeeded = true;
        _isConnected = false;

        lock (_dbLock)
        {
            if (_dbHandle != IntPtr.Zero)
            {
                var dbHandle = _dbHandle;
                _dbHandle = IntPtr.Zero;
                try
                {
                    var result = _sdk.DBFree(dbHandle);
                    if (result != ZKTecoSdkConstants.ZKFP_ERR_OK)
                    {
                        succeeded = false;
                        _logger.LogWarning("ZKTeco DBFree failed during shutdown with {Code}: {Error}",
                            result,
                            ZKTecoSdkConstants.DescribeError(result));
                    }
                }
                catch (Exception ex)
                {
                    succeeded = false;
                    _logger.LogError(ex, "Failed to free the ZKTeco fingerprint database handle.");
                }
            }
        }

        if (_deviceHandle != IntPtr.Zero)
        {
            var deviceHandle = _deviceHandle;
            _deviceHandle = IntPtr.Zero;
            try
            {
                var result = _sdk.CloseDevice(deviceHandle);
                if (result != ZKTecoSdkConstants.ZKFP_ERR_OK)
                {
                    succeeded = false;
                    _logger.LogWarning("ZKTeco CloseDevice failed during shutdown with {Code}: {Error}",
                        result,
                        ZKTecoSdkConstants.DescribeError(result));
                }
            }
            catch (Exception ex)
            {
                succeeded = false;
                _logger.LogError(ex, "Failed to close the ZKTeco device handle.");
            }
        }

        if (_sdkInitialized)
        {
            _sdkInitialized = false;
            try
            {
                var result = _sdk.Terminate();
                if (result != ZKTecoSdkConstants.ZKFP_ERR_OK)
                {
                    succeeded = false;
                    _logger.LogWarning("ZKTeco Terminate failed during shutdown with {Code}: {Error}",
                        result,
                        ZKTecoSdkConstants.DescribeError(result));
                }
            }
            catch (Exception ex)
            {
                succeeded = false;
                _logger.LogError(ex, "Failed to terminate the ZKTeco SDK.");
            }
        }

        if (!succeeded)
        {
            Interlocked.Exchange(ref _nativeCleanupFailed, 1);
        }

        return succeeded;
    }

    private void HandleUnexpectedDisconnect(int errorCode)
    {
        _logger.LogWarning(
            "ZKTeco device disconnected unexpectedly (code {ErrorCode}: {Description}).",
            errorCode,
            ZKTecoSdkConstants.DescribeError(errorCode));

        if (_lifecycleGate.Wait(0))
        {
            try
            {
                CloseHardwareInternal();
                UpdateStatus(
                    FingerprintConnectionState.Disconnected,
                    deviceCount: 0,
                    statusMessage: "تم فصل جهاز البصمة — جاري محاولة إعادة الاتصال تلقائياً...",
                    lastError: ZKTecoSdkConstants.DescribeError(errorCode));
            }
            finally
            {
                _lifecycleGate.Release();
            }
        }
    }

    private void ReadDeviceImageParameters(IntPtr devHandle)
    {
        var width = ReadIntParameter(devHandle, ZKTecoSdkConstants.ParamImageWidth);
        var height = ReadIntParameter(devHandle, ZKTecoSdkConstants.ParamImageHeight);
        var size = ReadIntParameter(devHandle, ZKTecoSdkConstants.ParamImageSize);

        _imageWidth = width > 0 ? width : ZKTecoSdkConstants.DefaultImageWidth;
        _imageHeight = height > 0 ? height : ZKTecoSdkConstants.DefaultImageHeight;
        _imageSize = size > 0 ? size : _imageWidth * _imageHeight;
    }

    private int ReadIntParameter(IntPtr devHandle, int paramCode)
    {
        var buffer = new byte[4];
        var len = buffer.Length;
        var ret = _sdk.GetParameters(devHandle, paramCode, buffer, ref len);
        return ret == ZKTecoSdkConstants.ZKFP_ERR_OK && len >= 4
            ? BitConverter.ToInt32(buffer, 0)
            : 0;
    }

    private int ReloadTemplatesIntoSdkMemory()
    {
        lock (_dbLock)
        {
            if (_dbHandle == IntPtr.Zero)
            {
                return 0;
            }

            _sdk.DBClear(_dbHandle);
            var loaded = 0;

            foreach (var kvp in _cachedTemplates)
            {
                var ret = _sdk.DBAdd(_dbHandle, kvp.Key, kvp.Value);
                if (ret == ZKTecoSdkConstants.ZKFP_ERR_OK)
                {
                    loaded++;
                }
                else
                {
                    _logger.LogWarning(
                        "Skipped loading fingerprint template for MemberId {MemberId}: {Error}",
                        kvp.Key,
                        ZKTecoSdkConstants.DescribeError(ret));
                }
            }

            return loaded;
        }
    }

    private void TryPulseHardwareFeedback(bool success)
    {
        if (!_isConnected || _deviceHandle == IntPtr.Zero)
        {
            return;
        }

        try
        {
            var on = BitConverter.GetBytes(1);
            var ledCode = success ? ZKTecoSdkConstants.ParamGreenLed : ZKTecoSdkConstants.ParamRedLed;
            _sdk.SetParameters(_deviceHandle, ledCode, on, on.Length);
            _sdk.SetParameters(_deviceHandle, ZKTecoSdkConstants.ParamBeep, on, on.Length);
        }
        catch
        {
            // Some Live10R firmware versions do not expose LED/Beep parameter codes.
        }
    }

    private void EmitEnrollmentProgress(
        int currentStep,
        int totalSteps,
        bool isCompleted,
        bool isFailed,
        string statusMessage,
        byte[]? mergedTemplate = null,
        byte[]? fingerprintImage = null,
        int imageWidth = 0,
        int imageHeight = 0)
    {
        EnrollmentProgress?.Invoke(
            this,
            new FingerprintEnrollmentProgress(
                currentStep,
                totalSteps,
                isCompleted,
                isFailed,
                statusMessage,
                mergedTemplate,
                fingerprintImage,
                imageWidth,
                imageHeight));
    }

    private void UpdateStatus(
        FingerprintConnectionState state,
        int deviceCount,
        string statusMessage,
        string? lastError = null)
    {
        int templateCount;
        lock (_dbLock)
        {
            templateCount = _dbHandle != IntPtr.Zero
                ? Math.Max(0, _sdk.DBCount(_dbHandle))
                : _cachedTemplates.Count;

            if (templateCount == 0 && !_cachedTemplates.IsEmpty && _dbHandle != IntPtr.Zero)
            {
                templateCount = _cachedTemplates.Count;
            }
        }

        var next = new FingerprintConnectionStatus(
            State: state,
            DeviceCount: deviceCount,
            LoadedTemplatesCount: templateCount,
            StatusMessage: statusMessage,
            LastError: lastError);

        _currentStatus = next;
        ConnectionStateChanged?.Invoke(this, next);
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            Volatile.Read(ref _disposed) == 1 || Volatile.Read(ref _shutdownStarted) == 1,
            this);
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        try
        {
            StopAsync().GetAwaiter().GetResult();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during synchronous disposal of ZKTecoLive10RService.");
        }

        DisposeGatesIfStopped();
        GC.SuppressFinalize(this);
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 1)
        {
            return;
        }

        try
        {
            await StopAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Error during async disposal of ZKTecoLive10RService.");
        }

        DisposeGatesIfStopped();
        GC.SuppressFinalize(this);
    }

    private void DisposeGatesIfStopped()
    {
        lock (_stopLock)
        {
            if (_stopTask?.IsCompletedSuccessfully == true &&
                _scanningTask is null &&
                _loopCts is null &&
                Volatile.Read(ref _nativeCleanupFailed) == 0 &&
                !_sdkInitialized &&
                _deviceHandle == IntPtr.Zero &&
                _dbHandle == IntPtr.Zero &&
                !_isEnrolling)
            {
                _lifecycleGate.Dispose();
                _captureGate.Dispose();
                return;
            }
        }

        _logger.LogWarning("Keeping ZKTeco synchronization gates alive because shutdown did not reach a safe stopped state.");
    }
}
