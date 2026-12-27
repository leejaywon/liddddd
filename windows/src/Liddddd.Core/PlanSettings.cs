namespace Liddddd.Core;

/// <summary>
/// Turns off the power plan settings that would put the PC to sleep, and puts them back. All of them
/// work the same way: one number for AC, one for battery, and 0 means the PC stays awake.
/// </summary>
internal static class PlanSettings
{
    private sealed record Setting(
        Func<PowerSource, uint> Original,
        Func<Func<PowerSource, uint>?> Read,
        Action<PowerSource, uint> Write,
        LidddddError Unreadable,
        LidddddError WriteFailed,
        LidddddError Unconfirmed);

    private static readonly PowerSource[] Sources = [PowerSource.AC, PowerSource.Battery];

    /// <summary>Writes 0 to every value that is not 0 already. The caller has to verify the result.</summary>
    public static void TurnOff(IPowerControl power, OriginalSettings original)
    {
        foreach (var setting in All(power, original))
        {
            foreach (var source in Sources.Where(source => setting.Original(source) != 0))
                LidddddException.Wrap(setting.WriteFailed, () => setting.Write(source, 0));
        }
    }

    /// <summary>
    /// Writes each original value back if the current one is still the 0 that the session set. Any
    /// other value was set by someone else since, and stays.
    /// </summary>
    /// <param name="writeIfUnreadable">Write the values of a setting even if it cannot be read now.</param>
    /// <exception cref="LidddddException">A value is not restored, or that cannot be confirmed.
    /// Everything else still was restored.</exception>
    public static void Restore(IPowerControl power, OriginalSettings original, bool writeIfUnreadable)
    {
        if (!power.PowerPlanExists(original.PowerPlan)) return;

        LidddddException? firstError = null;
        foreach (var setting in All(power, original))
        {
            try
            {
                Restore(setting, writeIfUnreadable);
            }
            catch (LidddddException e)
            {
                firstError ??= e;
            }
        }
        if (firstError is not null) throw firstError;
    }

    private static void Restore(Setting setting, bool writeIfUnreadable)
    {
        var ours = Sources.Where(source => setting.Original(source) != 0).ToArray();
        if (ours.Length == 0) return;

        var current = setting.Read();
        if (current is null && !writeIfUnreadable) throw new LidddddException(setting.Unreadable);

        LidddddException? writeError = null;
        foreach (var source in ours.Where(source => current is null || current(source) == 0))
        {
            try
            {
                LidddddException.Wrap(setting.WriteFailed, () => setting.Write(source, setting.Original(source)));
            }
            catch (LidddddException e)
            {
                writeError ??= e;
            }
        }

        // A write that reports failure can still have changed the setting, so only the read back counts.
        var result = setting.Read() ?? throw writeError ?? new LidddddException(setting.Unreadable);
        if (ours.Any(source => result(source) == 0))
            throw writeError ?? new LidddddException(setting.Unconfirmed);
    }

    private static Setting[] All(IPowerControl power, OriginalSettings original)
    {
        var plan = original.PowerPlan;
        return
        [
            new Setting(
                source => (uint)original.Lid.For(source),
                () => power.ReadLidSetting(plan) is { } lid ? source => (uint)lid.For(source) : null,
                (source, value) => power.WriteLidAction(plan, source, (LidAction)value),
                LidddddError.LidSettingUnreadable,
                LidddddError.LidSettingWriteFailed,
                LidddddError.LidSettingUnconfirmed),
            new Setting(
                original.Sleep.For,
                () => power.ReadSleepTimeout(plan) is { } sleep ? sleep.For : null,
                (source, value) => power.WriteSleepTimeout(plan, source, value),
                LidddddError.SleepTimeoutUnreadable,
                LidddddError.SleepTimeoutWriteFailed,
                LidddddError.SleepTimeoutUnconfirmed),
        ];
    }
}
