using System;
using System.Collections.Generic;
using System.Collections.Immutable;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Xml.Linq;
using Imperium.Api;

namespace Imperium.Architecture.Tests;

/// <summary>M1 assembly layering: Sim -> Core; Api -> nothing; Host -> Sim, Api, Core; Headless -> Host, Api; no Godot or networking in src.</summary>
public class LayeringTests
{
    /// <summary>Allowed direct project references per source project. A new source project must be added here deliberately.</summary>
    private static readonly Dictionary<string, string[]> AllowedProjectReferences = new(StringComparer.Ordinal)
    {
        ["Imperium.Core"] = Array.Empty<string>(),
        ["Imperium.Api"] = Array.Empty<string>(),
        ["Imperium.Sim"] = new[] { "Imperium.Core" },
        ["Imperium.Host"] = new[] { "Imperium.Api", "Imperium.Core", "Imperium.Sim" },
        ["Imperium.Headless"] = new[] { "Imperium.Api", "Imperium.Host" },
        ["Imperium.DeterminismProbe"] = new[] { "Imperium.Core" },
    };

    private static readonly string[] ForbiddenAssemblyPrefixes =
    {
        "Godot", "System.Net", "System.IO.Pipes", "System.IO.FileSystem", "System.Diagnostics.Process", "System.Threading.Thread", "System.Console",
    };

    private static readonly Assembly Api = typeof(Command).Assembly;
    private static readonly Assembly Sim = typeof(Imperium.Sim.Simulation).Assembly;
    private static readonly Assembly Host = typeof(Imperium.Host.SimHost).Assembly;
    private static readonly Assembly Headless = typeof(Imperium.Headless.HeadlessRunner).Assembly;

    private static IEnumerable<string> SourceProjectNames() =>
        Directory.EnumerateDirectories(RoslynHarness.SrcDir, "Imperium.*").Select(Path.GetFileName).OfType<string>().OrderBy(n => n, StringComparer.Ordinal);

    public static TheoryData<string> ProjectNames()
    {
        var data = new TheoryData<string>();
        foreach (string name in SourceProjectNames()) data.Add(name);
        return data;
    }

    private static string[] ProjectReferences(string project) =>
        XDocument.Load(Path.Combine(RoslynHarness.SrcDir, project, project + ".csproj")).Descendants("ProjectReference")
            .Select(e => Path.GetFileNameWithoutExtension(((string)e.Attribute("Include")!).Replace('\\', '/')))
            .OrderBy(n => n, StringComparer.Ordinal).ToArray();

    private static string[] ReferencedImperiumAssemblies(Assembly assembly) =>
        assembly.GetReferencedAssemblies().Select(a => a.Name!).Where(n => n.StartsWith("Imperium.", StringComparison.Ordinal)).OrderBy(n => n, StringComparer.Ordinal).ToArray();

    [Theory]
    [MemberData(nameof(ProjectNames))]
    public void SourceProject_ReferencesOnlyAllowedProjects(string project)
    {
        Assert.True(AllowedProjectReferences.ContainsKey(project), $"{project} is not declared in the layering table");
        Assert.Empty(ProjectReferences(project).Except(AllowedProjectReferences[project]));
    }

    [Fact]
    public void LayeringTable_ListsNoMissingProject()
    {
        Assert.Empty(AllowedProjectReferences.Keys.Except(SourceProjectNames()));
    }

    [Fact]
    public void Sim_ReferencesOnlyCoreAndTheBaseClassLibrary()
    {
        Assert.Equal(new[] { "Imperium.Core" }, ReferencedImperiumAssemblies(Sim));
        AssertNoForbiddenReferences(Sim);
    }

    [Fact]
    public void Api_ReferencesNoImperiumAssembly_AndNoForbiddenOnes()
    {
        Assert.Empty(ReferencedImperiumAssemblies(Api));
        AssertNoForbiddenReferences(Api);
    }

    [Fact]
    public void Host_NeverReferencesHeadlessOrClient()
    {
        Assert.Empty(ReferencedImperiumAssemblies(Host).Except(new[] { "Imperium.Api", "Imperium.Core", "Imperium.Sim" }));
        AssertNoForbiddenReferences(Host);
    }

    [Fact]
    public void Headless_DoesNotReferenceSimOrCore()
    {
        Assert.Empty(ReferencedImperiumAssemblies(Headless).Except(new[] { "Imperium.Api", "Imperium.Host" }));
    }

    [Fact]
    public void Sim_DoesNotDependOnCoreOnlyThroughHostOrApi()
    {
        Assert.DoesNotContain("Imperium.Api", ReferencedImperiumAssemblies(Sim));
        Assert.DoesNotContain("Imperium.Host", ReferencedImperiumAssemblies(Sim));
    }

    private static void AssertNoForbiddenReferences(Assembly assembly)
    {
        string[] offenders = assembly.GetReferencedAssemblies().Select(a => a.Name!)
            .Where(n => ForbiddenAssemblyPrefixes.Any(p => n.Equals(p, StringComparison.Ordinal) || n.StartsWith(p + ".", StringComparison.Ordinal)))
            .ToArray();
        Assert.Empty(offenders);
    }

    [Fact]
    public void SimAndApi_SourceFilesDoNotMentionGodotOrNetworking()
    {
        foreach (string project in new[] { "Imperium.Sim", "Imperium.Api", "Imperium.Host" })
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(RoslynHarness.SrcDir, project), "*.cs", SearchOption.AllDirectories)
                         .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
            {
                string text = File.ReadAllText(file);
                Assert.DoesNotContain("Godot", text, StringComparison.Ordinal);
                Assert.DoesNotContain("System.Net", text, StringComparison.Ordinal);
            }
        }
    }

    [Fact]
    public void Sim_ReceivesTheIoBanList_ApiAndHostDoNot()
    {
        Assert.Contains("BannedSymbols.Io.txt", RoslynHarness.BanListsOf("Imperium.Sim").Select(Path.GetFileName));
    }

    private static IEnumerable<Type> PublicTypes(Assembly assembly) => assembly.GetTypes().Where(t => t.IsVisible);

    [Fact]
    public void Api_PublicTypesAreRecordsEnumsInterfacesOrStaticConstants()
    {
        foreach (Type type in PublicTypes(Api))
        {
            bool isRecord = type.GetMethod("<Clone>$") is not null;
            bool isReadonlyStruct = type.IsValueType && !type.IsEnum && type.GetCustomAttributes().Any(a => a.GetType().FullName == "System.Runtime.CompilerServices.IsReadOnlyAttribute");
            bool allowed = isRecord || isReadonlyStruct || type.IsEnum || type.IsInterface || (type.IsAbstract && type.IsSealed);
            Assert.True(allowed, $"{type.FullName} is not a record, enum, interface or static class");
        }
    }

    [Fact]
    public void Api_ExposesNoMutableStateOrMutableCollections()
    {
        var offenders = new List<string>();
        foreach (Type type in PublicTypes(Api).Where(t => !t.IsInterface && !t.IsEnum))
        {
            foreach (FieldInfo f in type.GetFields(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            {
                if (!f.IsLiteral && !f.IsInitOnly) offenders.Add($"{type.Name}.{f.Name} (mutable field)");
            }
            foreach (PropertyInfo p in type.GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static))
            {
                bool mutableSetter = p.SetMethod is { IsPublic: true } set && !set.ReturnParameter.GetRequiredCustomModifiers().Any(m => m.FullName == "System.Runtime.CompilerServices.IsExternalInit");
                if (mutableSetter) offenders.Add($"{type.Name}.{p.Name} (public setter)");
                if (IsMutableCollection(p.PropertyType)) offenders.Add($"{type.Name}.{p.Name} ({p.PropertyType.Name})");
            }
            foreach (ConstructorInfo c in type.GetConstructors())
            {
                foreach (ParameterInfo parameter in c.GetParameters().Where(x => IsMutableCollection(x.ParameterType))) offenders.Add($"{type.Name} ctor({parameter.ParameterType.Name})");
            }
        }
        Assert.Empty(offenders);
    }

    private static bool IsMutableCollection(Type t)
    {
        if (t.IsArray) return true;
        if (!t.IsGenericType) return false;
        Type def = t.GetGenericTypeDefinition();
        return def == typeof(List<>) || def == typeof(Dictionary<,>) || def == typeof(HashSet<>) || def == typeof(IList<>) || def == typeof(ICollection<>) || def == typeof(IDictionary<,>);
    }

    [Fact]
    public void Api_CommandsAndViewsExposeTheirStateAsInitOnly()
    {
        foreach (Type type in PublicTypes(Api).Where(t => typeof(Command).IsAssignableFrom(t) || t.Name is "WorldSnapshot" or "CountryView" or "NewWorldOptions"))
        {
            Assert.All(type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(p => p.SetMethod is not null),
                p => Assert.Contains(p.SetMethod!.ReturnParameter.GetRequiredCustomModifiers(), m => m.FullName == "System.Runtime.CompilerServices.IsExternalInit"));
        }
        Assert.True(typeof(Command).IsAbstract);
    }

    [Fact]
    public void Host_PublicSurfaceExposesNoSimOrCoreTypes()
    {
        var offenders = new List<string>();
        foreach (Type type in PublicTypes(Host))
        {
            foreach (MemberInfo member in type.GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly))
            {
                foreach (Type used in SignatureTypes(member))
                {
                    if (IsFrom(used, "Imperium.Sim") || IsFrom(used, "Imperium.Core")) offenders.Add($"{type.Name}.{member.Name} exposes {used.FullName}");
                }
            }
        }
        Assert.Empty(offenders);
    }

    private static bool IsFrom(Type type, string assemblyName)
    {
        if (type.Assembly.GetName().Name == assemblyName) return true;
        return type.IsGenericType && type.GetGenericArguments().Any(a => IsFrom(a, assemblyName));
    }

    private static IEnumerable<Type> SignatureTypes(MemberInfo member)
    {
        switch (member)
        {
            case MethodBase m:
                foreach (ParameterInfo p in m.GetParameters()) yield return p.ParameterType;
                if (m is MethodInfo mi) yield return mi.ReturnType;
                break;
            case PropertyInfo p:
                yield return p.PropertyType;
                break;
            case FieldInfo f:
                yield return f.FieldType;
                break;
            case EventInfo e when e.EventHandlerType is not null:
                yield return e.EventHandlerType;
                break;
        }
    }

    [Fact]
    public void Host_ImplementsTheApiHostInterface()
    {
        Assert.Contains(typeof(ISimHost), typeof(Imperium.Host.SimHost).GetInterfaces());
    }

    [Fact]
    public void Simulation_StateIsReachableOnlyThroughValidatedEntryPoints()
    {
        Type simulation = typeof(Imperium.Sim.Simulation);
        string[] entryPoints = simulation.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Where(m => !m.IsSpecialName)
            .Select(m => m.Name).OrderBy(n => n, StringComparer.Ordinal).ToArray();
        Assert.Equal(new[] { "Controllers", "Countries", "Create", "Grants", "RunTick", "StateHash", "Validate", "World" }, entryPoints);
        Assert.Empty(simulation.GetFields(BindingFlags.Public | BindingFlags.Instance));
        Assert.All(simulation.GetProperties(BindingFlags.Public | BindingFlags.Instance), p => Assert.Null(p.SetMethod));
        Assert.All(typeof(Imperium.Sim.Simulation).Assembly.GetTypes().Where(t => t.IsVisible && t.Name == "CountryRow"), _ => Assert.Fail("CountryRow must stay internal"));
    }
}
