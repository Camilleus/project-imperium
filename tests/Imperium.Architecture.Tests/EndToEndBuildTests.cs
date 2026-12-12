using System;
using System.Diagnostics;
using System.IO;
using System.Linq;

namespace Imperium.Architecture.Tests;

/// <summary>Negative verification with the real compiler: a copy of Imperium.Core plus a violating file must fail <c>dotnet build</c>.</summary>
public class EndToEndBuildTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "imperium-e2e-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private void CopyCore(string extraProjectXml = "")
    {
        string src = RoslynHarness.SrcDir;
        string coreDir = Path.Combine(_root, "src", "Imperium.Core");
        Directory.CreateDirectory(coreDir);
        File.Copy(Path.Combine(RoslynHarness.RepoRoot, "Directory.Build.props"), Path.Combine(_root, "Directory.Build.props"));
        File.Copy(Path.Combine(RoslynHarness.RepoRoot, "global.json"), Path.Combine(_root, "global.json"));
        File.Copy(Path.Combine(src, "Directory.Build.props"), Path.Combine(_root, "src", "Directory.Build.props"));
        foreach (string list in Directory.EnumerateFiles(src, "BannedSymbols*.txt")) File.Copy(list, Path.Combine(_root, "src", Path.GetFileName(list)));
        foreach (string file in Directory.EnumerateFiles(Path.Combine(src, "Imperium.Core"), "*.*", SearchOption.AllDirectories))
        {
            string relative = Path.GetRelativePath(Path.Combine(src, "Imperium.Core"), file);
            if (relative.StartsWith("bin", StringComparison.Ordinal) || relative.StartsWith("obj", StringComparison.Ordinal)) continue;
            string target = Path.Combine(coreDir, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }
        if (extraProjectXml.Length > 0)
        {
            string csproj = Path.Combine(coreDir, "Imperium.Core.csproj");
            File.WriteAllText(csproj, File.ReadAllText(csproj).Replace("</Project>", extraProjectXml + "</Project>", StringComparison.Ordinal));
        }
    }

    private (int Exit, string Output) Build()
    {
        var psi = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet", "build src/Imperium.Core/Imperium.Core.csproj -nologo -nodeReuse:false -p:UseSharedCompilation=false")
        {
            WorkingDirectory = _root,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        psi.Environment["DOTNET_CLI_TELEMETRY_OPTOUT"] = "1";
        psi.Environment["DOTNET_NOLOGO"] = "1";
        using Process p = Process.Start(psi)!;
        string output = p.StandardOutput.ReadToEnd() + p.StandardError.ReadToEnd();
        p.WaitForExit();
        return (p.ExitCode, output);
    }

    private const string ViolationSource = """
        namespace Imperium.Core;
        internal static class Violations
        {
            internal static object A() => System.DateTime.Now;
            internal static long B() => System.Diagnostics.Stopwatch.GetTimestamp();
            internal static string C() => System.IO.File.ReadAllText("x");
            internal static int D() => System.Environment.ProcessorCount;
            internal static object E() => System.Threading.Tasks.Task.Run(() => 1);
            internal static int F() => "x".GetHashCode();
        }
        """;

    [Fact]
    public void UnmodifiedCoreCopy_Builds_AndEachBanScopeStopsTheBuild()
    {
        CopyCore();
        (int controlExit, string controlOutput) = Build();
        Assert.True(controlExit == 0, "control build of the unmodified copy must succeed:\n" + controlOutput);

        File.WriteAllText(Path.Combine(_root, "src", "Imperium.Core", "Violations.cs"), ViolationSource);
        (int exit, string output) = Build();
        Assert.NotEqual(0, exit);
        foreach (string symbol in new[] { "DateTime.Now", "Stopwatch", "File", "Environment.ProcessorCount", "Task.Run", "GetHashCode" })
        {
            Assert.True(output.Contains($"error RS0030", StringComparison.Ordinal) && output.Contains(symbol, StringComparison.Ordinal), $"build output has no RS0030 error for {symbol}");
        }
        Assert.True(output.Split('\n').Count(l => l.Contains("error RS0030", StringComparison.Ordinal)) >= 6);
    }

    [Fact]
    public void WeakeningTheProject_IsVisibleToTheBuildGuard()
    {
        CopyCore("<PropertyGroup><NoWarn>RS0030</NoWarn></PropertyGroup>");
        File.WriteAllText(Path.Combine(_root, "src", "Imperium.Core", "Violations.cs"), ViolationSource);
        (int exit, string output) = Build();
        Assert.True(exit == 0, "with NoWarn the compiler accepts the violation (which is why BuildConfigurationTests must reject NoWarn):\n" + output);
    }
}
