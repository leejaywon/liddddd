using System.Runtime.InteropServices;
using Liddddd.Core;

namespace Liddddd;

/// <summary>
/// Reads the firmware's thermal zones through performance counters, which need no administrator
/// rights. Many desktops have no zones.
/// </summary>
internal sealed unsafe class ThermalCounters(
    string temperaturePath = @"\Thermal Zone Information(*)\High Precision Temperature",
    string limitPath = @"\Thermal Zone Information(*)\% Passive Limit")
{
    private static readonly TimeSpan OpenRetryDelay = TimeSpan.FromMinutes(10);

    private nint query;
    private nint temperature;
    private nint limit;
    private long nextOpenAttempt;
    private Task? preparation;

    /// <summary>Does the first read in the background. It takes about a second, all later ones almost none.</summary>
    public void Prepare() => preparation = Task.Run(ReadNow);

    public ThermalReading Read()
    {
        preparation?.Wait();
        preparation = null;
        return ReadNow();
    }

    private ThermalReading ReadNow()
    {
        // Fails without instances too, which is a normal answer here.
        if (!EnsureOpen() || Native.PdhCollectQueryData(query) != 0) return ThermalReading.Unavailable;
        return ThermalReading.FromZones(Values(temperature), Values(limit));
    }

    private bool EnsureOpen()
    {
        if (query != 0) return true;
        if (Environment.TickCount64 < nextOpenAttempt) return false;
        nextOpenAttempt = Environment.TickCount64 + (long)OpenRetryDelay.TotalMilliseconds;

        nint opened;
        if (Native.PdhOpenQueryW(null, 0, &opened) != 0) return false;
        temperature = AddCounter(opened, temperaturePath);
        limit = AddCounter(opened, limitPath);
        if (temperature == 0 && limit == 0)
        {
            _ = Native.PdhCloseQuery(opened);
            return false;
        }
        query = opened;
        return true;
    }

    private static nint AddCounter(nint query, string path)
    {
        nint counter;
        return Native.PdhAddEnglishCounterW(query, path, 0, &counter) == 0 ? counter : 0;
    }

    private static List<double> Values(nint counter)
    {
        const uint format = Native.PDH_FMT_DOUBLE | Native.PDH_FMT_NOSCALE | Native.PDH_FMT_NOCAP100;
        var values = new List<double>();
        if (counter == 0) return values;

        uint size = 0, count = 0;
        // Fails on purpose, to learn the size. The names follow the items in the same buffer.
        _ = Native.PdhGetFormattedCounterArrayW(counter, format, &size, &count, null);
        if (size == 0) return values;
        var items = (Native.PDH_FMT_COUNTERVALUE_ITEM_W*)NativeMemory.Alloc(size);
        try
        {
            if (Native.PdhGetFormattedCounterArrayW(counter, format, &size, &count, items) != 0) return values;
            for (var i = 0; i < count; i++)
            {
                // 0 and 1 mean valid data and new data.
                if (items[i].CStatus <= 1) values.Add(items[i].DoubleValue);
            }
        }
        finally
        {
            NativeMemory.Free(items);
        }
        return values;
    }
}
