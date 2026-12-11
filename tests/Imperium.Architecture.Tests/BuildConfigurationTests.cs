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

    [Fact]
    public void CiWorkflow_RunsTheGatesOnAllThreeOperatingSystems_WithoutEscapeHatches()
    {
        string yml = File.ReadAllText(Path.Combine(RoslynHarness.RepoRoot, ".github", "workflows", "ci.yml"));
        foreach (string os in new[] { "ubuntu-latest", "windows-latest", "macos-latest" }) Assert.Contains(os, yml);
        foreach (string needed in new[] { "check_test_count.py", "test_check_test_count.py", "compare_probe_outputs.py", "Imperium.DeterminismProbe" }) Assert.Contains(needed, yml);
        Assert.DoesNotContain("continue-on-error", yml, StringComparison.Ordinal);
        Assert.DoesNotContain("if: false", yml, StringComparison.Ordinal);
        Assert.DoesNotContain("|| true\n      - ", yml, StringComparison.Ordinal);
    }
}
