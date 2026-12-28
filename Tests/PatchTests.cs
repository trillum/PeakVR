using System;
using System.IO;
using System.Linq;
using Mono.Cecil;

namespace PeakVR.Tests;

/// <summary>
/// Checks the built mod against PEAK's own code in Libs: that everything it uses is really there, and that every patch
/// fits the method it's for. The compiler can't see either, because it works from copies with everything made public.
/// </summary>
public static class PatchTests
{
    private static readonly string[] HarmonyNames = { "__instance", "__result", "__state", "__exception", "__originalMethod", "__args", "instructions" };

    public static void Run(Tester test)
    {
        string repo = FindRepo();
        string built = new[] { "Release", "Debug" }.Select(c => Path.Combine(repo, "PeakVR", "bin", c, "netstandard2.1", "PeakVR.dll"))
            .Where(File.Exists).OrderByDescending(File.GetLastWriteTimeUtc).FirstOrDefault();
        test.Check("the mod has been built", built != null, built == null ? "build the PeakVR project first" : Path.GetRelativePath(repo, built));
        if (built == null)
            return;

        var resolver = new DefaultAssemblyResolver();
        foreach (string folder in new[] { "Libs", Path.Combine("Libs", "Bepinex"), Path.Combine("Libs", "VRl") })
            resolver.AddSearchDirectory(Path.Combine(repo, folder));
        using ModuleDefinition mod = ModuleDefinition.ReadModule(built, new ReaderParameters { AssemblyResolver = resolver });

        int members = 0, missing = 0;
        foreach (MemberReference member in mod.GetMemberReferences())
        {
            members++;
            string problem = Problem(member);
            if (problem == null)
                continue;
            missing++;
            Console.WriteLine($"        {member.FullName}: {problem}");
        }
        test.Check("everything the mod uses is in the game", members > 500 && missing == 0, $"{members} looked up, {missing} missing");

        int patches = 0, broken = 0;
        foreach (TypeDefinition type in mod.GetTypes().Where(t => IsPatch(t)))
        {
            foreach (MethodDefinition patch in type.Methods.Where(m => m.Name is "Prefix" or "Postfix" or "Finalizer" || Has(m, "HarmonyPrefix") || Has(m, "HarmonyPostfix")))
            {
                patches++;
                string problem = Problem(type, patch);
                if (problem == null)
                    continue;
                broken++;
                Console.WriteLine($"        {type.Name}.{patch.Name}: {problem}");
            }
        }
        test.Check("every patch fits the method it's for", patches > 20 && broken == 0, $"{patches} checked, {broken} broken");
    }

    private static string Problem(MemberReference member)
    {
        try
        {
            object found = member switch
            {
                MethodReference method => method.Resolve(),
                FieldReference field => field.Resolve(),
                _ => member
            };
            return found == null ? "missing" : null;
        }
        catch (AssemblyResolutionException e)
        {
            return e.Message;
        }
    }

    private static string Problem(TypeDefinition type, MethodDefinition patch)
    {
        TypeReference target = null;
        string name = null;
        foreach (CustomAttributeArgument argument in type.CustomAttributes.Concat(patch.CustomAttributes)
                     .Where(a => a.AttributeType.Name.StartsWith("Harmony")).SelectMany(a => a.ConstructorArguments))
        {
            target = argument.Value as TypeReference ?? target;
            name = argument.Value as string ?? name;
        }
        // Patches with a list of targets look those up when the game starts, and skip any that are gone.
        if (target == null)
            return type.Methods.Any(m => m.Name is "TargetMethods" or "TargetMethod") ? null : "has no target";

        MethodDefinition[] matches = target.Resolve().Methods.Where(m => m.Name == name).ToArray();
        if (matches.Length != 1)
            return $"{matches.Length} methods are called {target.Name}.{name}";

        foreach (ParameterDefinition parameter in patch.Parameters)
        {
            string given = parameter.ParameterType.FullName.TrimEnd('&');
            if (parameter.Name == "__result" && given != matches[0].ReturnType.FullName)
                return $"the result is a {matches[0].ReturnType.FullName}";
            if (HarmonyNames.Contains(parameter.Name))
                continue;
            ParameterDefinition real = matches[0].Parameters.FirstOrDefault(p => p.Name == parameter.Name);
            if (real == null)
                return $"{target.Name}.{name} has no {parameter.Name}";
            if (real.ParameterType.FullName.TrimEnd('&') != given)
                return $"{parameter.Name} is a {real.ParameterType.FullName}";
        }
        return null;
    }

    private static bool IsPatch(TypeDefinition type) => type.CustomAttributes.Any(a => a.AttributeType.Name == "HarmonyPatch");
    private static bool Has(MethodDefinition method, string attribute) => method.CustomAttributes.Any(a => a.AttributeType.Name == attribute);

    private static string FindRepo()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "PeakVR.sln")))
            folder = folder.Parent;
        return folder?.FullName ?? throw new DirectoryNotFoundException("The tests have to run from inside the PeakVR repository.");
    }
}
