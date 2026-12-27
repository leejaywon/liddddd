using System.Security;
using Liddddd.Core;
using Microsoft.Win32;

namespace Liddddd;

/// <summary>The app's entry in the user's Run key. The registry is the only record of the choice.</summary>
internal static class StartAtLogin
{
    /// <summary>Tells the app that Windows started it, so that it does not open its menu.</summary>
    public const string Argument = "--login";

    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    // Where Windows Settings and Task Manager turn a Run entry off without deleting it.
    private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run";
    private const string ValueName = LidddddConstants.ProductName;

    private static string Command => $"\"{Environment.ProcessPath}\" {Argument}";

    /// <summary>Whether this copy of the app will start at login.</summary>
    public static bool IsEnabled
    {
        get
        {
            try
            {
                using var run = Registry.CurrentUser.OpenSubKey(RunKey);
                using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey);
                var isTurnedOff = approved?.GetValue(ValueName) is byte[] { Length: > 0 } state && (state[0] & 1) != 0;
                return !isTurnedOff
                    && string.Equals(run?.GetValue(ValueName) as string, Command, StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception e) when (IsAccessFailure(e))
            {
                return false;
            }
        }
    }

    public static void Set(bool enabled)
    {
        try
        {
            using var approved = Registry.CurrentUser.OpenSubKey(ApprovedKey, writable: true);
            approved?.DeleteValue(ValueName, throwOnMissingValue: false);
            using var run = Registry.CurrentUser.CreateSubKey(RunKey);
            if (enabled) run.SetValue(ValueName, Command);
            else run.DeleteValue(ValueName, throwOnMissingValue: false);
        }
        catch (Exception e) when (IsAccessFailure(e))
        {
            throw new LidddddException(LidddddError.StartAtLoginFailed, e);
        }
    }

    private static bool IsAccessFailure(Exception e) =>
        e is IOException or UnauthorizedAccessException or SecurityException;
}
