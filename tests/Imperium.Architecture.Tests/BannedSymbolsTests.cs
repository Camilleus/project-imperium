using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;

namespace Imperium.Architecture.Tests;

public class BannedSymbolsTests
{
    private static IEnumerable<(string Id, string Message)> Entries() =>
        File.ReadAllLines(RoslynHarness.BannedSymbolsPath)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith("//", System.StringComparison.Ordinal))
            .Select(l =>
            {
                int i = l.IndexOf(';');
                return (l[..i], l[(i + 1)..]);
            });

    public static TheoryData<string> AllEntryIds()
    {
        var data = new TheoryData<string>();
        foreach ((string id, _) in Entries()) data.Add(id);
        return data;
    }

    [Fact]
    public void File_HasEntriesWithMessages_AndNoDuplicates()
    {
        List<(string Id, string Message)> entries = Entries().ToList();
        Assert.NotEmpty(entries);
        Assert.All(entries, e => Assert.False(string.IsNullOrWhiteSpace(e.Message), e.Id));
        Assert.Equal(entries.Count, entries.Select(e => e.Id).Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(AllEntryIds))]
    public void EveryEntry_ResolvesToARealSymbol(string id)
    {
        Compilation compilation = RoslynHarness.Compile("class C {}");
        ISymbol? symbol = DocumentationCommentId.GetFirstSymbolForDeclarationId(id, compilation);
        Assert.True(symbol is not null, $"'{id}' does not resolve to any symbol (wrong signature?)");
    }

    public static TheoryData<string, string> Violations => new()
    {
        { "System.Random usage", "class C { object M() => new System.Random(); }" },
        { "Random.Shared", "class C { int M() => System.Random.Shared.Next(); }" },
        { "typeof(System.Double)", "class C { object M() => typeof(System.Double); }" },
        { "List<System.Single>", "class C { object M() => new System.Collections.Generic.List<System.Single>(); }" },
        { "System.Half.Parse", "class C { object M() => System.Half.Parse(\"1\"); }" },
        { "new System.Half()", "class C { object M() => new System.Half(); }" },
        { "System.Double.Parse", "class C { object M() => System.Double.Parse(\"1\"); }" },
        { "System.Single.MaxValue", "class C { object M() => System.Single.MaxValue; }" },
        { "DateTime.Now", "class C { object M() => System.DateTime.Now; }" },
        { "DateTime.UtcNow", "class C { object M() => System.DateTime.UtcNow; }" },
        { "DateTime.Today", "class C { object M() => System.DateTime.Today; }" },
        { "DateTimeOffset.Now", "class C { object M() => System.DateTimeOffset.Now; }" },
        { "DateTimeOffset.UtcNow", "class C { object M() => System.DateTimeOffset.UtcNow; }" },
        { "Guid.NewGuid", "class C { object M() => System.Guid.NewGuid(); }" },
        { "Environment.TickCount", "class C { int M() => System.Environment.TickCount; }" },
        { "Environment.TickCount64", "class C { long M() => System.Environment.TickCount64; }" },
        { "Math.Sqrt(long) via implicit conversion", "class C { object M(long x) => System.Math.Sqrt(x); }" },
        { "Math.Pow", "class C { object M(long x) => System.Math.Pow(x, 2); }" },
        { "Math.Atan2", "class C { object M(long x) => System.Math.Atan2(x, 2); }" },
        { "Math.Log(x, base)", "class C { object M(long x) => System.Math.Log(x, 2); }" },
        { "Math.Round(double)", "class C { object M(long x) => System.Math.Round(x * 1.0); }" },
        { "Math.Round(double, digits)", "class C { object M(long x) => System.Math.Round(x * 1.0, 2); }" },
        { "Math.Exp", "class C { object M(long x) => System.Math.Exp(x); }" },
        { "Math.Floor(double)", "class C { object M(long x) => System.Math.Floor(x * 1.0); }" },
        { "Math.Ceiling(double)", "class C { object M(long x) => System.Math.Ceiling(x * 1.0); }" },
        { "MathF.Sin", "class C { object M() => System.MathF.Sin(1); }" },
        { "string.GetHashCode (per-process randomized)", "class C { int M() => \"a\".GetHashCode(); }" },
        { "RandomNumberGenerator", "class C { object M() => System.Security.Cryptography.RandomNumberGenerator.GetInt32(5); }" },
    };

    [Theory]
    [MemberData(nameof(Violations))]
    public async Task Analyzer_ReportsRS0030_ForViolation(string description, string source)
    {
        Compilation compilation = RoslynHarness.Compile(source);
        Assert.Empty(RoslynHarness.CompilerErrors(compilation));
        var diagnostics = await RoslynHarness.RunBannedApiAnalyzerAsync(compilation, RoslynHarness.BannedSymbolsPath);
        Assert.True(diagnostics.Any(d => d.Id == "RS0030"), $"'{description}' was not reported by the banned API analyzer");
    }

    public static TheoryData<string, string> Allowed => new()
    {
        { "integer math", "class C { long M(long a, long b) => System.Math.Abs(a) + System.Math.Max(a, b) + System.Math.Min(a, b); }" },
        { "decimal math", "class C { decimal M(decimal a) => System.Math.Floor(a) + System.Math.Round(a); }" },
        { "Int128/UInt128", "class C { System.Int128 M(long a) => (System.Int128)a * a; }" },
        { "Imperium Rng", "class C { ulong M() { var r = new Imperium.Core.Random.Rng(1); return r.NextUInt64(); } }" },
        { "BigInteger", "class C { System.Numerics.BigInteger M() => System.Numerics.BigInteger.One; }" },
    };

    [Theory]
    [MemberData(nameof(Allowed))]
    public async Task Analyzer_DoesNotReport_AllowedApi(string description, string source)
    {
        var rng = Microsoft.CodeAnalysis.MetadataReference.CreateFromFile(typeof(Imperium.Core.Random.Rng).Assembly.Location);
        Compilation compilation = RoslynHarness.Compile(new[] { Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText(source) }, new[] { rng });
        Assert.Empty(RoslynHarness.CompilerErrors(compilation));
        var diagnostics = await RoslynHarness.RunBannedApiAnalyzerAsync(compilation, RoslynHarness.BannedSymbolsPath);
        Assert.True(diagnostics.IsEmpty, $"'{description}' was unexpectedly reported: {string.Join("; ", diagnostics.Select(d => d.GetMessage()))}");
    }
}
