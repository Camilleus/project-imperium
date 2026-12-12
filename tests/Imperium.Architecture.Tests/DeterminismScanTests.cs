using System.Collections.Generic;
using System.Linq;
using System.IO;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace Imperium.Architecture.Tests;

public class DeterminismScanTests
{
    public static TheoryData<string, string> FloatingPointSnippets => new()
    {
        { "double keyword local", "class C { long M() { double d = 1; return (long)d; } }" },
        { "float keyword field", "class C { float f; }" },
        { "var inferred from literal", "class C { long M() { var v = 2.5; return (long)v; } }" },
        { "float literal", "class C { long M() => (long)(3 * 1.5f); }" },
        { "double literal in expression", "class C { long M(long x) => (long)(x * 1.0); }" },
        { "Half local", "class C { void M() { System.Half h = default; } }" },
        { "double parameter", "class C { void M(double d) { } }" },
        { "double return type", "class C { double M() => 0; }" },
        { "implicit long to double argument", "class C { long M(long x) => (long)System.Math.Sqrt(x); }" },
        { "double in generic argument", "class C { object M() => new System.Collections.Generic.List<double>(); }" },
        { "decimal-to-double cast", "class C { double M(decimal d) => (double)d; }" },
    };

    [Theory]
    [MemberData(nameof(FloatingPointSnippets))]
    public void FloatingPointScanner_DetectsViolation(string description, string source)
    {
        Compilation compilation = RoslynHarness.Compile(source);
        Assert.Empty(RoslynHarness.CompilerErrors(compilation));
        Assert.True(DeterminismScanner.FloatingPointUses(compilation).Count > 0, description);
    }

    public static TheoryData<string, string> CleanSnippets => new()
    {
        { "integer arithmetic", "class C { long M(long a, long b) => a * b / 3 + System.Math.Abs(a); }" },
        { "decimal arithmetic", "class C { decimal M(decimal a) => a * 1.5m; }" },
        { "Int128", "class C { System.Int128 M(long a) => (System.Int128)a * a; }" },
        { "string formatting", "class C { string M(long a) => $\"{a:D3}\"; }" },
    };

    [Theory]
    [MemberData(nameof(CleanSnippets))]
    public void FloatingPointScanner_AcceptsDeterministicCode(string description, string source)
    {
        Compilation compilation = RoslynHarness.Compile(source);
        Assert.Empty(RoslynHarness.CompilerErrors(compilation));
        Assert.True(DeterminismScanner.FloatingPointUses(compilation).Count == 0, description);
    }

    [Fact]
    public void UnorderedIterationScanner_DetectsDictionaryAndHashSetLoops()
    {
        const string source = """
            using System.Collections.Generic;
            class C
            {
                int M(Dictionary<int, int> d, HashSet<int> h, IDictionary<int, int> i)
                {
                    int s = 0;
                    foreach (var kv in d) s += kv.Key;
                    foreach (var x in h) s += x;
                    foreach (var kv in i) s += kv.Key;
                    foreach (var k in d.Keys) s += k;
                    return s;
                }
            }
            """;
        Assert.Equal(4, DeterminismScanner.UnorderedIterations(RoslynHarness.Compile(source)).Count);
    }

    [Fact]
    public void UnorderedIterationScanner_AcceptsOrderedCollections()
    {
        const string source = """
            using System.Collections.Generic;
            class C
            {
                int M(List<int> l, int[] a, SortedDictionary<int, int> s)
                {
                    int sum = 0;
                    foreach (var x in l) sum += x;
                    foreach (var x in a) sum += x;
                    foreach (var kv in s) sum += kv.Key;
                    return sum;
                }
            }
            """;
        Assert.Empty(DeterminismScanner.UnorderedIterations(RoslynHarness.Compile(source)));
    }

    public static TheoryData<string> SimulationProjects()
    {
        var data = new TheoryData<string>();
        foreach (string dir in Directory.EnumerateDirectories(RoslynHarness.SrcDir, "Imperium.*").OrderBy(d => d, System.StringComparer.Ordinal))
        {
            data.Add(Path.GetFileName(dir));
        }
        return data;
    }

    private static Compilation CompileProject(string project)
    {
        var references = new List<MetadataReference>();
        foreach (string dependency in RoslynHarness.TransitiveProjectReferences(project))
        {
            references.Add(MetadataReference.CreateFromFile(System.Reflection.Assembly.Load(dependency).Location));
        }
        return RoslynHarness.Compile(RoslynHarness.ParseProject(Path.Combine(RoslynHarness.SrcDir, project)), references, project);
    }

    [Theory]
    [MemberData(nameof(SimulationProjects))]
    public void SourceProjects_ContainNoFloatingPoint(string project)
    {
        Compilation compilation = CompileProject(project);
        Assert.Empty(RoslynHarness.CompilerErrors(compilation));
        Assert.Empty(DeterminismScanner.FloatingPointUses(compilation));
    }

    [Theory]
    [MemberData(nameof(SimulationProjects))]
    public void SourceProjects_DoNotIterateUnorderedCollections(string project)
    {
        Assert.Empty(DeterminismScanner.UnorderedIterations(CompileProject(project)));
    }

    [Theory]
    [MemberData(nameof(SimulationProjects))]
    public async System.Threading.Tasks.Task SourceProjects_HaveNoBannedApiViolations(string project)
    {
        var diagnostics = await RoslynHarness.RunBannedApiAnalyzerAsync(CompileProject(project), RoslynHarness.BanListsOf(project));
        Assert.Empty(diagnostics);
    }
}
