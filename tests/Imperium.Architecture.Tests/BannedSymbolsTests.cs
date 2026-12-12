using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Imperium.Architecture.Tests;

/// <summary>
/// Three ban lists with different scopes. Global (every src project): non-determinism that can never be right. Simulation
/// (Core and the probe): threads, host/environment and per-process hashing. Io (Core only): file, console, process and network I/O.
/// </summary>
public class BannedSymbolsTests
{
    private static IEnumerable<(string File, string Id, string Message)> Entries() =>
        RoslynHarness.AllBanLists.SelectMany(file => File.ReadAllLines(file)
            .Select(l => l.Trim())
            .Where(l => l.Length > 0 && !l.StartsWith("//", StringComparison.Ordinal))
            .Select(l =>
            {
                int i = l.IndexOf(';');
                return (Path.GetFileName(file), l[..i], l[(i + 1)..]);
            }));

    public static TheoryData<string> AllEntryIds()
    {
        var data = new TheoryData<string>();
        foreach ((string file, string id, _) in Entries()) data.Add($"{file}|{id}");
        return data;
    }

    [Fact]
    public void Files_HaveEntriesWithMessages_AndNoDuplicatesAcrossLists()
    {
        List<(string File, string Id, string Message)> entries = Entries().ToList();
        Assert.All(RoslynHarness.AllBanLists, f => Assert.Contains(entries, e => e.File == Path.GetFileName(f)));
        Assert.All(entries, e => Assert.False(string.IsNullOrWhiteSpace(e.Message), e.Id));
        Assert.Equal(entries.Count, entries.Select(e => e.Id).Distinct().Count());
    }

    [Theory]
    [MemberData(nameof(AllEntryIds))]
    public void EveryEntry_ResolvesToARealSymbol(string fileAndId)
    {
        string id = fileAndId[(fileAndId.IndexOf('|') + 1)..];
        Compilation compilation = RoslynHarness.Compile("class C {}");
        ISymbol? symbol = DocumentationCommentId.GetFirstSymbolForDeclarationId(id, compilation);
        Assert.True(symbol is not null, $"'{id}' does not resolve to any symbol (wrong signature?)");
    }

    private static string[] Scope(string name) => name switch
    {
        "global" => new[] { RoslynHarness.BannedSymbolsPath },
        "simulation" => new[] { RoslynHarness.BannedSymbolsPath, RoslynHarness.SimulationBansPath },
        "core" => RoslynHarness.AllBanLists,
        _ => throw new ArgumentOutOfRangeException(nameof(name)),
    };

    private static async Task<bool> IsReported(string source, string scope, string? idPrefix = null)
    {
        Compilation compilation = RoslynHarness.Compile(source);
        Assert.Empty(RoslynHarness.CompilerErrors(compilation));
        var diagnostics = await RoslynHarness.RunBannedApiAnalyzerAsync(compilation, Scope(scope));
        return diagnostics.Any(d => d.Id == "RS0030" && (idPrefix is null || d.GetMessage().Contains(idPrefix, StringComparison.OrdinalIgnoreCase)));
    }

    // scope = the narrowest list that must catch the snippet; `symbol` must appear in the diagnostic message.
    public static TheoryData<string, string, string, string> Violations => new()
    {
        { "global", "Random", "System.Random usage", "class C { object M() => new System.Random(); }" },
        { "global", "Random", "Random.Shared", "class C { int M() => System.Random.Shared.Next(); }" },
        { "global", "double", "typeof(System.Double)", "class C { object M() => typeof(System.Double); }" },
        { "global", "float", "List<System.Single>", "class C { object M() => new System.Collections.Generic.List<System.Single>(); }" },
        { "global", "Half", "System.Half.Parse", "class C { object M() => System.Half.Parse(\"1\"); }" },
        { "global", "Half", "new System.Half()", "class C { object M() => new System.Half(); }" },
        { "global", "double", "System.Double.Parse", "class C { object M() => System.Double.Parse(\"1\"); }" },
        { "global", "float", "System.Single.MaxValue", "class C { object M() => System.Single.MaxValue; }" },
        { "global", "DateTime.Now", "DateTime.Now", "class C { object M() => System.DateTime.Now; }" },
        { "global", "DateTime.UtcNow", "DateTime.UtcNow", "class C { object M() => System.DateTime.UtcNow; }" },
        { "global", "DateTime.Today", "DateTime.Today", "class C { object M() => System.DateTime.Today; }" },
        { "global", "DateTimeOffset.Now", "DateTimeOffset.Now", "class C { object M() => System.DateTimeOffset.Now; }" },
        { "global", "DateTimeOffset.UtcNow", "DateTimeOffset.UtcNow", "class C { object M() => System.DateTimeOffset.UtcNow; }" },
        { "global", "Guid.NewGuid", "Guid.NewGuid", "class C { object M() => System.Guid.NewGuid(); }" },
        { "global", "TickCount", "Environment.TickCount", "class C { int M() => System.Environment.TickCount; }" },
        { "global", "TickCount64", "Environment.TickCount64", "class C { long M() => System.Environment.TickCount64; }" },
        { "global", "Math.Sqrt", "Math.Sqrt(long) via implicit conversion", "class C { object M(long x) => System.Math.Sqrt(x); }" },
        { "global", "Math.Pow", "Math.Pow", "class C { object M(long x) => System.Math.Pow(x, 2); }" },
        { "global", "Math.Atan2", "Math.Atan2", "class C { object M(long x) => System.Math.Atan2(x, 2); }" },
        { "global", "Math.Log", "Math.Log(x, base)", "class C { object M(long x) => System.Math.Log(x, 2); }" },
        { "global", "Math.Round", "Math.Round(double)", "class C { object M(long x) => System.Math.Round(x * 1.0); }" },
        { "global", "Math.Round", "Math.Round(double, digits)", "class C { object M(long x) => System.Math.Round(x * 1.0, 2); }" },
        { "global", "Math.Exp", "Math.Exp", "class C { object M(long x) => System.Math.Exp(x); }" },
        { "global", "Math.Floor", "Math.Floor(double)", "class C { object M(long x) => System.Math.Floor(x * 1.0); }" },
        { "global", "Math.Ceiling", "Math.Ceiling(double)", "class C { object M(long x) => System.Math.Ceiling(x * 1.0); }" },
        { "global", "MathF", "MathF.Sin", "class C { object M() => System.MathF.Sin(1); }" },
        { "global", "GetHashCode", "string.GetHashCode (per-process randomized)", "class C { int M() => \"a\".GetHashCode(); }" },
        { "global", "RandomNumberGenerator", "RandomNumberGenerator", "class C { object M() => System.Security.Cryptography.RandomNumberGenerator.GetInt32(5); }" },

        { "simulation", "Stopwatch", "Stopwatch.GetTimestamp", "class C { long M() => System.Diagnostics.Stopwatch.GetTimestamp(); }" },
        { "simulation", "Stopwatch", "new Stopwatch", "class C { object M() => new System.Diagnostics.Stopwatch(); }" },
        { "simulation", "Thread", "new Thread", "class C { object M() => new System.Threading.Thread(() => { }); }" },
        { "simulation", "Thread", "Thread.CurrentThread", "class C { int M() => System.Threading.Thread.CurrentThread.ManagedThreadId; }" },
        { "simulation", "ThreadPool", "ThreadPool.QueueUserWorkItem", "class C { bool M() => System.Threading.ThreadPool.QueueUserWorkItem(_ => { }); }" },
        { "simulation", "Parallel", "Parallel.For", "class C { object M() => System.Threading.Tasks.Parallel.For(0, 4, i => { }); }" },
        { "simulation", "Parallel", "Parallel.ForEach", "class C { object M(int[] a) => System.Threading.Tasks.Parallel.ForEach(a, i => { }); }" },
        { "simulation", "ParallelEnumerable", "AsParallel", "class C { object M(int[] a) => System.Linq.ParallelEnumerable.AsParallel(a); }" },
        { "simulation", "Task.Run", "Task.Run(Action)", "class C { object M() => System.Threading.Tasks.Task.Run(() => { }); }" },
        { "simulation", "Task.Run", "Task.Run(Func<int>)", "class C { object M() => System.Threading.Tasks.Task.Run(() => 1); }" },
        { "simulation", "Task.Run", "Task.Run(Func<Task>)", "class C { object M() => System.Threading.Tasks.Task.Run(() => System.Threading.Tasks.Task.CompletedTask); }" },
        { "simulation", "Task.Run", "Task.Run(Func<Task<int>>)", "class C { object M() => System.Threading.Tasks.Task.Run(() => System.Threading.Tasks.Task.FromResult(1)); }" },
        { "simulation", "Task.Run", "Task.Run(Action, CancellationToken)", "class C { object M() => System.Threading.Tasks.Task.Run(() => { }, default(System.Threading.CancellationToken)); }" },
        { "simulation", "Timer", "System.Threading.Timer", "class C { object M() => new System.Threading.Timer(_ => { }); }" },
        { "simulation", "ConcurrentDictionary", "ConcurrentDictionary", "class C { object M() => new System.Collections.Concurrent.ConcurrentDictionary<int, int>(); }" },
        { "simulation", "ConcurrentBag", "ConcurrentBag", "class C { object M() => new System.Collections.Concurrent.ConcurrentBag<int>(); }" },
        { "simulation", "HashCode", "HashCode.Combine", "class C { int M() => System.HashCode.Combine(1, 2); }" },
        { "simulation", "GetHashCode", "int.GetHashCode (the ban covers every override: GetHashCode() is not a stable contract, use StateHasher)", "class C { int M(int x) => x.GetHashCode(); }" },
        { "simulation", "GetHashCode", "object.GetHashCode (reference hash)", "class C { int M() => new object().GetHashCode(); }" },
        { "simulation", "GetHashCode", "RuntimeHelpers.GetHashCode", "class C { int M() => System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(new object()); }" },
        { "simulation", "ProcessorCount", "Environment.ProcessorCount", "class C { int M() => System.Environment.ProcessorCount; }" },
        { "simulation", "MachineName", "Environment.MachineName", "class C { string M() => System.Environment.MachineName; }" },
        { "simulation", "UserDomainName", "Environment.UserDomainName", "class C { string M() => System.Environment.UserDomainName; }" },
        { "simulation", "UserName", "Environment.UserName", "class C { string M() => System.Environment.UserName; }" },
        { "simulation", "OSVersion", "Environment.OSVersion", "class C { object M() => System.Environment.OSVersion; }" },
        { "simulation", "CurrentDirectory", "Environment.CurrentDirectory", "class C { string M() => System.Environment.CurrentDirectory; }" },
        { "simulation", "NewLine", "Environment.NewLine", "class C { string M() => System.Environment.NewLine; }" },
        { "simulation", "GetEnvironmentVariable", "Environment.GetEnvironmentVariable", "class C { string? M() => System.Environment.GetEnvironmentVariable(\"X\"); }" },
        { "simulation", "RuntimeInformation", "RuntimeInformation.OSDescription", "class C { string M() => System.Runtime.InteropServices.RuntimeInformation.OSDescription; }" },
        { "simulation", "CurrentCulture", "CultureInfo.CurrentCulture", "class C { object M() => System.Globalization.CultureInfo.CurrentCulture; }" },
        { "simulation", "CurrentUICulture", "CultureInfo.CurrentUICulture", "class C { object M() => System.Globalization.CultureInfo.CurrentUICulture; }" },

        { "core", "File", "File.ReadAllText", "class C { string M() => System.IO.File.ReadAllText(\"x\"); }" },
        { "core", "File", "File.Exists", "class C { bool M() => System.IO.File.Exists(\"x\"); }" },
        { "core", "Directory", "Directory.GetFiles", "class C { object M() => System.IO.Directory.GetFiles(\"x\"); }" },
        { "core", "FileStream", "new FileStream", "class C { object M() => new System.IO.FileStream(\"x\", System.IO.FileMode.Open); }" },
        { "core", "FileInfo", "new FileInfo", "class C { object M() => new System.IO.FileInfo(\"x\"); }" },
        { "core", "DirectoryInfo", "new DirectoryInfo", "class C { object M() => new System.IO.DirectoryInfo(\"x\"); }" },
        { "core", "Console", "Console.WriteLine", "class C { void M() => System.Console.WriteLine(\"x\"); }" },
        { "core", "Process", "Process.GetCurrentProcess", "class C { int M() => System.Diagnostics.Process.GetCurrentProcess().Id; }" },
        { "core", "HttpClient", "new HttpClient", "class C { object M() => new System.Net.Http.HttpClient(); }" },
        { "core", "Socket", "new Socket", "class C { object M() => new System.Net.Sockets.Socket(System.Net.Sockets.SocketType.Stream, System.Net.Sockets.ProtocolType.Tcp); }" },
    };

    [Theory]
    [MemberData(nameof(Violations))]
    public async Task Analyzer_ReportsTheSymbol_WhenItsScopeApplies(string scope, string symbol, string description, string source)
    {
        Assert.True(await IsReported(source, scope, symbol), $"'{description}' was not reported (scope {scope})");
    }

    [Theory]
    [MemberData(nameof(Violations))]
    public async Task Analyzer_DoesNotReportANarrowerScope(string scope, string symbol, string description, string source)
    {
        if (scope == "global") return;
        string narrower = scope == "core" ? "simulation" : "global";
        Assert.False(await IsReported(source, narrower, symbol), $"'{description}' must only be banned in scope '{scope}'");
    }

    public static TheoryData<string, string> Allowed => new()
    {
        { "integer math", "class C { long M(long a, long b) => System.Math.Abs(a) + System.Math.Max(a, b) + System.Math.Min(a, b); }" },
        { "decimal math", "class C { decimal M(decimal a) => System.Math.Floor(a) + System.Math.Round(a); }" },
        { "Int128/UInt128", "class C { System.Int128 M(long a) => (System.Int128)a * a; }" },
        { "Imperium Rng", "class C { ulong M() { var r = new Imperium.Core.Random.Rng(1); return r.NextUInt64(); } }" },
        { "BigInteger", "class C { System.Numerics.BigInteger M() => System.Numerics.BigInteger.One; }" },
        { "record struct equality (compiler-generated GetHashCode is not source)", "readonly record struct R(int A); class C { bool M(R a, R b) => a == b && a.Equals(b); }" },
        { "Task as a type (scheduler-owned tasks, ADR-0013)", "class C { System.Threading.Tasks.Task M() => System.Threading.Tasks.Task.CompletedTask; }" },
        { "invariant culture", "class C { string M(long x) => x.ToString(System.Globalization.CultureInfo.InvariantCulture); }" },
        { "explicit newline", "class C { string M() => \"a\\n\"; }" },
        { "ordered collections", "class C { object M() => new System.Collections.Generic.SortedDictionary<int, int>(); }" },
        { "interlocked", "class C { int M(ref int x) => System.Threading.Interlocked.Increment(ref x); }" },
    };

    [Theory]
    [MemberData(nameof(Allowed))]
    public async Task Analyzer_DoesNotReport_AllowedApi(string description, string source)
    {
        var rng = MetadataReference.CreateFromFile(typeof(Imperium.Core.Random.Rng).Assembly.Location);
        Compilation compilation = RoslynHarness.Compile(new[] { CSharpSyntaxTree.ParseText(source) }, new[] { rng });
        Assert.Empty(RoslynHarness.CompilerErrors(compilation));
        var diagnostics = await RoslynHarness.RunBannedApiAnalyzerAsync(compilation, RoslynHarness.AllBanLists);
        Assert.True(diagnostics.IsEmpty, $"'{description}' was unexpectedly reported: {string.Join("; ", diagnostics.Select(d => d.GetMessage()))}");
    }

    [Fact]
    public void EveryBannedSimulationEntry_IsCoveredByAViolationSnippet()
    {
        string[] coveredSymbols = Violations.Select(v => (string)v[1]).Distinct().ToArray();
        foreach ((string file, string id, _) in Entries().Where(e => e.File != "BannedSymbols.txt"))
        {
            string name = id.Split(':')[1].Split('(')[0].Split('`')[0];
            string simple = name.Split('.').Last();
            string owner = name.Contains('.') ? name.Split('.')[^2] : simple;
            bool covered = coveredSymbols.Any(sym => sym.Equals(simple, StringComparison.Ordinal) || sym.Equals($"{owner}.{simple}", StringComparison.Ordinal));
            Assert.True(covered, $"{file}: '{id}' has no violation snippet");
        }
    }
}
