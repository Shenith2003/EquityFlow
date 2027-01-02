using System.Text;

namespace EquityFlow.Tests;

public sealed class MarketFeedSettingsTests : IDisposable
{
    const string Url = "https://prices.example.invalid/snapshot";
    const string Token = "fixture-only-bearer-key";
    readonly DirectoryInfo root = Directory.CreateTempSubdirectory("EquityFlow-PriceSettings-");
    Store Open() => new(Path.Combine(root.FullName, "test.db"));
    string PriceFile => Path.Combine(root.FullName, "synthetic.csv");
    public void Dispose() => root.Delete(true);

    [Fact]
    public void ExistingCseUsersOptInToHistoryOnEachDevice()
    {
        using var store=Open();
        store.SetSecret("MarketFeedV2","""{"Url":"","Token":"","FilePath":"","Seconds":60,"Preview":true,"Cse":true}""");
        var old=MarketFeedSettings.Read(store,"Off");
        Assert.True(old.Cse);
        Assert.False(old.AutoHistory);
        var automatic=old with {AutoHistory=true};
        automatic.Save(store);
        Assert.Equal(automatic,MarketFeedSettings.Read(store,"Off"));
        Assert.Empty(store.Load().Settings);
        Assert.Throws<ArgumentException>(()=>new MarketFeedSettings(Url,Seconds:60,AutoHistory:true).Save(store));
        new MarketFeedSettings().Save(store);
        Assert.False(MarketFeedSettings.Read(store,"Off").AutoHistory);
    }

    [Fact]
    public void CseIsDeviceOnlyAndCannotCarryCredentialsOrWriteSnapshots()
    {
        using var store = Open();
        store.SetSecret("MarketFeedV2", """{"Url":"","Token":"","FilePath":"","Seconds":0,"Preview":true}""");
        Assert.False(MarketFeedSettings.Read(store, "Off").Enabled);
        new MarketFeedSettings(Url,Token,Seconds:15).Save(store);
        var cse = new MarketFeedSettings(Seconds:60, Cse:true);
        cse.Save(store);
        Assert.True(cse.Enabled);
        Assert.Empty(store.Load().Settings);
        Assert.DoesNotContain(Token,store.GetSecret("MarketFeedV2"));
        foreach (var invalid in new[] { cse with { Url=Url }, cse with { FilePath=PriceFile },
            cse with { Token=Token }, cse with { Seconds=5 }, cse with { Seconds=300, Preview=false } })
            Assert.Throws<ArgumentException>(() => invalid.Save(store));
        Assert.Equal(cse,MarketFeedSettings.Read(store,"Off"));
        new MarketFeedSettings().Save(store);
        Assert.False(MarketFeedSettings.Read(store,"Off").Enabled);
    }

    [Fact]
    public void DeviceOnlySettingsRoundTripThroughOneProtectedFile()
    {
        var settings = new MarketFeedSettings(Url, Token, Seconds: 15);
        using (var store = Open())
        {
            Assert.Equal(new MarketFeedSettings(), MarketFeedSettings.Read(store, "30"));
            settings.Save(store);
            Assert.Empty(store.Load().Settings);
            var file = Assert.Single(root.GetFiles("*.secret.*"));
            string bytes = Encoding.UTF8.GetString(File.ReadAllBytes(file.FullName));
            Assert.DoesNotContain(Token, bytes);
            Assert.DoesNotContain(Url, bytes);
            Assert.DoesNotContain(Token, settings.ToString());
            Assert.DoesNotContain(Url, settings.ToString());
        }
        using var reopened = Open();
        Assert.Equal(settings, MarketFeedSettings.Read(reopened, "240"));
        Assert.True(settings.Enabled);
    }

    [Fact]
    public void LegacyReadUsesOnlyOldMinuteChoicesAndSaveRemovesOldCredentials()
    {
        using var store = Open();
        store.SetSecret("Feed", Url);
        store.SetSecret("FeedToken", Token);
        foreach (var (minutes, seconds) in new[] { ("5", 300), ("15", 900), ("30", 1800), ("60", 3600),
            ("240", 14400), ("Off", 0), ("1", 0), ("-5", 0), ("9999999999999", 0) })
            Assert.Equal(new MarketFeedSettings(Url, Token, Seconds: seconds, Preview: false),
                MarketFeedSettings.Read(store, minutes));
        Assert.Empty(store.GetSecret("MarketFeedV2"));
        var upgraded = MarketFeedSettings.Read(store, "5") with { Seconds = 5, Preview = true };
        upgraded.Save(store);
        Assert.Empty(store.GetSecret("Feed"));
        Assert.Empty(store.GetSecret("FeedToken"));
        Assert.Equal(upgraded, MarketFeedSettings.Read(store, "240"));
    }

    [Fact]
    public void TokenCannotFollowTheSourceToADifferentAddressOrFile()
    {
        using var store = Open();
        var first = new MarketFeedSettings(Url, Token, Seconds: 30);
        first.Save(store);
        foreach (var change in new[]
        {
            first with { Url = "https://other.example.invalid/snapshot" },
            first with { Url = Url + "/other" },
            first with { Url = Url + "?new=1" },
            first with { Url = "", FilePath = PriceFile },
            first with { Url = "" },
            first with { FilePath = PriceFile, Token = "" },
            first with { Url = "http://prices.example.invalid/", Token = "" },
            first with { Url = "https://test@prices.example.invalid/", Token = "" },
            first with { Token = "bad\nvalue" }
        })
        {
            Assert.Throws<ArgumentException>(() => change.Save(store));
            Assert.Equal(first, MarketFeedSettings.Read(store, "Off"));
        }
        var other = first with { Url = Url + "/other", Token = "different-fixture" };
        other.Save(store);
        Assert.Equal(other, MarketFeedSettings.Read(store, "Off"));
        var file = new MarketFeedSettings(FilePath: PriceFile, Seconds: 5);
        file.Save(store);
        Assert.Equal(file, MarketFeedSettings.Read(store, "Off"));
        Assert.DoesNotContain(PriceFile, file.ToString());
        Assert.DoesNotContain(Token, store.GetSecret("MarketFeedV2"));
    }

    [Fact]
    public void DisconnectionPreventsFallbackAndCanResetCorruptedConfiguration()
    {
        using var store = Open();
        store.SetSecret("Feed", Url);
        store.SetSecret("FeedToken", Token);
        store.SetSecret("MarketFeedV2", "damaged " + Token);
        var failure = Assert.Throws<InvalidDataException>(() => MarketFeedSettings.Read(store, "5"));
        Assert.DoesNotContain(Token, failure.ToString());
        new MarketFeedSettings().Save(store);
        Assert.Empty(store.GetSecret("Feed"));
        Assert.Empty(store.GetSecret("FeedToken"));
        // Simulate old files left behind by an interrupted cleanup.
        store.SetSecret("Feed", Url);
        store.SetSecret("FeedToken", Token);
        Assert.False(MarketFeedSettings.Read(store, "5").Enabled);
        Assert.DoesNotContain(Token, store.GetSecret("MarketFeedV2"));
    }

    [Fact]
    public void FrequentPollsRequireSessionOnlyModeAndUnsupportedIntervalsAreRejected()
    {
        using var store = Open();
        foreach (int seconds in new[] { 0, 5, 15, 30, 60, 300, 900, 1800, 3600, 14400 })
        {
            var preview = new MarketFeedSettings("http://127.0.0.1:1234/fixture", Seconds: seconds);
            preview.Save(store);
            Assert.Equal(preview, MarketFeedSettings.Read(store, "Off"));
            var persisted = preview with { Preview = false };
            if (seconds is > 0 and < 300)
            {
                Assert.Throws<ArgumentException>(() => persisted.Save(store));
                Assert.Equal(preview, MarketFeedSettings.Read(store, "Off"));
            }
            else
            {
                persisted.Save(store);
                Assert.Equal(persisted, MarketFeedSettings.Read(store, "Off"));
            }
        }
        foreach (int seconds in new[] { -1, 1, 10, 120, 600, 7200, int.MaxValue })
            Assert.Throws<ArgumentException>(() => new MarketFeedSettings(Url, Seconds: seconds).Save(store));
    }
}
