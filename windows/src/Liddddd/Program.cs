using Liddddd.Core;

namespace Liddddd;

internal static class Program
{
    private const int Success = 0;
    private const int Failure = 1;
    private const int InvalidArguments = 2;

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan RetryInterval = TimeSpan.FromMilliseconds(100);

    private static int Main(string[] arguments) => arguments switch
    {
        [] => RunApp(isLogin: false),
        [StartAtLogin.Argument] => RunApp(isLogin: true),
        [Watchdog.Argument, var parentId] => Watchdog.Run(parentId),
        ["--quit"] => Quit(uninstall: false),
        ["--uninstall"] => Quit(uninstall: true),
        _ => InvalidArguments,
    };

    private static int RunApp(bool isLogin)
    {
        var deadline = Environment.TickCount64 + (long)Timeout.TotalMilliseconds;
        // If neither works, an app is still starting or a watchdog is recovering. Both are brief.
        while (Environment.TickCount64 < deadline)
        {
            using var ownership = SessionOwnership.TryAcquire(RetryInterval);
            if (ownership is not null)
            {
                new TrayApp(opensMenu: !isLogin).Run();
                return Success;
            }
            if (isLogin ? TrayApp.IsRunning : TrayApp.RequestMenu()) return Success;
        }
        return Failure;
    }

    /// <summary>Ends the running app, and leaves no session behind in any case.</summary>
    private static int Quit(bool uninstall)
    {
        var deadline = Environment.TickCount64 + (long)Timeout.TotalMilliseconds;
        while (Environment.TickCount64 < deadline)
        {
            using var ownership = SessionOwnership.TryAcquire(RetryInterval);
            if (ownership is not null)
            {
                if (!Recovery.TryRun(attempts: 3)) return Failure;
                return !uninstall || RemoveTraces() ? Success : Failure;
            }
            // Also waits for the process, because its file cannot be deleted before that.
            using var process = TrayApp.RequestQuit();
            process?.WaitOne(Timeout);
        }
        return Failure;
    }

    private static bool RemoveTraces()
    {
        try
        {
            StartAtLogin.Set(false);
            AppData.Delete();
            return true;
        }
        catch (Exception e) when (e is LidddddException or IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }
}
