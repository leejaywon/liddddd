using System.Text.Json;
using System.Text.Json.Serialization;

namespace Liddddd.Core;

/// <summary>Keeps the session record and the last stop as two small JSON files in one directory.</summary>
public sealed class JsonSessionStore(string directory) : ISessionStore
{
    public const string SessionFileName = "active-session.json";
    public const string LastStopFileName = "last-stop.json";

    private readonly string sessionPath = Path.Combine(directory, SessionFileName);
    private readonly string lastStopPath = Path.Combine(directory, LastStopFileName);

    public SessionLoad Load()
    {
        if (SmallFile.Read(sessionPath) is not { } data) return new SessionLoad.Missing();
        try
        {
            return JsonSerializer.Deserialize(data, StoreJson.Default.SessionRecord) is { } record
                && SessionPolicy.IsValidRecord(record)
                ? new SessionLoad.Stored(record) : new SessionLoad.Corrupt();
        }
        catch (JsonException)
        {
            return new SessionLoad.Corrupt();
        }
    }

    public void Save(SessionRecord record) =>
        SmallFile.Write(sessionPath, JsonSerializer.SerializeToUtf8Bytes(record, StoreJson.Default.SessionRecord));

    public void Clear() => SmallFile.Delete(sessionPath);

    public StopEvent? LoadLastStop()
    {
        if (SmallFile.Read(lastStopPath) is not { } data) return null;
        try
        {
            var stop = JsonSerializer.Deserialize(data, StoreJson.Default.StopEvent);
            return stop is not null && Enum.IsDefined(stop.Reason) ? stop : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public void SaveLastStop(StopEvent stop) =>
        SmallFile.Write(lastStopPath, JsonSerializer.SerializeToUtf8Bytes(stop, StoreJson.Default.StopEvent));

    public void ClearLastStop() => SmallFile.Delete(lastStopPath);
}

[JsonSourceGenerationOptions(
    PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase,
    UseStringEnumConverter = true,
    RespectNullableAnnotations = true,
    RespectRequiredConstructorParameters = true)]
[JsonSerializable(typeof(SessionRecord))]
[JsonSerializable(typeof(StopEvent))]
internal sealed partial class StoreJson : JsonSerializerContext;
