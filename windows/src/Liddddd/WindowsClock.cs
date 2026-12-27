using Liddddd.Core;

namespace Liddddd;

internal sealed class WindowsClock : IClock
{
    // Includes the time the PC was asleep.
    public double TickSeconds => Environment.TickCount64 / 1000.0;

    public DateTimeOffset Now => DateTimeOffset.Now;
}
