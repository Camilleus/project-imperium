using System;
using System.Collections.Immutable;
using System.Linq;
using Imperium.Api;
using Imperium.Host;

namespace Imperium.Host.Tests;

/// <summary>Independent acceptance checks for PR #18: a damaged save must fail with a <see cref="SaveException"/> and never with another exception type.</summary>
public class SaveGameAuditTests
{
    private static readonly ControllerId P1 = new(1);

    private static string ValidSave()
    {
        var host = new SimHost(new NewWorldOptions(7, 4, ImmutableArray.Create(P1)));
        host.Submit(new SetTaxRate(P1, new CountryId(1), 1800));
        host.Advance(40);
        host.Submit(new SetPublicSpending(P1, new CountryId(1), 300));
        host.Advance(5);
        host.Submit(new SetTaxRate(P1, new CountryId(1), 2100));
        return SaveGame.Save(host);
    }

    private static void AssertSafe(string text)
    {
        try
        {
            SimHost loaded = SaveGame.Load(text);
            Assert.NotNull(loaded);
        }
        catch (SaveException)
        {
        }
    }

    [Fact]
    public void EveryTruncationOfAValidSaveFailsSafely()
    {
        string save = ValidSave();
        for (int length = 0; length < save.Length; length += 7) AssertSafe(save[..length]);
    }

    [Fact]
    public void EveryTokenMutationOfAValidSaveFailsSafely()
    {
        string save = ValidSave();
        string[] lines = save.Split('\n');
        string[] replacements = { "-1", "0", "999999999999999999999", "x", "", "18446744073709551616", "1000000" };
        for (int line = 0; line < lines.Length; line++)
        {
            string[] tokens = lines[line].Split(' ');
            for (int token = 0; token < tokens.Length; token++)
            {
                foreach (string replacement in replacements)
                {
                    string[] mutatedTokens = (string[])tokens.Clone();
                    mutatedTokens[token] = replacement;
                    string[] mutated = (string[])lines.Clone();
                    mutated[line] = string.Join(' ', mutatedTokens);
                    AssertSafe(string.Join('\n', mutated));
                }
            }
        }
    }

    [Fact]
    public void DuplicatedAndReorderedCommandLinesFailSafely()
    {
        string[] lines = ValidSave().Split('\n');
        var duplicated = lines.ToList();
        duplicated.Insert(8, lines[7]);
        AssertSafe(string.Join('\n', duplicated));
        var reordered = lines.ToList();
        (reordered[7], reordered[8]) = (reordered[8], reordered[7]);
        AssertSafe(string.Join('\n', reordered));
    }

    [Fact]
    public void HostAdvanceInChunksEqualsAdvanceOneAtATime()
    {
        var a = new SimHost(new NewWorldOptions(11, 4, ImmutableArray.Create(P1)));
        var b = new SimHost(new NewWorldOptions(11, 4, ImmutableArray.Create(P1)));
        a.Submit(new SetPublicSpending(P1, new CountryId(1), 500));
        b.Submit(new SetPublicSpending(P1, new CountryId(1), 500));
        a.Advance(400);
        for (int i = 0; i < 400; i++) b.Advance(1);
        Assert.Equal(a.Server.World.StateHash, b.Server.World.StateHash);
        Assert.Equal(
            a.Server.World.Economy!.Countries.Select(c => (c.Population, c.Employed, c.TreasuryMilli, c.LastTick)).ToArray(),
            b.Server.World.Economy!.Countries.Select(c => (c.Population, c.Employed, c.TreasuryMilli, c.LastTick)).ToArray());
    }
}
