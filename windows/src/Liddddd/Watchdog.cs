using System.ComponentModel;
using Liddddd.Core;

namespace Liddddd;

/// <summary>
/// Runs this program again as <c>--watchdog</c>, to restore the lid setting if this process dies.
/// The two talk through two events named after this process.
/// </summary>
internal sealed unsafe class Watchdog : IWatchdog
{
    public const string Argument = "--watchdog";

    private static readonly TimeSpan StartTimeout = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan StopTimeout = TimeSpan.FromSeconds(3);

    private EventWaitHandle? stopEvent;
    private ProcessWaitHandle? process;

    public void Start()
    {
        Stop();
        var id = (uint)Environment.ProcessId;
        try
        {
            stopEvent = new EventWaitHandle(false, EventResetMode.ManualReset, StopEventName(id));
            using var readyEvent = new EventWaitHandle(false, EventResetMode.ManualReset, ReadyEventName(id));
            process = Launch($"{Argument} {id}");
            if (WaitHandle.WaitAny([readyEvent, process], StartTimeout) != 0)
                throw new InvalidOperationException("The watchdog did not become ready.");
        }
        catch
        {
            Stop();
            throw;
        }
    }

    public void Stop()
    {
        if (process is not null)
        {
            stopEvent?.Set();
            if (!process.WaitOne(StopTimeout))
            {
                // It only waits while this process lives, so this cannot interrupt a recovery.
                process.Terminate();
                process.WaitOne(StopTimeout);
            }
            process.Dispose();
            process = null;
        }
        stopEvent?.Dispose();
        stopEvent = null;
    }

    /// <summary>The whole life of the watchdog process.</summary>
    /// <returns>The exit code.</returns>
    public static int Run(string parentId)
    {
        if (!uint.TryParse(parentId, out var id)) return 2;
        using var parent = ProcessWaitHandle.Open(id);
        if (parent is null
            || !EventWaitHandle.TryOpenExisting(StopEventName(id), out var stop)
            || !EventWaitHandle.TryOpenExisting(ReadyEventName(id), out var ready))
            return 1;
        ready.Set();
        ready.Dispose();

        if (WaitHandle.WaitAny([stop, parent]) == 0) return 0;

        // If another process already took over, it recovers the session itself.
        using var ownership = SessionOwnership.TryAcquire(TimeSpan.Zero);
        return ownership is null || Recovery.TryRun(attempts: 5) ? 0 : 1;
    }

    private static string StopEventName(uint id) => $@"Local\Liddddd.Watchdog.{id}.Stop";

    private static string ReadyEventName(uint id) => $@"Local\Liddddd.Watchdog.{id}.Ready";

    private static ProcessWaitHandle Launch(string arguments)
    {
        var path = Environment.ProcessPath!;
        var startup = new Native.STARTUPINFOW
        {
            cb = (uint)sizeof(Native.STARTUPINFOW),
            // No busy pointer while it starts.
            dwFlags = Native.STARTF_FORCEOFFFEEDBACK,
        };
        Native.PROCESS_INFORMATION information;
        // Windows may write to the command line, so it cannot be a string.
        fixed (char* application = path, commandLine = $"\"{path}\" {arguments}\0".ToCharArray())
        {
            if (Native.CreateProcessW(
                application, commandLine, 0, 0, 0, 0, 0, null, &startup, &information) == 0)
                throw new Win32Exception();
        }
        _ = Native.CloseHandle(information.hThread);
        return new ProcessWaitHandle(information.hProcess);
    }
}

internal static class Recovery
{
    /// <summary>Recovers a leftover session. The caller must hold <see cref="SessionOwnership"/>.</summary>
    public static bool TryRun(int attempts)
    {
        var store = new JsonSessionStore(AppData.Directory);
        var power = new WindowsPower();
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                SessionRecovery.Recover(store, power, new WindowsClock());
                return true;
            }
            catch (LidddddException)
            {
                if (attempt == attempts) return false;
                Thread.Sleep(1000);
            }
        }
    }
}
