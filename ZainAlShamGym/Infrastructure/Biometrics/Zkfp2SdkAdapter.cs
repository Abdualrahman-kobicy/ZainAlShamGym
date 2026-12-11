using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;

namespace ZainAlShamGym.Infrastructure.Biometrics;

/// <summary>
/// Dynamic, strongly-typed adapter around ZKTeco's libzkfpcsharp.dll (zkfp2 class).
/// Uses late-bound delegates so the application compiles without requiring the vendor DLL
/// at build time and degrades gracefully if libzkfpcsharp.dll / libzkfp.dll is missing
/// or has a CPU architecture mismatch (x86 vs x64).
/// </summary>
public sealed class Zkfp2SdkAdapter
{
    public delegate int GetParametersDelegate(IntPtr devHandle, int code, byte[] paramValue, ref int size);
    public delegate int SetParametersDelegate(IntPtr devHandle, int code, byte[] paramValue, int size);
    public delegate int DBMergeDelegate(IntPtr dbHandle, byte[] temp1, byte[] temp2, byte[] temp3, byte[] regTmp, ref int regTmpLen);
    public delegate int DBIdentifyDelegate(IntPtr dbHandle, byte[] fpTmp, ref int fid, ref int score);
    public delegate int AcquireFingerprintDelegate(IntPtr devHandle, byte[] imgBuffer, byte[] template, ref int size);

    private readonly object _loadLock = new();
    private bool _isLoaded;

    private Func<int>? _init;
    private Func<int>? _terminate;
    private Func<int>? _getDeviceCount;
    private Func<int, IntPtr>? _openDevice;
    private Func<IntPtr, int>? _closeDevice;
    private GetParametersDelegate? _getParameters;
    private SetParametersDelegate? _setParameters;
    private Func<IntPtr>? _dbInit;
    private Func<IntPtr, int>? _dbFree;
    private Func<IntPtr, int, byte[], int>? _dbAdd;
    private Func<IntPtr, int, int>? _dbDel;
    private Func<IntPtr, int>? _dbClear;
    private Func<IntPtr, int>? _dbCount;
    private DBMergeDelegate? _dbMerge;
    private DBIdentifyDelegate? _dbIdentify;
    private Func<IntPtr, byte[], byte[], int>? _dbMatch;
    private AcquireFingerprintDelegate? _acquireFingerprint;

    public bool IsLoaded => _isLoaded;
    public string? LoadedAssemblyPath { get; private set; }
    public string? LastLoadError { get; private set; }

    public bool TryEnsureLoaded(string configuredAssemblyPath, out string? errorMessage)
    {
        lock (_loadLock)
        {
            if (_isLoaded)
            {
                errorMessage = null;
                return true;
            }

            try
            {
                var resolvedPath = ResolveSdkPath(configuredAssemblyPath);
                if (resolvedPath is null)
                {
                    LastLoadError =
                        $"ملف مكتبة ZKTeco SDK غير موجود ({configuredAssemblyPath}). " +
                        "يرجى وضع libzkfpcsharp.dll و libzkfp.dll بجانب التطبيق أو داخل مجلد Libs.";
                    errorMessage = LastLoadError;
                    return false;
                }

                EnsureNativeSearchPath(Path.GetDirectoryName(resolvedPath));

                var assembly = Assembly.LoadFrom(resolvedPath);
                var zkfp2Type = assembly.GetType("libzkfpcsharp.zkfp2", throwOnError: false)
                    ?? assembly.GetTypes().FirstOrDefault(t => string.Equals(t.Name, "zkfp2", StringComparison.Ordinal));

                if (zkfp2Type is null)
                {
                    LastLoadError = $"الملف '{resolvedPath}' لا يحتوي على الصنف libzkfpcsharp.zkfp2.";
                    errorMessage = LastLoadError;
                    return false;
                }

                _init = BindRequired<Func<int>>(zkfp2Type, "Init", Type.EmptyTypes);
                _terminate = BindRequired<Func<int>>(zkfp2Type, "Terminate", Type.EmptyTypes);
                _getDeviceCount = BindRequired<Func<int>>(zkfp2Type, "GetDeviceCount", Type.EmptyTypes);
                _openDevice = BindRequired<Func<int, IntPtr>>(zkfp2Type, "OpenDevice", new[] { typeof(int) });
                _closeDevice = BindRequired<Func<IntPtr, int>>(zkfp2Type, "CloseDevice", new[] { typeof(IntPtr) });

                _getParameters = BindRequired<GetParametersDelegate>(
                    zkfp2Type,
                    "GetParameters",
                    new[] { typeof(IntPtr), typeof(int), typeof(byte[]), typeof(int).MakeByRefType() });

                _setParameters = BindOptional<SetParametersDelegate>(
                    zkfp2Type,
                    "SetParameters",
                    new[] { typeof(IntPtr), typeof(int), typeof(byte[]), typeof(int) });

                _dbInit = BindRequired<Func<IntPtr>>(zkfp2Type, "DBInit", Type.EmptyTypes);
                _dbFree = BindRequired<Func<IntPtr, int>>(zkfp2Type, "DBFree", new[] { typeof(IntPtr) });
                _dbAdd = BindRequired<Func<IntPtr, int, byte[], int>>(
                    zkfp2Type,
                    "DBAdd",
                    new[] { typeof(IntPtr), typeof(int), typeof(byte[]) });
                _dbDel = BindRequired<Func<IntPtr, int, int>>(
                    zkfp2Type,
                    "DBDel",
                    new[] { typeof(IntPtr), typeof(int) });
                _dbClear = BindRequired<Func<IntPtr, int>>(zkfp2Type, "DBClear", new[] { typeof(IntPtr) });
                _dbCount = BindOptional<Func<IntPtr, int>>(zkfp2Type, "DBCount", new[] { typeof(IntPtr) });

                _dbMerge = BindRequired<DBMergeDelegate>(
                    zkfp2Type,
                    "DBMerge",
                    new[]
                    {
                        typeof(IntPtr), typeof(byte[]), typeof(byte[]), typeof(byte[]),
                        typeof(byte[]), typeof(int).MakeByRefType()
                    });

                _dbIdentify = BindRequired<DBIdentifyDelegate>(
                    zkfp2Type,
                    "DBIdentify",
                    new[] { typeof(IntPtr), typeof(byte[]), typeof(int).MakeByRefType(), typeof(int).MakeByRefType() });

                _dbMatch = BindOptional<Func<IntPtr, byte[], byte[], int>>(
                    zkfp2Type,
                    "DBMatch",
                    new[] { typeof(IntPtr), typeof(byte[]), typeof(byte[]) });

                _acquireFingerprint = BindRequired<AcquireFingerprintDelegate>(
                    zkfp2Type,
                    "AcquireFingerprint",
                    new[] { typeof(IntPtr), typeof(byte[]), typeof(byte[]), typeof(int).MakeByRefType() });

                LoadedAssemblyPath = resolvedPath;
                LastLoadError = null;
                _isLoaded = true;
                errorMessage = null;
                return true;
            }
            catch (BadImageFormatException ex)
            {
                var arch = Environment.Is64BitProcess ? "x64 (64-bit)" : "x86 (32-bit)";
                LastLoadError =
                    $"تعارض في معمارية مكتبة ZKTeco SDK: التطبيق يعمل بمعمارية {arch}. " +
                    $"يرجى مطابقة PlatformTarget مع معمارية libzkfpcsharp.dll ({ex.Message}).";
                errorMessage = LastLoadError;
                return false;
            }
            catch (Exception ex)
            {
                LastLoadError = $"تعذر تحميل مكتبة ZKTeco SDK: {ex.Message}";
                errorMessage = LastLoadError;
                return false;
            }
        }
    }

    public int Init() => InvokeSafe(() => _init!());
    public int Terminate() => InvokeSafe(() => _terminate!());
    public int GetDeviceCount() => InvokeSafe(() => _getDeviceCount!());
    public IntPtr OpenDevice(int index) => InvokeSafePtr(() => _openDevice!(index));
    public int CloseDevice(IntPtr devHandle) => InvokeSafe(() => _closeDevice!(devHandle));

    public int GetParameters(IntPtr devHandle, int code, byte[] paramValue, ref int size)
    {
        EnsureLoaded();
        return _getParameters!(devHandle, code, paramValue, ref size);
    }

    public int SetParameters(IntPtr devHandle, int code, byte[] paramValue, int size)
    {
        if (_setParameters is null)
        {
            return ZKTecoSdkConstants.ZKFP_ERR_NOT_SUPPORT;
        }

        return InvokeSafe(() => _setParameters(devHandle, code, paramValue, size));
    }

    public IntPtr DBInit() => InvokeSafePtr(() => _dbInit!());
    public int DBFree(IntPtr dbHandle) => InvokeSafe(() => _dbFree!(dbHandle));
    public int DBAdd(IntPtr dbHandle, int fid, byte[] regTmp) => InvokeSafe(() => _dbAdd!(dbHandle, fid, regTmp));
    public int DBDel(IntPtr dbHandle, int fid) => InvokeSafe(() => _dbDel!(dbHandle, fid));
    public int DBClear(IntPtr dbHandle) => InvokeSafe(() => _dbClear!(dbHandle));
    public int DBCount(IntPtr dbHandle) => _dbCount is null ? -1 : InvokeSafe(() => _dbCount(dbHandle));

    public int DBMerge(IntPtr dbHandle, byte[] temp1, byte[] temp2, byte[] temp3, byte[] regTmp, ref int regTmpLen)
    {
        EnsureLoaded();
        return _dbMerge!(dbHandle, temp1, temp2, temp3, regTmp, ref regTmpLen);
    }

    public int DBIdentify(IntPtr dbHandle, byte[] fpTmp, ref int fid, ref int score)
    {
        EnsureLoaded();
        return _dbIdentify!(dbHandle, fpTmp, ref fid, ref score);
    }

    public int DBMatch(IntPtr dbHandle, byte[] temp1, byte[] temp2)
    {
        if (_dbMatch is null)
        {
            return ZKTecoSdkConstants.ZKFP_ERR_NOT_SUPPORT;
        }

        return InvokeSafe(() => _dbMatch(dbHandle, temp1, temp2));
    }

    public int AcquireFingerprint(IntPtr devHandle, byte[] imgBuffer, byte[] template, ref int size)
    {
        EnsureLoaded();
        return _acquireFingerprint!(devHandle, imgBuffer, template, ref size);
    }

    private void EnsureLoaded()
    {
        if (!_isLoaded)
        {
            throw new InvalidOperationException(LastLoadError ?? "ZKTeco SDK is not loaded.");
        }
    }

    private int InvokeSafe(Func<int> call)
    {
        EnsureLoaded();
        try
        {
            return call();
        }
        catch (DllNotFoundException ex)
        {
            LastLoadError = $"المكتبة الأصلية libzkfp.dll مفقودة أو غير مثبتة: {ex.Message}";
            return ZKTecoSdkConstants.ZKFP_ERR_INITLIB;
        }
        catch (BadImageFormatException ex)
        {
            LastLoadError = $"تعارض معمارية libzkfp.dll (x86/x64): {ex.Message}";
            return ZKTecoSdkConstants.ZKFP_ERR_INITLIB;
        }
    }

    private IntPtr InvokeSafePtr(Func<IntPtr> call)
    {
        EnsureLoaded();
        try
        {
            return call();
        }
        catch (DllNotFoundException ex)
        {
            LastLoadError = $"المكتبة الأصلية libzkfp.dll مفقودة أو غير مثبتة: {ex.Message}";
            return IntPtr.Zero;
        }
        catch (BadImageFormatException ex)
        {
            LastLoadError = $"تعارض معمارية libzkfp.dll (x86/x64): {ex.Message}";
            return IntPtr.Zero;
        }
    }

    private static string? ResolveSdkPath(string configuredPath)
    {
        var candidates = new List<string>();
        var fileName = string.IsNullOrWhiteSpace(configuredPath)
            ? "libzkfpcsharp.dll"
            : Path.GetFileName(configuredPath);

        if (!string.IsNullOrWhiteSpace(configuredPath))
        {
            if (Path.IsPathRooted(configuredPath))
            {
                candidates.Add(configuredPath);
            }
            else
            {
                candidates.Add(Path.Combine(AppContext.BaseDirectory, configuredPath));
            }
        }

        candidates.Add(Path.Combine(AppContext.BaseDirectory, fileName));
        candidates.Add(Path.Combine(AppContext.BaseDirectory, "Libs", fileName));
        candidates.Add(Path.Combine(Environment.CurrentDirectory, fileName));
        candidates.Add(Path.Combine(Environment.CurrentDirectory, "Libs", fileName));

        return candidates.FirstOrDefault(File.Exists);
    }

    private static void EnsureNativeSearchPath(string? sdkDirectory)
    {
        var libsDirs = new[]
        {
            sdkDirectory,
            Path.Combine(AppContext.BaseDirectory, "Libs"),
            AppContext.BaseDirectory
        }
        .Where(d => !string.IsNullOrWhiteSpace(d) && Directory.Exists(d))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

        if (libsDirs.Count == 0)
        {
            return;
        }

        var currentPath = Environment.GetEnvironmentVariable("PATH") ?? string.Empty;
        var pathParts = currentPath.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        var missingDirs = libsDirs
            .Where(d => !pathParts.Contains(d!, StringComparer.OrdinalIgnoreCase))
            .ToList();

        if (missingDirs.Count > 0)
        {
            var updated = string.Join(Path.PathSeparator, missingDirs.Concat(new[] { currentPath }));
            Environment.SetEnvironmentVariable("PATH", updated);
        }

        if (!string.IsNullOrWhiteSpace(sdkDirectory))
        {
            try
            {
                SetDllDirectory(sdkDirectory);
            }
            catch
            {
                // Ignore if OS restricts SetDllDirectory; PATH update still applies.
            }
        }
    }

    private static TDelegate BindRequired<TDelegate>(Type type, string methodName, Type[] parameterTypes)
        where TDelegate : Delegate
    {
        var method = type.GetMethod(
                methodName,
                BindingFlags.Public | BindingFlags.Static,
                binder: null,
                types: parameterTypes,
                modifiers: null)
            ?? type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)
            ?? throw new MissingMethodException(type.FullName, methodName);

        return (TDelegate)Delegate.CreateDelegate(typeof(TDelegate), method);
    }

    private static TDelegate? BindOptional<TDelegate>(Type type, string methodName, Type[] parameterTypes)
        where TDelegate : Delegate
    {
        var method = type.GetMethod(
                methodName,
                BindingFlags.Public | BindingFlags.Static,
                binder: null,
                types: parameterTypes,
                modifiers: null)
            ?? type.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static);

        return method is null ? null : (TDelegate)Delegate.CreateDelegate(typeof(TDelegate), method);
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetDllDirectory(string lpPathName);
}
