#:project ../src/AEAssist4.Jobs/AEAssist4.Jobs.csproj
#:property Platform=x64
#:property UseAppHost=false
#:property PublishAot=false
#:property JsonSerializerIsReflectionEnabledByDefault=true
#:property OutputType=Exe

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;

if (args.Length == 0 || args.Contains("--help", StringComparer.OrdinalIgnoreCase) || args.Contains("-h", StringComparer.OrdinalIgnoreCase))
{
    Console.Error.WriteLine("Usage: dotnet run tools/dump-job-model.cs -- (<JobName> | --all) [--level <byte>] | --list");
    return 2;
}

if (args.Contains("--list", StringComparer.OrdinalIgnoreCase))
{
    var list = JobCatalog.All
        .Select(j => new
        {
            id = j.Id,
            job = j.Job.ToString(),
            gaugeKind = j.GaugeKind.ToString(),
            factsHash = j.FactsHash,
            actionCount = j.World.Actions.Count,
            hasSimulationHooks = j.World.SimulationHooks is not null,
        });
    Console.WriteLine(JsonSerializer.Serialize(list, CreateJsonOptions()));
    return 0;
}

string? targetJob = null;
var dumpAll = false;
byte level = 100;

for (var i = 0; i < args.Length; i++)
{
    var arg = args[i];
    if (string.Equals(arg, "--all", StringComparison.OrdinalIgnoreCase))
    {
        dumpAll = true;
    }
    else if (string.Equals(arg, "--level", StringComparison.OrdinalIgnoreCase))
    {
        if (i + 1 >= args.Length || !byte.TryParse(args[i + 1], NumberStyles.Integer, CultureInfo.InvariantCulture, out level))
        {
            Console.Error.WriteLine("error: --level requires a valid byte (1-100).");
            return 2;
        }
        i++;
    }
    else if (!arg.StartsWith("--", StringComparison.Ordinal) && targetJob is null)
    {
        targetJob = arg;
    }
}

if (dumpAll)
{
    var allPayloads = JobCatalog.All
        .OrderBy(j => j.Job.ToString(), StringComparer.Ordinal)
        .Select(j => BuildJobPayload(j, level))
        .ToArray();
    Console.WriteLine(JsonSerializer.Serialize(allPayloads, CreateJsonOptions()));
    return 0;
}

if (string.IsNullOrWhiteSpace(targetJob))
{
    Console.Error.WriteLine("error: job name or --all is required.");
    return 2;
}

var jobDef = JobCatalog.All.FirstOrDefault(j =>
    string.Equals(j.Id, targetJob, StringComparison.OrdinalIgnoreCase)
    || string.Equals(j.Job.ToString(), targetJob, StringComparison.OrdinalIgnoreCase));

if (jobDef is null)
{
    Console.Error.WriteLine($"error: unknown job '{targetJob}'. Available: {string.Join(", ", JobCatalog.All.Select(j => j.Job.ToString()))}");
    return 2;
}

Console.WriteLine(JsonSerializer.Serialize(BuildJobPayload(jobDef, level), CreateJsonOptions()));
return 0;

static object BuildJobPayload(IJobDefinition jobDef, byte level)
{
    var jobNs = jobDef.GetType().Namespace;
    var jobsAssembly = typeof(JobCatalog).Assembly;

    var nsTypes = jobsAssembly.GetTypes()
        .Where(t => string.Equals(t.Namespace, jobNs, StringComparison.Ordinal))
        .OrderBy(t => t.Name, StringComparer.Ordinal)
        .ToArray();

    var catalogEntries = new List<object>();
    var seenCatalog = new HashSet<string>(StringComparer.Ordinal);
    var actionSymbols = new Dictionary<uint, List<string>>();
    var statusSymbols = new Dictionary<uint, List<string>>();
    var actionConsts = new List<(string Type, string Name, uint Id)>();
    var statusConsts = new List<(string Type, string Name, uint Id)>();

    foreach (var type in nsTypes)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly;

        foreach (var field in type.GetFields(flags))
        {
            if (field.FieldType == typeof(ActionCatalog) && field.GetValue(null) is ActionCatalog cat)
            {
                foreach (var entry in cat.Entries)
                {
                    if (!seenCatalog.Add(entry.Key.Value))
                        continue;

                    catalogEntries.Add(new
                    {
                        key = entry.Key.Value,
                        kind = entry.Kind.ToString(),
                        canonicalId = entry.CanonicalId,
                        targetCompatibility = entry.TargetCompatibility.ToString(),
                        requiresReplacementResolution = entry.RequiresReplacementResolution,
                        requiresExactActionId = entry.RequiresExactActionId,
                        startsBurst = entry.StartsBurst,
                        isOffensiveAoe = entry.IsOffensiveAoe,
                        aoeReplacementId = entry.AoeReplacementId,
                    });
                }
            }
            else if (field.IsLiteral && !field.IsInitOnly && field.FieldType == typeof(uint))
            {
                var val = (uint)field.GetRawConstantValue()!;
                var name = field.Name;
                var typeName = type.Name;
                if (name.EndsWith("Status", StringComparison.Ordinal)
                    || name.EndsWith("StatusId", StringComparison.Ordinal)
                    || typeName.Contains("StatusIds", StringComparison.Ordinal))
                {
                    AddSymbol(statusSymbols, val, name);
                    statusConsts.Add((typeName, name, val));
                }
                else if ((name.EndsWith("Id", StringComparison.Ordinal)
                        && !name.EndsWith("ItemId", StringComparison.Ordinal)
                        && !name.StartsWith("Max", StringComparison.Ordinal)
                        && !name.StartsWith("Min", StringComparison.Ordinal))
                    || typeName.Contains("ActionIds", StringComparison.Ordinal))
                {
                    AddSymbol(actionSymbols, val, name);
                    actionConsts.Add((typeName, name, val));
                }
            }
        }

        foreach (var prop in type.GetProperties(flags))
        {
            if (prop.PropertyType == typeof(ActionCatalog) && prop.GetIndexParameters().Length == 0 && prop.GetValue(null) is ActionCatalog cat)
            {
                foreach (var entry in cat.Entries)
                {
                    if (!seenCatalog.Add(entry.Key.Value))
                        continue;

                    catalogEntries.Add(new
                    {
                        key = entry.Key.Value,
                        kind = entry.Kind.ToString(),
                        canonicalId = entry.CanonicalId,
                        targetCompatibility = entry.TargetCompatibility.ToString(),
                        requiresReplacementResolution = entry.RequiresReplacementResolution,
                        requiresExactActionId = entry.RequiresExactActionId,
                        startsBurst = entry.StartsBurst,
                        isOffensiveAoe = entry.IsOffensiveAoe,
                        aoeReplacementId = entry.AoeReplacementId,
                    });
                }
            }
        }
    }

    var world = jobDef.World;
    var actions = world.ActionsForLevel(level);

    return new
    {
        id = jobDef.Id,
        job = jobDef.Job.ToString(),
        gaugeKind = jobDef.GaugeKind.ToString(),
        factsHash = jobDef.FactsHash,
        level,
        hasSimulationHooks = world.SimulationHooks is not null,
        simulationHooksType = world.SimulationHooks?.GetType().Name,
        potion = world.Potion,
        catalog = catalogEntries,
        actions,
        damageModifiers = world.DamageModifiers,
        rateModifiers = world.RateModifiers,
        gaugeRules = world.GaugeRules,
        potencyScalings = world.PotencyScalings,
        linearPotencyScalings = world.LinearPotencyScalings,
        hitScalings = world.HitScalings,
        customGaugeFields = world.CustomGaugeFields,
        symbols = new
        {
            actions = actionSymbols.OrderBy(kv => kv.Key).ToDictionary(kv => kv.Key.ToString(CultureInfo.InvariantCulture), kv => kv.Value),
            statuses = statusSymbols.OrderBy(kv => kv.Key).ToDictionary(kv => kv.Key.ToString(CultureInfo.InvariantCulture), kv => kv.Value),
        },
        actionConsts = actionConsts
            .OrderBy(c => c.Id)
            .ThenBy(c => c.Type, StringComparer.Ordinal)
            .ThenBy(c => c.Name, StringComparer.Ordinal)
            .Select(c => new { type = c.Type, name = c.Name, id = c.Id })
            .ToArray(),
        statusConsts = statusConsts
            .OrderBy(c => c.Id)
            .ThenBy(c => c.Type, StringComparer.Ordinal)
            .ThenBy(c => c.Name, StringComparer.Ordinal)
            .Select(c => new { type = c.Type, name = c.Name, id = c.Id })
            .ToArray(),
    };
}

static void AddSymbol(Dictionary<uint, List<string>> map, uint id, string name)
{
    if (!map.TryGetValue(id, out var list))
    {
        list = [];
        map[id] = list;
    }
    if (!list.Contains(name, StringComparer.Ordinal))
        list.Add(name);
}

static JsonSerializerOptions CreateJsonOptions()
{
    var opts = new JsonSerializerOptions
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };
    opts.Converters.Add(new JsonStringEnumConverter());
    return opts;
}
