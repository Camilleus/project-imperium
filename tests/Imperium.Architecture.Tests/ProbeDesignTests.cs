using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Imperium.Architecture.Tests;

/// <summary>Design rules of the determinism probe scenario: one RNG stream per system and per entity (never a shared sequential stream).</summary>
public class ProbeDesignTests
{
    private static readonly string[] GlobalSystems = { "SysSetup", "SysWeather" };

    internal static IReadOnlyList<string> StreamProblems(string source)
    {
        SyntaxNode root = CSharpSyntaxTree.ParseText(source).GetRoot();
        var problems = new List<string>();

        var systems = root.DescendantNodes().OfType<FieldDeclarationSyntax>()
            .SelectMany(f => f.Declaration.Variables)
            .Where(v => v.Identifier.Text.StartsWith("Sys", System.StringComparison.Ordinal))
            .ToDictionary(v => v.Identifier.Text, v => v.Initializer?.Value.ToString() ?? "");
        if (systems.Values.Distinct().Count() != systems.Count) problems.Add("two systems share a system id");

        var used = new HashSet<string>();
        foreach (InvocationExpressionSyntax call in root.DescendantNodes().OfType<InvocationExpressionSyntax>()
                     .Where(c => c.Expression.ToString() == "Rng.Derive"))
        {
            SeparatedSyntaxList<ArgumentSyntax> args = call.ArgumentList.Arguments;
            string system = args[1].Expression.ToString();
            used.Add(system);
            if (!systems.ContainsKey(system)) problems.Add($"Derive uses a non-system constant: {call}");
            else if (!GlobalSystems.Contains(system) && args[3].Expression is LiteralExpressionSyntax)
            {
                problems.Add($"entity system {system} shares one stream (literal partition): {call}");
            }
        }
        problems.AddRange(systems.Keys.Where(k => !used.Contains(k)).Select(k => $"system {k} never derives a stream"));
        return problems;
    }

    [Fact]
    public void Scenario_UsesOneStreamPerSystemAndPerEntity()
    {
        string source = File.ReadAllText(Path.Combine(RoslynHarness.SrcDir, "Imperium.DeterminismProbe", "Scenario.cs"));
        Assert.Empty(StreamProblems(source));
    }

    [Fact]
    public void Checker_DetectsASharedSequentialStream()
    {
        const string source = """
            class S
            {
                private const uint SysA = 1;
                private const uint SysB = 2;
                void M(ulong seed, long tick, uint id)
                {
                    Rng.Derive(seed, SysA, tick, id);
                    Rng.Derive(seed, SysB, tick, 0);
                }
            }
            """;
        Assert.Contains(StreamProblems(source), p => p.Contains("SysB", System.StringComparison.Ordinal) && p.Contains("literal partition", System.StringComparison.Ordinal));
    }

    [Fact]
    public void Checker_DetectsDuplicateAndUnusedAndInlineSystemIds()
    {
        const string source = """
            class S
            {
                private const uint SysA = 1;
                private const uint SysB = 1;
                private const uint SysC = 3;
                void M(ulong seed, long tick, uint id)
                {
                    Rng.Derive(seed, SysA, tick, id);
                    Rng.Derive(seed, 7, tick, id);
                }
            }
            """;
        IReadOnlyList<string> problems = StreamProblems(source);
        Assert.Contains("two systems share a system id", problems);
        Assert.Contains(problems, p => p.Contains("non-system constant", System.StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("SysC never derives", System.StringComparison.Ordinal));
    }
}
