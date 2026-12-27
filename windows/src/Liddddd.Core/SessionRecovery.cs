namespace Liddddd.Core;

/// <summary>
/// Puts the PC back after a process that owned a session died. The app runs this at launch and the
/// watchdog runs it when the app dies. It depends only on the saved record.
/// </summary>
public static class SessionRecovery
{
    /// <returns>Why the leftover session ended, or null if there was none.</returns>
    /// <exception cref="LidddddException">Recovery did not finish. The record is still saved, so
    /// calling this again continues it.</exception>
    public static StopEvent? Recover(ISessionStore store, IPowerControl power, IClock clock)
    {
        var load = default(SessionLoad);
        LidddddException.Wrap(LidddddError.StoreInaccessible, () => load = store.Load());

        StopEvent stop;
        switch (load)
        {
            case SessionLoad.Stored(var record):
                var reason = SessionPolicy.LeftoverReason(record, clock.TickSeconds);
                if (record.PendingStopReason is null)
                {
                    // Keeps the reason if recovery has to be repeated. Restoring matters more.
                    try { store.Save(record with { PendingStopReason = reason }); } catch { }
                }
                if (record.Original is { } original)
                    PlanSettings.Restore(power, original, writeIfUnreadable: false);
                stop = StopEvent.For(record, reason, clock.Now);
                break;
            case SessionLoad.Corrupt:
                // The original settings are lost, so leave the current ones alone.
                stop = new StopEvent(StopReason.StateCorrupted, clock.Now);
                break;
            default:
                return null;
        }

        LidddddException.Wrap(LidddddError.StoreInaccessible, store.Clear);
        try { store.SaveLastStop(stop); } catch { }
        return stop;
    }
}
