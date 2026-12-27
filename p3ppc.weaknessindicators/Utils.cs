using Reloaded.Memory.SigScan.ReloadedII.Interfaces;
using Reloaded.Mod.Interfaces;
using System.Diagnostics;

namespace p3ppc.weaknessindicators;

internal static unsafe class Utils
{
    private const string LogPrefix = "[Weakness Indicators]";

    private static ILogger _logger = null!;
    private static IStartupScanner _startupScanner = null!;

    internal static nint BaseAddress { get; private set; }

    internal static bool Initialise(ILogger logger, IModLoader modLoader)
    {
        _logger = logger;

        using var thisProcess = Process.GetCurrentProcess();
        BaseAddress = thisProcess.MainModule!.BaseAddress;

        var startupScannerController = modLoader.GetController<IStartupScanner>();
        if (startupScannerController == null || !startupScannerController.TryGetTarget(out var startupScanner) || startupScanner == null)
        {
            LogError("Reloaded SigScan is not ready, so the mod stopped.");
            return false;
        }

        _startupScanner = startupScanner;
        return true;
    }

    internal static void Log(string message) => _logger.WriteLine($"{LogPrefix} {message}");

    internal static void LogError(string message) => _logger.WriteLine($"{LogPrefix} ERROR: {message}", System.Drawing.Color.Red);

    internal static void SigScan(string pattern, string name, Action<nint> action)
    {
        _startupScanner.AddMainModuleScan(pattern, result =>
        {
            if (!result.Found)
            {
                LogError($"Unable to find {name}.");
                return;
            }

            try
            {
                action(result.Offset + BaseAddress);
            }
            catch (Exception ex)
            {
                LogError($"Failed to set up {name}: {ex.Message}");
            }
        });
    }

    internal static nint GetGlobalAddress(nint ptrAddress) => *(int*)ptrAddress + ptrAddress + 4;

    internal static nint GetCallTarget(nint callAddress) => GetGlobalAddress(callAddress + 1);
}
