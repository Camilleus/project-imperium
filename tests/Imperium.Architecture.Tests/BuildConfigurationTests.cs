using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;

namespace Imperium.Architecture.Tests;

/// <summary>Guards the build settings that make the analyzers fail CI instead of warning.</summary>
public class BuildConfigurationTests
{
    private static string Prop(XDocument doc, string name) =>
        doc.Descendants(name).Select(e => e.Value.Trim()).LastOrDefault() ?? string.Empty;

    private static XDocument Load(params string[] parts) => XDocument.Load(Path.Combine(new[] { RoslynHarness.RepoRoot }.Concat(parts).ToArray()));

    [Fact]
    public void RootBuildProps_EnforceStrictDeterministicBuild()
    {
        XDocument props = Load("Directory.Build.props");
        Assert.Equal("enable", Prop(props, "Nullable"));
        Assert.Equal("true", Prop(props, "TreatWarningsAsErrors"));
        Assert.Equal("true", Prop(props, "Deterministic"));
        Assert.Equal("true", Prop(props, "InvariantGlobalization"));
        Assert.Empty(props.Descendants("NoWarn"));
        Assert.Empty(props.Descendants("WarningsNotAsErrors"));
    }

    [Fact]
    public void SrcBuildProps_RegistersBannedSymbolsAsAdditionalFile()
    {
        XDocument props = Load("src", "Directory.Build.props");
        Assert.Contains(props.Descendants("AdditionalFiles"), e => ((string?)e.Attribute("Include"))?.EndsWith("BannedSymbols.txt", StringComparison.Ordinal) == true);
    }

    [Fact]
    public void EverySourceProject_ReferencesTheBannedApiAnalyzer()
    {
        foreach (string csproj in Directory.EnumerateFiles(RoslynHarness.SrcDir, "*.csproj", SearchOption.AllDirectories))
        {
            XDocument doc = XDocument.Load(csproj);
            Assert.Contains(doc.Descendants("PackageReference"), e => (string?)e.Attribute("Include") == "Microsoft.CodeAnalysis.BannedApiAnalyzers");
        }
    }

    [Fact]
    public void SourceCode_DoesNotSuppressAnalyzerDiagnostics()
    {
        foreach (string file in Directory.EnumerateFiles(RoslynHarness.SrcDir, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains("/obj/") && !f.Contains("\\obj\\")))
        {
            string text = File.ReadAllText(file);
            Assert.DoesNotContain("#pragma warning disable", text, StringComparison.Ordinal);
            Assert.DoesNotContain("SuppressMessage", text, StringComparison.Ordinal);
            Assert.DoesNotContain("unsafe", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void EditorConfigOrGlobalAnalyzerConfig_DoesNotDowngradeRS0030()
    {
        foreach (string file in Directory.EnumerateFiles(RoslynHarness.RepoRoot, ".editorconfig", SearchOption.AllDirectories).Concat(Directory.EnumerateFiles(RoslynHarness.RepoRoot, "*.globalconfig", SearchOption.AllDirectories)))
        {
            if (file.Contains("/obj/") || file.Contains("/bin/")) continue;
            string text = File.ReadAllText(file);
            Assert.DoesNotContain("RS0030", text, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void CiWorkflow_RunsTestGateOnAllThreeOperatingSystems()
    {
        string yml = File.ReadAllText(Path.Combine(RoslynHarness.RepoRoot, ".github", "workflows", "ci.yml"));
        foreach (string os in new[] { "ubuntu-latest", "windows-latest", "macos-latest" }) Assert.Contains(os, yml);
        Assert.Contains("check_test_count.py", yml);
        Assert.Contains("test_check_test_count.py", yml);
        Assert.Contains("compare_probe_outputs.py", yml);
        Assert.Contains("Imperium.DeterminismProbe", yml);
        Assert.Contains("TreatWarningsAsErrors", File.ReadAllText(Path.Combine(RoslynHarness.RepoRoot, "Directory.Build.props")));
        Assert.DoesNotContain("continue-on-error", yml);
    }
}
