#:project ../src/AEAssist4.Jobs/AEAssist4.Jobs.csproj
#:property Platform=x64
#:property UseAppHost=false
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true
#:property OutputType=Exe

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using AEAssist4.Jobs;

var apply = args.Contains("--apply", StringComparer.OrdinalIgnoreCase);
var check = args.Contains("--check", StringComparer.OrdinalIgnoreCase) || !apply;

var jobsRoot = Path.GetFullPath("src/AEAssist4.Jobs");
if (!Directory.Exists(jobsRoot))
{
    Console.Error.WriteLine($"error: expected directory not found: {jobsRoot}");
    return 2;
}

var asm = typeof(JobCatalog).Assembly;
var factsTypes = asm.GetTypes()
    .Where(t => t.IsClass && t.IsAbstract && t.IsSealed && t.Name.EndsWith("JobFacts", StringComparison.Ordinal))
    .OrderBy(t => t.FullName, StringComparer.Ordinal)
    .ToArray();

var mismatches = 0;
var updated = 0;
var checkedCount = 0;

foreach (var type in factsTypes)
{
    var compute = type.GetMethod(
        "ComputeFactsHash",
        BindingFlags.Public | BindingFlags.Static,
        binder: null,
        types: Type.EmptyTypes,
        modifiers: null);
    var hashField = type.GetField("FactsHash", BindingFlags.Public | BindingFlags.Static);

    if (compute is null || hashField is null || hashField.FieldType != typeof(string))
        continue;

    checkedCount++;
    var current = (string?)hashField.GetRawConstantValue() ?? string.Empty;
    var computed = (string?)compute.Invoke(null, null) ?? string.Empty;

    if (string.Equals(current, computed, StringComparison.Ordinal))
    {
        Console.WriteLine($"[OK]   {type.Name}: {computed}");
        continue;
    }

    mismatches++;
    Console.WriteLine($"[DIFF] {type.Name}: current={current} computed={computed}");

    if (apply)
    {
        var nsParts = (type.Namespace ?? string.Empty).Split('.');
        var jobFolder = nsParts.Length >= 3 ? nsParts[2] : type.Name.Replace("JobFacts", string.Empty, StringComparison.Ordinal);
        var csPath = Path.Combine(jobsRoot, jobFolder, $"{type.Name}.cs");
        if (!File.Exists(csPath))
        {
            Console.Error.WriteLine($"error: file not found for {type.Name}: {csPath}");
            return 1;
        }

        var content = File.ReadAllText(csPath);
        var pattern = new Regex(@"public\s+const\s+string\s+FactsHash\s*=\s*""[0-9a-fA-F]*""\s*;");
        if (!pattern.IsMatch(content))
        {
            Console.Error.WriteLine($"error: could not locate FactsHash constant in {csPath}");
            return 1;
        }

        var nextContent = pattern.Replace(content, $"public const string FactsHash = \"{computed}\";", 1);
        File.WriteAllText(csPath, nextContent);
        updated++;
        Console.WriteLine($"       -> updated {Path.GetRelativePath(Directory.GetCurrentDirectory(), csPath)}");
    }
}

Console.WriteLine($"Summary: checked={checkedCount}, mismatches={mismatches}, updated={updated}");
return !apply && mismatches > 0 ? 1 : 0;
