namespace Liddddd.Core.Tests;

public sealed class PreferencesTests : IDisposable
{
    private readonly string directory = Directory.CreateTempSubdirectory("liddddd-tests-").FullName;
    private readonly JsonPreferencesStore store;

    public PreferencesTests() => store = new JsonPreferencesStore(directory);

    public void Dispose() => Directory.Delete(directory, recursive: true);

    private Preferences LoadText(string text)
    {
        File.WriteAllText(Path.Combine(directory, JsonPreferencesStore.FileName), text);
        return store.Load();
    }

    [Fact]
    public void RoundTrip()
    {
        Assert.Equal(new Preferences(TimeSpan.FromHours(4), 20, false), store.Load());
        var chosen = new Preferences(TimeSpan.FromMinutes(30), 40, true);
        store.Save(chosen);
        Assert.Equal(chosen, store.Load());
    }

    [Fact]
    public void EachInvalidValueFallsBackAlone()
    {
        Assert.Equal(
            new Preferences(TimeSpan.FromHours(4), 30, true),
            LoadText("""{"durationMinutes":-2147483648,"batteryFloor":30,"keepDisplayOn":true}"""));
        Assert.Equal(
            new Preferences(TimeSpan.FromHours(1), 20, false),
            LoadText("""{"durationMinutes":60,"batteryFloor":35}"""));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("not JSON")]
    [InlineData("""{"durationMinutes":"60"}""")]
    [InlineData("""{"durationMinutes":99999999999}""")]
    public void ADamagedFileGivesTheDefaults(string text) => Assert.Equal(Preferences.Default, LoadText(text));

    [Fact]
    public void AnInaccessibleFileGivesTheDefaultsButDoesNotSave()
    {
        Directory.CreateDirectory(Path.Combine(directory, JsonPreferencesStore.FileName));
        Assert.Equal(Preferences.Default, store.Load());
        Assert.Equal(LidddddError.StoreInaccessible, Fixture.ErrorOf(() => store.Save(Preferences.Default)));
    }
}
