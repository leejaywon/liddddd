using Microsoft.Win32.SafeHandles;

namespace Liddddd;

/// <summary>
/// The right to touch the saved session and the lid setting. The running app holds it for its whole
/// life, and Windows passes it on when the app dies. So the app, its watchdog and the uninstaller can
/// never recover a session at the same time, or recover one that belongs to a running app.
/// </summary>
internal sealed class SessionOwnership : IDisposable
{
    private readonly Mutex mutex;

    private SessionOwnership(Mutex mutex) => this.mutex = mutex;

    /// <summary>Dispose the result on the same thread.</summary>
    public static SessionOwnership? TryAcquire(TimeSpan timeout)
    {
        Mutex mutex;
        try
        {
            mutex = new Mutex(false, @"Local\Liddddd.Session");
        }
        catch (UnauthorizedAccessException)
        {
            // An instance that runs as administrator holds it.
            Thread.Sleep(timeout);
            return null;
        }
        try
        {
            if (mutex.WaitOne(timeout)) return new SessionOwnership(mutex);
        }
        catch (AbandonedMutexException)
        {
            return new SessionOwnership(mutex);
        }
        mutex.Dispose();
        return null;
    }

    public void Dispose()
    {
        mutex.ReleaseMutex();
        mutex.Dispose();
    }
}

/// <summary>A process that can be waited for.</summary>
internal sealed class ProcessWaitHandle : WaitHandle
{
    public ProcessWaitHandle(nint handle) => SafeWaitHandle = new SafeWaitHandle(handle, ownsHandle: true);

    /// <summary>Null if the process does not exist or belongs to someone else.</summary>
    public static ProcessWaitHandle? Open(uint processId) =>
        Native.OpenProcess(Native.SYNCHRONIZE, 0, processId) is var handle and not 0
            ? new ProcessWaitHandle(handle) : null;

    public void Terminate() => _ = Native.TerminateProcess(SafeWaitHandle.DangerousGetHandle(), 1);
}
