using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Host;

namespace Imperium.Host.Tests;

public class SaveGameTests
{
    private static readonly ControllerId P1 = new(1);

    private static SimHost Played(int days)
    {
        var host = new SimHost(new NewWorldOptions(42, 4, ImmutableArray.Create(P1)));
        host.Submit(new SetTaxRate(P1, new CountryId(1), 2200));
        host.Advance(10);
        host.Submit(new SetPublicSpending(P1, new CountryId(1), 400));
        host.SubmitSystem(new RevokeControl(new ControllerId(2), new CountryId(2)));
        host.SubmitSystem(new GrantControl(P1, new CountryId(2), Permission.Sovereign));
        host.Advance(days);
        return host;
    }

    [Fact]
    public void SaveThenLoadRestoresTheExactStateAndContinuesIdentically()
    {
        SimHost original = Played(70);
        SimHost loaded = SaveGame.Load(SaveGame.Save(original));
        Assert.Equal(original.Tick, loaded.Tick);
        Assert.Equal(original.Server.World.StateHash, loaded.Server.World.StateHash);
        Assert.Equal(original.Server.Grants.ToArray(), loaded.Server.Grants.ToArray());

        original.Submit(new SetTaxRate(P1, new CountryId(2), 3000));
        loaded.Submit(new SetTaxRate(P1, new CountryId(2), 3000));
        original.Advance(180);
        loaded.Advance(180);
        Assert.Equal(original.Server.World.StateHash, loaded.Server.World.StateHash);
    }

    [Fact]
    public void CommandsQueuedAtSaveTimeSurviveTheRoundTrip()
    {
        SimHost original = Played(5);
        original.Submit(new SetTaxRate(P1, new CountryId(1), 3333));
        Assert.Single(original.PendingCommands);
        SimHost loaded = SaveGame.Load(SaveGame.Save(original));
        Assert.Single(loaded.PendingCommands);
        original.Advance(3);
        loaded.Advance(3);
        Assert.Equal(3333, loaded.Server.World.Countries[0].TaxBasisPoints);
        Assert.Equal(original.Server.World.StateHash, loaded.Server.World.StateHash);
    }

    [Fact]
    public void SavingTwiceGivesTheSameText()
    {
        SimHost host = Played(30);
        Assert.Equal(SaveGame.Save(host), SaveGame.Save(SaveGame.Load(SaveGame.Save(host))));
    }

    [Theory]
    [InlineData("not a save")]
    [InlineData("IMPERIUM-SAVE 2\nworld a b c 1 0000000000000000\n")]
    public void ForeignOrNewerFormatsAreRefusedByName(string text)
    {
        SaveException error = Assert.Throws<SaveException>(() => SaveGame.Load(text));
        Assert.NotEmpty(error.Message);
    }

    [Fact]
    public void TruncatedSaveIsRefused()
    {
        string save = SaveGame.Save(Played(20));
        string truncated = save[..(save.Length - 12)];
        Assert.Contains("truncated", Assert.Throws<SaveException>(() => SaveGame.Load(truncated)).Message);
    }

    [Fact]
    public void TamperedStateHashIsRefused()
    {
        string save = SaveGame.Save(Played(20));
        string hash = Played(20).Server.World.StateHash.ToString("x16");
        string tampered = save.Replace("hash " + hash, "hash 0000000000000001");
        Assert.Contains("corrupted", Assert.Throws<SaveException>(() => SaveGame.Load(tampered)).Message);
    }

    [Fact]
    public void TamperedCommandChangesTheOutcomeAndIsRefused()
    {
        string save = SaveGame.Save(Played(20));
        string tampered = save.Replace("tax 1 1 2200", "tax 1 1 2300");
        Assert.NotEqual(save, tampered);
        Assert.Throws<SaveException>(() => SaveGame.Load(tampered));
    }

    [Fact]
    public void ContentFromAnotherRulesetIsRefused()
    {
        string save = SaveGame.Save(Played(5));
        string other = save.Replace("historical.mvp", "other.ruleset");
        Assert.Throws<SaveException>(() => SaveGame.Load(other));
        string manifest = Played(5).Server.World.Identity.ManifestHash.ToString("x16");
        Assert.Contains("different game content", Assert.Throws<SaveException>(() => SaveGame.Load(save.Replace(manifest, "0000000000000002"))).Message);
    }

    [Fact]
    public void GarbageCommandLinesAreRefusedAsUnreadable()
    {
        string save = SaveGame.Save(Played(5));
        string broken = save.Replace("end\n", "command x y z\nend\n");
        Assert.Contains("unreadable", Assert.Throws<SaveException>(() => SaveGame.Load(broken)).Message);
    }
}
