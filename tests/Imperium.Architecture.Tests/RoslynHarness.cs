using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Text;

namespace Imperium.Architecture.Tests;

internal static class RoslynHarness
{
    public static string RepoRoot { get; } = Metadata("RepoRoot");

    public static string SrcDir => Path.Combine(RepoRoot, "src");

    public static string BannedSymbolsPath => Path.Combine(SrcDir, "BannedSymbols.txt");

    private static string Metadata(string key) =>
        typeof(RoslynHarness).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>().Single(a => a.Key == key).Value
        ?? throw new InvalidOperationException(key);

    private static readonly Lazy<ImmutableArray<DiagnosticAnalyzer>> BannedApiAnalyzers = new(() =>
    {
        string dir = Metadata("BannedApiAnalyzersDir");
        Assembly.LoadFrom(Path.Combine(dir, "Microsoft.CodeAnalysis.BannedApiAnalyzers.dll"));
        Assembly csharp = Assembly.LoadFrom(Path.Combine(dir, "Microsoft.CodeAnalysis.CSharp.BannedApiAnalyzers.dll"));
        return csharp.GetTypes()
            .Where(t => !t.IsAbstract && typeof(DiagnosticAnalyzer).IsAssignableFrom(t))
            .Select(t => (DiagnosticAnalyzer)Activator.CreateInstance(t)!)
            .ToImmutableArray();
    });

    private static IReadOnlyList<MetadataReference> PlatformReferences { get; } =
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToArray();

    public static CSharpCompilation Compile(IEnumerable<SyntaxTree> trees, IEnumerable<MetadataReference>? extra = null, string name = "Probe") =>
        CSharpCompilation.Create(
            name,
            trees,
            PlatformReferences.Concat(extra ?? Array.Empty<MetadataReference>()),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

    public static CSharpCompilation Compile(string source) =>
        Compile(new[] { CSharpSyntaxTree.ParseText(source, new CSharpParseOptions(LanguageVersion.Latest)) });

    public static SyntaxTree[] ParseProject(string projectDir) =>
        Directory.EnumerateFiles(projectDir, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .OrderBy(f => f, StringComparer.Ordinal)
            .Select(f => CSharpSyntaxTree.ParseText(File.ReadAllText(f), new CSharpParseOptions(LanguageVersion.Latest), f))
            .ToArray();

    public static async Task<ImmutableArray<Diagnostic>> RunBannedApiAnalyzerAsync(Compilation compilation, string bannedSymbolsPath)
    {
        var options = new AnalyzerOptions(ImmutableArray.Create<AdditionalText>(new FileText(bannedSymbolsPath)));
        CompilationWithAnalyzers withAnalyzers = compilation.WithAnalyzers(BannedApiAnalyzers.Value, options);
        return await withAnalyzers.GetAnalyzerDiagnosticsAsync();
    }

    public static IEnumerable<Diagnostic> CompilerErrors(Compilation compilation) =>
        compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error);

    private sealed class FileText : AdditionalText
    {
        private readonly string _path;

        public FileText(string path) => _path = path;

        public override string Path => _path;

        public override SourceText GetText(System.Threading.CancellationToken cancellationToken = default) =>
            SourceText.From(File.ReadAllText(_path), Encoding.UTF8);
    }
}
