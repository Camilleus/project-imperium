using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Imperium.Architecture.Tests;

public class ArchitectureBoundaryTests
{
    private static readonly Assembly Core = typeof(Imperium.Core.Numerics.Fixed).Assembly;

    private static IEnumerable<string> SrcProjects() =>
        Directory.EnumerateFiles(RoslynHarness.SrcDir, "*.csproj", SearchOption.AllDirectories).OrderBy(f => f, StringComparer.Ordinal);

    [Fact]
    public void Core_ReferencesOnlyTheBaseClassLibrary()
    {
        string[] allowedPrefixes = { "System", "netstandard", "mscorlib", "Microsoft.Win32" };
        string[] references = Core.GetReferencedAssemblies().Select(a => a.Name!).ToArray();
        Assert.NotEmpty(references);
        Assert.All(references, r => Assert.True(allowedPrefixes.Any(p => r == p || r.StartsWith(p + ".", StringComparison.Ordinal)), $"Core references '{r}'"));
    }

    [Fact]
    public void NoSourceProject_ReferencesGodot()
    {
        foreach (string csproj in SrcProjects())
        {
            string text = File.ReadAllText(csproj);
            Assert.DoesNotContain("Godot", text, StringComparison.OrdinalIgnoreCase);
        }
        foreach (string file in Directory.EnumerateFiles(RoslynHarness.SrcDir, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains("/obj/") && !f.Contains("\\obj\\")))
        {
            Assert.DoesNotContain("using Godot", File.ReadAllText(file), StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Core_HasNoProjectReferences_AndOnlyTheAnalyzerPackage()
    {
        XDocument doc = XDocument.Load(Path.Combine(RoslynHarness.SrcDir, "Imperium.Core", "Imperium.Core.csproj"));
        Assert.Empty(doc.Descendants("ProjectReference"));
        string[] packages = doc.Descendants("PackageReference").Select(e => (string)e.Attribute("Include")!).ToArray();
        Assert.Equal(new[] { "Microsoft.CodeAnalysis.BannedApiAnalyzers" }, packages);
        Assert.Equal("all", (string?)doc.Descendants("PackageReference").Single().Attribute("PrivateAssets"));
    }

    [Fact]
    public void Core_AllTypesLiveInImperiumCoreNamespaces()
    {
        Assert.All(
            Core.GetTypes().Where(t => !t.Name.StartsWith('<')),
            t => Assert.True(t.Namespace is not null && (t.Namespace == "Imperium.Core" || t.Namespace.StartsWith("Imperium.Core.", StringComparison.Ordinal)), t.FullName));
    }

    [Fact]
    public void Core_HasNoMutableStaticState()
    {
        const BindingFlags all = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var offenders = new List<string>();
        foreach (Type type in Core.GetTypes())
        {
            foreach (FieldInfo field in type.GetFields(all))
            {
                if (field.IsLiteral || field.Name.Contains('<')) continue;
                bool mutableReference = field.FieldType.IsArray || (!field.FieldType.IsValueType && field.FieldType != typeof(string));
                if (!field.IsInitOnly || mutableReference) offenders.Add($"{type.FullName}.{field.Name}");
            }
            foreach (PropertyInfo property in type.GetProperties(all))
            {
                if (property.SetMethod is not null) offenders.Add($"{type.FullName}.{property.Name} (settable static property)");
            }
        }
        Assert.Empty(offenders);
    }

    [Fact]
    public void Core_PublicValueTypesUsedAsKeysAreReadonly()
    {
        string[] mustBeReadonly = { "Fixed", "Money", "Quantity", "GameDate" };
        foreach (string name in mustBeReadonly)
        {
            Type type = Core.GetTypes().Single(t => t.Name == name);
            Assert.True(type.IsValueType, name);
            Assert.True(type.GetCustomAttributes().Any(a => a.GetType().FullName == "System.Runtime.CompilerServices.IsReadOnlyAttribute"), $"{name} must be a readonly struct");
        }
    }

    /// <summary>Intra-Core layering for L0: primitives must not depend "upward" on the stateful containers.</summary>
    public static TheoryData<string, string[]> NamespaceRules => new()
    {
        { "Imperium.Core.Numerics", Array.Empty<string>() },
        { "Imperium.Core.Time", Array.Empty<string>() },
        { "Imperium.Core.Entities", Array.Empty<string>() },
        { "Imperium.Core.Events", Array.Empty<string>() },
        { "Imperium.Core.Random", new[] { "Imperium.Core.Numerics" } },
        { "Imperium.Core.Hashing", new[] { "Imperium.Core.Numerics", "Imperium.Core.Random" } },
    };

    [Theory]
    [MemberData(nameof(NamespaceRules))]
    public void Namespace_DependsOnlyOnAllowedNamespaces(string ns, string[] allowed)
    {
        Compilation compilation = RoslynHarness.Compile(RoslynHarness.ParseProject(Path.Combine(RoslynHarness.SrcDir, "Imperium.Core")), null, "Imperium.Core");
        var violations = new SortedSet<string>(StringComparer.Ordinal);
        foreach (SyntaxTree tree in compilation.SyntaxTrees)
        {
            SemanticModel model = compilation.GetSemanticModel(tree);
            foreach (BaseNamespaceDeclarationSyntax decl in tree.GetRoot().DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>())
            {
                if (decl.Name.ToString() != ns) continue;
                foreach (IdentifierNameSyntax id in decl.DescendantNodes().OfType<IdentifierNameSyntax>())
                {
                    ISymbol? symbol = model.GetSymbolInfo(id).Symbol;
                    INamedTypeSymbol? target = symbol as INamedTypeSymbol ?? symbol?.ContainingType;
                    string? targetNs = target?.ContainingNamespace?.ToDisplayString();
                    if (targetNs is null || targetNs == ns) continue;
                    if (!targetNs.StartsWith("Imperium.Core", StringComparison.Ordinal)) continue;
                    if (!allowed.Contains(targetNs)) violations.Add($"{ns} -> {targetNs} ({target!.Name})");
                }
            }
        }
        Assert.Empty(violations);
    }

    [Fact]
    public void NamespaceDependencyScanner_DetectsAViolation()
    {
        const string source = """
            namespace Imperium.Core.Numerics { public struct N { } }
            namespace Imperium.Core.Time { public struct T { public Imperium.Core.Numerics.N X; } }
            """;
        Compilation compilation = RoslynHarness.Compile(source);
        SyntaxTree tree = compilation.SyntaxTrees.Single();
        SemanticModel model = compilation.GetSemanticModel(tree);
        BaseNamespaceDeclarationSyntax time = tree.GetRoot().DescendantNodes().OfType<BaseNamespaceDeclarationSyntax>().Single(n => n.Name.ToString() == "Imperium.Core.Time");
        bool found = time.DescendantNodes().OfType<IdentifierNameSyntax>()
            .Any(id => model.GetSymbolInfo(id).Symbol is INamedTypeSymbol { ContainingNamespace: { } n } && n.ToDisplayString() == "Imperium.Core.Numerics");
        Assert.True(found);
    }
}
