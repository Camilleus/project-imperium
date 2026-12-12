using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace Imperium.Architecture.Tests;

/// <summary>Guards the build settings that make analyzers fail the build instead of warning. Applies to every project and props file in the repository.</summary>
public class BuildConfigurationTests
{
    private static bool IsBuildOutput(string path) =>
        path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") || path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}");

    private static IEnumerable<string> BuildFiles() =>
        Directory.EnumerateFiles(RoslynHarness.RepoRoot, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".csproj", StringComparison.Ordinal) || f.EndsWith(".props", StringComparison.Ordinal) || f.EndsWith(".targets", StringComparison.Ordinal)) && !IsBuildOutput(f))
            .OrderBy(f => f, StringComparer.Ordinal);

    public static TheoryData<string> BuildFileNames()
    {
        var data = new TheoryData<string>();
        foreach (string f in BuildFiles()) data.Add(Path.GetRelativePath(RoslynHarness.RepoRoot, f));
        return data;
    }

    private static readonly string[] MustBeEmpty = { "NoWarn", "WarningsNotAsErrors", "DisableWarnings" };

    private static readonly (string Name, string Required)[] MustEqual =
    {
        ("TreatWarningsAsErrors", "true"),
        ("Nullable", "enable"),
        ("Deterministic", "true"),
    };

    private static readonly string[] MustNotBeFalse = { "RunAnalyzers", "RunAnalyzersDuringBuild", "EnableNETAnalyzers" };

    internal static IReadOnlyList<string> Violations(XDocument doc)
    {
        var found = new List<string>();
        foreach (string name in MustBeEmpty)
        {
            found.AddRange(doc.Descendants(name).Where(e => e.Value.Trim().Length > 0).Select(e => $"{name}={e.Value.Trim()}"));
        }
        foreach ((string name, string required) in MustEqual)
        {
            found.AddRange(doc.Descendants(name).Where(e => !e.Value.Trim().Equals(required, StringComparison.OrdinalIgnoreCase)).Select(e => $"{name}={e.Value.Trim()}"));
        }
        foreach (string name in MustNotBeFalse)
        {
            found.AddRange(doc.Descendants(name).Where(e => e.Value.Trim().Equals("false", StringComparison.OrdinalIgnoreCase)).Select(e => $"{name}=false"));
        }
        found.AddRange(doc.Descendants("AllowUnsafeBlocks").Where(e => e.Value.Trim().Equals("true", StringComparison.OrdinalIgnoreCase)).Select(_ => "AllowUnsafeBlocks=true"));
        if (doc.Descendants("PackageReference").Any(e => (string?)e.Attribute("Include") == "Microsoft.CodeAnalysis.BannedApiAnalyzers" && e.Attribute("ExcludeAssets") is not null))
        {
            found.Add("BannedApiAnalyzers has ExcludeAssets");
        }
        return found;
    }

    [Theory]
    [MemberData(nameof(BuildFileNames))]
    public void BuildFile_DoesNotWeakenStrictBuildSettings(string relativePath)
    {
        XDocument doc = XDocument.Load(Path.Combine(RoslynHarness.RepoRoot, relativePath));
        Assert.Empty(Violations(doc));
    }

    [Theory]
    [InlineData("<Project><PropertyGroup><NoWarn>RS0030</NoWarn></PropertyGroup></Project>", "NoWarn=RS0030")]
    [InlineData("<Project><PropertyGroup><NoWarn></NoWarn><NoWarn>CS8618</NoWarn></PropertyGroup></Project>", "NoWarn=CS8618")]
    [InlineData("<Project><PropertyGroup><WarningsNotAsErrors>RS0030</WarningsNotAsErrors></PropertyGroup></Project>", "WarningsNotAsErrors=RS0030")]
    [InlineData("<Project><PropertyGroup><TreatWarningsAsErrors>false</TreatWarningsAsErrors></PropertyGroup></Project>", "TreatWarningsAsErrors=false")]
    [InlineData("<Project><PropertyGroup><TreatWarningsAsErrors></TreatWarningsAsErrors></PropertyGroup></Project>", "TreatWarningsAsErrors=")]
    [InlineData("<Project><PropertyGroup><Nullable>disable</Nullable></PropertyGroup></Project>", "Nullable=disable")]
    [InlineData("<Project><PropertyGroup><Nullable>annotations</Nullable></PropertyGroup></Project>", "Nullable=annotations")]
    [InlineData("<Project><PropertyGroup><Deterministic>false</Deterministic></PropertyGroup></Project>", "Deterministic=false")]
    [InlineData("<Project><PropertyGroup><AllowUnsafeBlocks>true</AllowUnsafeBlocks></PropertyGroup></Project>", "AllowUnsafeBlocks=true")]
    [InlineData("<Project><PropertyGroup><RunAnalyzers>false</RunAnalyzers></PropertyGroup></Project>", "RunAnalyzers=false")]
    [InlineData("<Project><PropertyGroup><EnableNETAnalyzers>false</EnableNETAnalyzers></PropertyGroup></Project>", "EnableNETAnalyzers=false")]
    [InlineData("<Project><ItemGroup><PackageReference Include=\"Microsoft.CodeAnalysis.BannedApiAnalyzers\" ExcludeAssets=\"all\" /></ItemGroup></Project>", "BannedApiAnalyzers has ExcludeAssets")]
    public void Checker_DetectsWeakening(string xml, string expected)
    {
        Assert.Contains(expected, Violations(XDocument.Parse(xml)));
    }

    [Fact]
    public void Checker_AcceptsTheStrictSettings()
    {
        Assert.Empty(Violations(XDocument.Parse("<Project><PropertyGroup><Nullable>enable</Nullable><TreatWarningsAsErrors>true</TreatWarningsAsErrors><Deterministic>true</Deterministic><AllowUnsafeBlocks>false</AllowUnsafeBlocks></PropertyGroup></Project>")));
    }

    [Fact]
    public void RootBuildProps_EnforceStrictDeterministicBuild()
    {
        XDocument props = XDocument.Load(Path.Combine(RoslynHarness.RepoRoot, "Directory.Build.props"));
        string Prop(string name) => props.Descendants(name).Select(e => e.Value.Trim()).Single();
        Assert.Equal("enable", Prop("Nullable"));
        Assert.Equal("true", Prop("TreatWarningsAsErrors"));
        Assert.Equal("true", Prop("Deterministic"));
        Assert.Equal("true", Prop("InvariantGlobalization"));
    }

    [Fact]
    public void SrcBuildProps_RegistersBannedSymbolsAsAdditionalFile()
    {
        XDocument props = XDocument.Load(Path.Combine(RoslynHarness.SrcDir, "Directory.Build.props"));
        Assert.Contains(props.Descendants("AdditionalFiles"), e => ((string?)e.Attribute("Include"))?.EndsWith("BannedSymbols.txt", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void EverySourceProject_ReferencesTheBannedApiAnalyzer_AndTheSimulationList()
    {
        string[] projects = Directory.EnumerateDirectories(RoslynHarness.SrcDir, "Imperium.*").Select(Path.GetFileName).OfType<string>().ToArray();
        Assert.NotEmpty(projects);
        foreach (string project in projects)
        {
            XDocument doc = XDocument.Load(Path.Combine(RoslynHarness.SrcDir, project, project + ".csproj"));
            Assert.Contains(doc.Descendants("PackageReference"), e => (string?)e.Attribute("Include") == "Microsoft.CodeAnalysis.BannedApiAnalyzers");
            string[] lists = RoslynHarness.BanListsOf(project).Select(Path.GetFileName).OfType<string>().ToArray();
            Assert.Contains("BannedSymbols.txt", lists);
            Assert.Contains("BannedSymbols.Simulation.txt", lists);
        }
    }

    [Fact]
    public void Core_AlsoReceivesTheIoList()
    {
        Assert.Contains("BannedSymbols.Io.txt", RoslynHarness.BanListsOf("Imperium.Core").Select(Path.GetFileName));
        Assert.DoesNotContain("BannedSymbols.Io.txt", RoslynHarness.BanListsOf("Imperium.DeterminismProbe").Select(Path.GetFileName));
    }

    [Fact]
    public void SourceCode_DoesNotSuppressDiagnosticsOrDisableNullability()
    {
        foreach (string file in Directory.EnumerateFiles(RoslynHarness.SrcDir, "*.cs", SearchOption.AllDirectories).Where(f => !IsBuildOutput(f)))
        {
            string text = File.ReadAllText(file);
            Assert.DoesNotContain("#pragma warning", text, StringComparison.Ordinal);
            Assert.DoesNotContain("SuppressMessage", text, StringComparison.Ordinal);
            Assert.DoesNotContain("#nullable disable", text, StringComparison.Ordinal);
            Assert.DoesNotContain("unsafe", text, StringComparison.Ordinal);
            Assert.DoesNotContain("GlobalSuppressions", text, StringComparison.Ordinal);
        }
        Assert.Empty(Directory.EnumerateFiles(RoslynHarness.SrcDir, "GlobalSuppressions.cs", SearchOption.AllDirectories));
    }

    [Fact]
    public void EditorConfigAndGlobalConfig_DoNotDowngradeAnalyzerDiagnostics()
    {
        var files = Directory.EnumerateFiles(RoslynHarness.RepoRoot, ".editorconfig", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(RoslynHarness.RepoRoot, "*.globalconfig", SearchOption.AllDirectories))
            .Concat(Directory.EnumerateFiles(RoslynHarness.RepoRoot, ".globalconfig", SearchOption.AllDirectories))
            .Where(f => !IsBuildOutput(f));
        foreach (string file in files)
        {
            foreach (string line in File.ReadAllLines(file).Select(l => l.Trim()))
            {
                bool downgrade = (line.StartsWith("dotnet_diagnostic.", StringComparison.Ordinal) || line.StartsWith("dotnet_analyzer_diagnostic", StringComparison.Ordinal))
                                 && (line.Contains("severity", StringComparison.Ordinal)) && !line.EndsWith("error", StringComparison.Ordinal);
                Assert.False(downgrade, $"{file}: {line}");
            }
        }
    }

    private static string[] CiLines() => File.ReadAllLines(Path.Combine(RoslynHarness.RepoRoot, ".github", "workflows", "ci.yml")).Select(l => l.Trim()).ToArray();

    [Fact]
    public void CiWorkflow_RunsOnAllThreeOperatingSystems()
    {
        string[] lines = CiLines();
        Assert.Contains(lines, l => l.StartsWith("os: [", StringComparison.Ordinal) && l.Contains("ubuntu-latest", StringComparison.Ordinal)
                                    && l.Contains("windows-latest", StringComparison.Ordinal) && l.Contains("macos-latest", StringComparison.Ordinal));
        Assert.Contains("fail-fast: false", lines);
    }

    [Theory]
    [InlineData("python tools/ci/test_check_test_count.py")]
    [InlineData("python tools/ci/test_compare_probe_outputs.py")]
    [InlineData("python tools/ci/test_run_probe_matrix.py")]
    [InlineData("run: dotnet build Imperium.sln -c Release --no-restore")]
    [InlineData("run: python tools/ci/check_test_count.py TestResults --min-tests \"$MIN_TESTS\" --min-projects 2 --manifest tools/ci/expected_tests.json")]
    [InlineData("dotnet run --project src/Imperium.DeterminismProbe -c Release --no-build -- --out ProbeOutput/probe.txt")]
    [InlineData("run: dotnet run --project src/Imperium.DeterminismProbe -c Release --no-build -- --seeds 1,42 --ticks 72000 --out ProbeOutput/probe-long.txt")]
    [InlineData("run: python tools/ci/run_probe_matrix.py --baseline ProbeOutput/probe.txt")]
    [InlineData("--expect 3")]
    [InlineData("sha512sum -c -")]
    [InlineData("--headless --path client/Imperium.Client")]
    public void CiWorkflow_ContainsTheRequiredStep(string fragment)
    {
        Assert.Contains(CiLines(), l => l.Contains(fragment, StringComparison.Ordinal) && !l.StartsWith("#", StringComparison.Ordinal));
    }

    [Fact]
    public void CiWorkflow_RunsTheWholeSolutionWithTrxAndNoFilter()
    {
        string[] testLines = CiLines().Where(l => l.StartsWith("run: dotnet test", StringComparison.Ordinal)).ToArray();
        Assert.Single(testLines);
        Assert.Contains("Imperium.sln", testLines[0], StringComparison.Ordinal);
        Assert.Contains("--logger \"trx;LogFilePrefix=results\"", testLines[0], StringComparison.Ordinal);
        Assert.DoesNotContain("--filter", testLines[0], StringComparison.Ordinal);
    }

    [Fact]
    public void CiWorkflow_HasNoEscapeHatches_PinsActionsAndBoundsJobs()
    {
        string[] lines = CiLines();
        string text = string.Join('\n', lines);
        Assert.DoesNotContain("continue-on-error", text, StringComparison.Ordinal);
        Assert.DoesNotContain("if: false", text, StringComparison.Ordinal);
        Assert.DoesNotContain("|| true", text, StringComparison.Ordinal);
        Assert.DoesNotContain("--filter", text, StringComparison.Ordinal);
        Assert.DoesNotContain("exit 0", text, StringComparison.Ordinal);
        foreach (string use in lines.Where(l => l.Contains("uses:", StringComparison.Ordinal)))
        {
            string reference = use[(use.IndexOf('@') + 1)..].Split(' ')[0];
            Assert.True(reference.Length == 40 && reference.All(Uri.IsHexDigit), $"action is not pinned to a commit SHA: {use}");
        }
        Assert.Equal(3, lines.Count(l => l.StartsWith("timeout-minutes:", StringComparison.Ordinal)));
        int minTests = int.Parse(lines.Single(l => l.StartsWith("MIN_TESTS:", StringComparison.Ordinal))["MIN_TESTS:".Length..].Trim());
        Assert.True(minTests >= 500, $"MIN_TESTS lowered to {minTests}");
    }

    [Fact]
    public void TestManifest_ListsExistingClassesWithPositiveMinimums()
    {
        string json = File.ReadAllText(Path.Combine(RoslynHarness.RepoRoot, "tools", "ci", "expected_tests.json"));
        var manifest = System.Text.Json.JsonSerializer.Deserialize<System.Collections.Generic.Dictionary<string, int>>(json)!;
        Assert.True(manifest.Count >= 17);
        string[] sources = Directory.EnumerateFiles(Path.Combine(RoslynHarness.RepoRoot, "tests"), "*.cs", SearchOption.AllDirectories)
            .Where(f => !IsBuildOutput(f)).Select(File.ReadAllText).ToArray();
        foreach ((string owner, int minimum) in manifest)
        {
            Assert.True(minimum > 0, owner);
            string simple = owner.Split('.').Last();
            Assert.Contains(sources, text => text.Contains($"class {simple}", StringComparison.Ordinal));
        }
    }
}
