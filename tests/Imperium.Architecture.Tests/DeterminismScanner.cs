using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Imperium.Architecture.Tests;

/// <summary>
/// Semantic checks that the banned-API analyzer cannot do: it ignores the <c>double</c>/<c>float</c> keywords, floating-point
/// literals, <c>var</c>-inferred floating-point locals and implicit integer-to-floating-point conversions.
/// </summary>
internal static class DeterminismScanner
{
    private static bool IsFloatingPoint(ITypeSymbol? type) =>
        type is not null
        && (type.SpecialType is SpecialType.System_Double or SpecialType.System_Single
            || type.ToDisplayString() == "System.Half");

    public static IReadOnlyList<string> FloatingPointUses(Compilation compilation)
    {
        var findings = new SortedSet<string>(System.StringComparer.Ordinal);
        foreach (SyntaxTree tree in compilation.SyntaxTrees)
        {
            SemanticModel model = compilation.GetSemanticModel(tree);
            foreach (SyntaxNode node in tree.GetRoot().DescendantNodes())
            {
                if (node is not (ExpressionSyntax or TypeSyntax or ParameterSyntax or VariableDeclaratorSyntax)) continue;

                ITypeSymbol? type = null;
                ITypeSymbol? converted = null;
                switch (node)
                {
                    case ExpressionSyntax or TypeSyntax:
                        TypeInfo info = model.GetTypeInfo(node);
                        type = info.Type;
                        converted = info.ConvertedType;
                        break;
                    case ParameterSyntax p:
                        type = (model.GetDeclaredSymbol(p) as IParameterSymbol)?.Type;
                        break;
                    case VariableDeclaratorSyntax v:
                        type = model.GetDeclaredSymbol(v) switch
                        {
                            ILocalSymbol l => l.Type,
                            IFieldSymbol f => f.Type,
                            _ => null,
                        };
                        break;
                }

                if (IsFloatingPoint(type) || IsFloatingPoint(converted))
                {
                    FileLinePositionSpan pos = node.GetLocation().GetLineSpan();
                    findings.Add($"{System.IO.Path.GetFileName(pos.Path)}:{pos.StartLinePosition.Line + 1}: {node.ToString().Split('\n')[0].Trim()}");
                }
            }
        }
        return findings.ToList();
    }

    private static readonly string[] UnorderedCollectionNames =
    {
        "System.Collections.Generic.Dictionary", "System.Collections.Generic.HashSet", "System.Collections.Concurrent.ConcurrentDictionary",
        "System.Collections.Generic.IDictionary", "System.Collections.Generic.ISet", "System.Collections.Generic.IReadOnlyDictionary",
    };

    public static IReadOnlyList<string> UnorderedIterations(Compilation compilation)
    {
        var findings = new SortedSet<string>(System.StringComparer.Ordinal);
        foreach (SyntaxTree tree in compilation.SyntaxTrees)
        {
            SemanticModel model = compilation.GetSemanticModel(tree);
            foreach (ForEachStatementSyntax loop in tree.GetRoot().DescendantNodes().OfType<ForEachStatementSyntax>())
            {
                ITypeSymbol? type = model.GetTypeInfo(loop.Expression).Type;
                if (type is null) continue;
                IEnumerable<ITypeSymbol> candidates = new[] { type }.Concat(BaseTypes(type));
                if (candidates.Any(t => UnorderedCollectionNames.Contains(t.OriginalDefinition.ToDisplayString().Split('<')[0])))
                {
                    FileLinePositionSpan pos = loop.GetLocation().GetLineSpan();
                    findings.Add($"{System.IO.Path.GetFileName(pos.Path)}:{pos.StartLinePosition.Line + 1}: foreach over {type.ToDisplayString()}");
                }
            }
        }
        return findings.ToList();
    }

    private static IEnumerable<ITypeSymbol> BaseTypes(ITypeSymbol type)
    {
        for (INamedTypeSymbol? b = type.BaseType; b is not null; b = b.BaseType) yield return b;
    }
}
