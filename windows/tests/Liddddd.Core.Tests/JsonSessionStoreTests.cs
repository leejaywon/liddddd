using System.Text;

namespace Liddddd.Core.Tests;

public sealed class JsonSessionStoreTests : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("liddddd-tests-").FullName;
    private readonly string directory;
    private readonly string sessionFile;
    private readonly JsonSessionStore store;

    public JsonSessionStoreTests()
    {
        directory = Path.Combine(root, "state");
        sessionFile = Path.Combine(directory, JsonSessionStore.SessionFileName);
        store = new JsonSessionStore(directory);
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public void MissingDirectoryAndFilesAreMissing()
    {
        Assert.IsType<SessionLoad.Missing>(store.Load());
        Assert.Null(store.LoadLastStop());
        store.Clear();
        store.ClearLastStop();
        Assert.False(Directory.Exists(directory));
    }

    [Fact]
    public void RecordsRoundTripAndLeaveNoTemporaryFile()
    {
        SessionRecord[] records =
        [
            Fixture.Record(new(LidAction.Hibernate, LidAction.DoNothing)),
            Fixture.Record(start: 100.1) with { PendingStopReason = StopReason.BatteryFloor },
            new(5, 905, null, null, KeepDisplayOn: true),
        ];
        foreach (var record in records)
        {
            store.Save(record);
            Assert.Equal(record, Assert.IsType<SessionLoad.Stored>(store.Load()).Record);
        }
        Assert.Equal([sessionFile], Directory.GetFiles(directory));
        store.Clear();
        Assert.IsType<SessionLoad.Missing>(store.Load());
    }

    [Fact]
    public void LastStopRoundTrips()
    {
        var stop = new StopEvent(StopReason.BatteryFloor, new(2026, 1, 2, 3, 4, 5, TimeSpan.FromHours(9)), 30);
        store.SaveLastStop(stop);
        Assert.Equal(stop, store.LoadLastStop());
        store.ClearLastStop();
        Assert.Null(store.LoadLastStop());
    }

    [Fact]
    public void AStopWithoutABatteryFloorCanBeRead()
    {
        Directory.CreateDirectory(directory);
        var file = Path.Combine(directory, JsonSessionStore.LastStopFileName);
        File.WriteAllText(file, """{"reason":"BatteryFloor","stoppedAt":"2026-01-02T03:04:05Z"}""");
        Assert.Equal(StopReason.BatteryFloor, store.LoadLastStop()?.Reason);
        Assert.Null(store.LoadLastStop()?.BatteryFloor);

        File.WriteAllText(file, """{"reason":"Other","stoppedAt":"2026-01-02T03:04:05Z"}""");
        Assert.Null(store.LoadLastStop());
        File.WriteAllText(file, """{"reason":99,"stoppedAt":"2026-01-02T03:04:05Z"}""");
        Assert.Null(store.LoadLastStop());
    }

    [Fact]
    public void DamagedRecordsAreCorrupt()
    {
        store.Save(Fixture.Record());
        var valid = File.ReadAllText(sessionFile);
        string[] damaged =
        [
            "", "not JSON", "null", "{}", valid[..^5],
            valid.Replace("\"startTickSeconds\"", "\"start\""),
            valid.Replace("\"original\"", "\"lid\""),
            valid.Replace("\"balanced\"", "null"),
            valid.Replace("\"Sleep\"", "\"Nap\""),
            valid.Replace("\"Sleep\"", "7"),
            valid.Replace("\"Sleep\"", "\"DoNothing\""),
            valid.Replace("1000", "999"),
            valid.Replace("\"sleep\"", "\"idle\""),
            valid.Replace("600", "-1"),
            valid + new string(' ', 16 * 1024),
        ];
        Assert.All(damaged, content =>
        {
            Assert.NotEqual(valid, content);
            File.WriteAllText(sessionFile, content, new UTF8Encoding(false));
            Assert.IsType<SessionLoad.Corrupt>(store.Load());
        });
    }

    [Fact]
    public void AnInaccessibleFileIsAnErrorAndNotCorrupt()
    {
        // A directory in place of the file cannot be opened on any system.
        Directory.CreateDirectory(sessionFile);
        Assert.Equal(LidddddError.StoreInaccessible, Fixture.ErrorOf(() => store.Load()));
        Assert.Equal(LidddddError.StoreInaccessible, Fixture.ErrorOf(() => store.Save(Fixture.Record())));
        Assert.Equal(LidddddError.StoreInaccessible, Fixture.ErrorOf(store.Clear));
    }

    [Fact]
    public void ASessionSurvivesInTheFileForTheNextProcess()
    {
        var pc = new Fixture();
        var engine = new SessionEngine(pc.Power, store, pc.Clock, pc.Watchdog);
        Fixture.Start(engine);
        Assert.Equal(Fixture.Off, pc.Power.Setting);

        var next = new SessionEngine(pc.Power, new JsonSessionStore(directory), pc.Clock, pc.Watchdog);
        next.RecoverAtLaunch();
        Assert.Equal(Fixture.BothSleep, pc.Power.Setting);
        Assert.Equal(StopReason.AppClosed, next.GetStatus().LastStopReason);
        Assert.IsType<SessionLoad.Missing>(store.Load());
    }
}
