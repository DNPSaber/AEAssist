using System.Globalization;
using AEAssist4.CombatRoutine;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Timeline.Scripting;
using AEAssist4.Timeline.Validator.Generation.Job;

namespace AEAssist4.Timeline.Validator.Validation;

/// <summary>
/// L3 校验器（ACR 能力绑定与静态 CD 推演）：
/// 1. 对照 <see cref="AcrCapabilityManifest"/> 与 <see cref="CommandSpec"/> 校验全部监听链直连及
///    <c>Run</c>/<c>Poll</c> 传递副作用中的命令/参数规格、设置变更键、热键键、确认动作键与命名事实；
/// 2. 在 <see cref="TimelinePhaseGraph"/> 全路径最短时间下校验所有减伤与爆发药的 CD 可达性（含乱序池双向、多充能与互斥组）；
/// 3. 检查机制种类（<c>effectiveAgainst</c>）与伤害属性（<c>damageType</c>）错配；
/// 4. 告警与不可选中/免疫停手窗严重重叠的爆发窗口。
/// </summary>
public static class TimelineL3Validator
{
    private const long DefaultPotionCooldownMs = 270_000;

    private static readonly Dictionary<string, (long CooldownMs, long DurationMs, string Scope, string[] EffectiveAgainst, string[] EffectiveDamageTypes, string? ExclusivityGroup, string? RecastGroup, int Charges)> BuiltInMitigations =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["mit.party.troubadour"] = (90_000, 15_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], "ranged-party-mit", null, 1),
            ["mit.party.natures_minne"] = (120_000, 15_000, "party", ["Bleed", "MultiHit", "Raidwide"], [], null, null, 1),
            ["mit.party.tactician"] = (90_000, 15_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], "ranged-party-mit", null, 1),
            ["mit.party.dismantle"] = (120_000, 10_000, "party", ["Raidwide", "MultiHit", "Bleed", "TankBuster", "Stack", "Spread"], [], null, null, 1),
            ["mit.party.reprisal"] = (60_000, 15_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], null, null, 1),
            ["mit.party.shake_it_off"] = (90_000, 30_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], "war-shake-personal", null, 1),
            ["mit.self.bloodwhetting"] = (25_000, 8_000, "self", ["TankBuster"], [], "war-shake-personal", "war-intuition", 1),
            ["mit.ally.nascent_flash"] = (25_000, 8_000, "ally", ["TankBuster"], [], null, "war-intuition", 1),
            ["mit.self.rampart"] = (90_000, 20_000, "self", ["TankBuster"], [], null, null, 1),
            ["mit.self.vengeance"] = (120_000, 15_000, "self", ["TankBuster"], [], "war-shake-personal", null, 1),
            ["mit.self.thrill"] = (90_000, 10_000, "self", ["TankBuster"], [], "war-shake-personal", null, 1),
            ["mit.self.holmgang"] = (240_000, 10_000, "self", ["TankBuster"], [], null, null, 1),
            ["mit.party.divine_veil"] = (90_000, 30_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], null, null, 1),
            ["mit.party.passage_of_arms"] = (120_000, 18_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack"], [], null, null, 1),
            ["mit.self.sheltron"] = (5_000, 8_000, "self", ["TankBuster"], [], null, null, 1),
            ["mit.self.sentinel"] = (120_000, 15_000, "self", ["TankBuster"], [], "pld-major-self", null, 1),
            ["mit.self.hallowed_ground"] = (420_000, 10_000, "self", ["TankBuster"], [], "pld-major-self", null, 1),
            ["mit.ally.intervention"] = (10_000, 8_000, "ally", ["TankBuster"], [], null, null, 1),
            ["mit.ally.cover"] = (120_000, 12_000, "ally", ["TankBuster"], [], null, null, 1),
            ["mit.party.temperance"] = (120_000, 20_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], null, null, 1),
            ["mit.party.liturgy"] = (180_000, 20_000, "party", ["MultiHit", "Bleed", "Raidwide"], [], null, null, 1),
            ["mit.party.plenary"] = (60_000, 10_000, "party", ["Raidwide", "MultiHit", "Stack", "Spread"], [], null, null, 1),
            ["mit.ally.aquaveil"] = (60_000, 8_000, "ally", ["TankBuster"], [], null, null, 1),
            ["mit.ally.benison"] = (30_000, 15_000, "ally", ["TankBuster"], [], null, null, 2),
            ["mit.party.collective_unconscious"] = (60_000, 10_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], null, null, 1),
            ["mit.party.neutral_sect"] = (120_000, 20_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], null, null, 1),
            ["mit.party.macrocosmos"] = (180_000, 15_000, "party", ["MultiHit", "Bleed", "Raidwide"], [], null, null, 1),
            ["mit.party.earthly_star"] = (60_000, 20_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], null, null, 1),
            ["mit.ally.exaltation"] = (60_000, 8_000, "ally", ["TankBuster"], [], null, null, 1),
            ["mit.ally.celestial_intersection"] = (30_000, 30_000, "ally", ["TankBuster"], [], null, null, 2),
            ["mit.party.sacred_soil"] = (30_000, 15_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], null, null, 1),
            ["mit.party.fey_illumination"] = (120_000, 20_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], null, null, 1),
            ["mit.party.seraph"] = (120_000, 30_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], null, null, 1),
            ["mit.party.seraphism"] = (180_000, 20_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], null, null, 1),
            ["mit.party.expedient"] = (120_000, 20_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], null, null, 1),
            ["mit.ally.excogitation"] = (45_000, 45_000, "ally", ["TankBuster"], [], null, null, 1),
            ["mit.ally.protraction"] = (60_000, 10_000, "ally", ["TankBuster"], [], null, null, 1),
            ["mit.party.kerachole"] = (30_000, 15_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], null, null, 1),
            ["mit.party.holos"] = (120_000, 20_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], null, null, 1),
            ["mit.party.panhaima"] = (120_000, 15_000, "party", ["MultiHit", "Bleed", "Raidwide", "Spread"], [], null, null, 1),
            ["mit.party.philosophia"] = (180_000, 20_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], null, null, 1),
            ["mit.ally.taurochole"] = (45_000, 15_000, "ally", ["TankBuster"], [], null, null, 1),
            ["mit.ally.haima"] = (120_000, 15_000, "ally", ["TankBuster"], [], null, null, 1),
            ["mit.ally.krasis"] = (60_000, 10_000, "ally", ["TankBuster"], [], null, null, 1),
            ["util.anti_kb"] = (120_000, 6_000, "self", ["Knockback"], [], null, null, 1),
            ["mit.party.feint"] = (90_000, 15_000, "party", ["Raidwide", "MultiHit", "TankBuster", "Stack", "Spread"], ["Physical"], null, null, 1),
            ["mit.party.addle"] = (90_000, 15_000, "party", ["Raidwide", "MultiHit", "TankBuster", "Stack", "Spread"], ["Magical"], null, null, 1),
            ["mit.self.manaward"] = (120_000, 20_000, "self", ["TankBuster", "Raidwide", "Stack", "Spread", "MultiHit"], [], null, null, 1),
            ["mit.self.tengentsu"] = (15_000, 4_000, "self", ["TankBuster", "Raidwide", "Stack", "Spread", "MultiHit"], [], null, null, 1),
            ["mit.self.dark_mind"] = (60_000, 10_000, "self", ["TankBuster", "Raidwide"], ["Magical"], null, null, 1),
            ["mit.self.camouflage"] = (90_000, 20_000, "self", ["TankBuster"], ["Physical"], null, null, 1),
            ["mit.self.bulwark"] = (90_000, 10_000, "self", ["TankBuster"], ["Physical"], null, null, 1),
            // Dark Knight
            ["mit.party.dark_missionary"] = (90_000, 15_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], ["Magical"], null, null, 1),
            ["mit.self.blackest_night"] = (15_000, 7_000, "self", ["TankBuster"], [], null, "drk-tbn", 1),
            ["mit.ally.blackest_night"] = (15_000, 7_000, "ally", ["TankBuster"], [], null, "drk-tbn", 1),
            ["mit.self.oblation"] = (60_000, 10_000, "self", ["TankBuster"], [], null, "drk-oblation", 2),
            ["mit.ally.oblation"] = (60_000, 10_000, "ally", ["TankBuster"], [], null, "drk-oblation", 2),
            ["mit.self.shadow_wall"] = (120_000, 15_000, "self", ["TankBuster"], [], null, null, 1),
            ["mit.self.living_dead"] = (300_000, 10_000, "self", ["TankBuster"], [], null, null, 1),
            // Gunbreaker
            ["mit.party.heart_of_light"] = (90_000, 15_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], ["Magical"], null, null, 1),
            ["mit.self.heart_of_corundum"] = (25_000, 8_000, "self", ["TankBuster"], [], null, "gnb-hoc", 1),
            ["mit.ally.heart_of_corundum"] = (25_000, 8_000, "ally", ["TankBuster"], [], null, "gnb-hoc", 1),
            ["mit.self.aurora"] = (60_000, 18_000, "self", ["TankBuster"], [], null, "gnb-aurora", 2),
            ["mit.ally.aurora"] = (60_000, 18_000, "ally", ["TankBuster"], [], null, "gnb-aurora", 2),
            ["mit.self.nebula"] = (120_000, 15_000, "self", ["TankBuster"], [], null, null, 1),
            ["mit.self.superbolide"] = (360_000, 10_000, "self", ["TankBuster"], [], null, null, 1),
            // Dancer
            ["mit.party.shield_samba"] = (90_000, 15_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], "ranged-party-mit", null, 1),
            ["mit.party.curing_waltz"] = (60_000, 1_000, "party", ["MultiHit", "Bleed", "Raidwide", "Stack"], [], null, null, 1),
            ["mit.party.improvisation"] = (120_000, 15_000, "party", ["Bleed", "MultiHit", "Raidwide"], [], null, null, 1),
            // Melee
            ["mit.party.mantra"] = (90_000, 15_000, "party", ["Bleed", "MultiHit", "Raidwide", "Stack"], [], null, null, 1),
            ["mit.self.riddle_of_earth"] = (120_000, 10_000, "self", ["TankBuster", "Raidwide", "MultiHit", "Stack", "Spread"], [], null, null, 1),
            ["mit.self.shade_shift"] = (120_000, 20_000, "self", ["TankBuster", "Raidwide", "MultiHit", "Stack", "Spread"], [], null, null, 1),
            ["mit.self.arcane_crest"] = (30_000, 5_000, "self", ["Raidwide", "MultiHit", "Stack", "Spread", "TankBuster"], [], null, null, 1),
            // Caster
            ["mit.party.magick_barrier"] = (120_000, 10_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], ["Magical"], null, null, 1),
            ["mit.self.radiant_aegis"] = (60_000, 30_000, "self", ["TankBuster", "Raidwide", "MultiHit", "Stack", "Spread"], [], null, null, 2),
            ["mit.party.tempera_grassa"] = (120_000, 10_000, "party", ["Raidwide", "MultiHit", "Bleed", "Stack", "Spread"], [], null, "pct-tempera", 1),
            ["mit.self.tempera_coat"] = (120_000, 10_000, "self", ["TankBuster", "Raidwide", "MultiHit", "Stack", "Spread"], [], null, "pct-tempera", 1),
        };

    /// <summary>查询给定命令的已知冷却时间（毫秒）。</summary>
    internal static long? ResolveCooldownMs(string command, JobProfileDocument? profile)
        => ResolveMitigationMetadata(command, profile)?.CooldownMs;

    /// <summary>查询给定命令的共享复唱组标识（用于生成器避开同复唱组技能叠加）。</summary>
    internal static string? ResolveRecastGroup(string command)
        => BuiltInMitigations.TryGetValue(command, out var b) ? b.RecastGroup : null;

    /// <summary>执行 L3 能力绑定与静态 CD 推演校验。</summary>
    public static List<ValidationFinding> Validate(
        ParsedValidationContext context,
        TimelinePublication? publication,
        AcrCapabilityManifest? manifest,
        JobProfileDocument? explicitProfile,
        string? jobOrigin,
        IReadOnlyDictionary<string, CommandSpec>? commandSpecs = null)
    {
        var findings = new List<ValidationFinding>();
        if (context.JobRoot is null || string.IsNullOrWhiteSpace(context.AcrId))
            return findings;

        var origin = jobOrigin ?? "<job>";
        var acrId = context.AcrId!;

        if (manifest is null)
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L3,
                ValidationSeverity.Error,
                "L3-MISSING-CAPABILITY-MANIFEST",
                $"No AcrCapabilityManifest could be resolved for acrId '{acrId}'. Supply --capabilities or --acr-dir.",
                origin,
                new Dictionary<string, string>(StringComparer.Ordinal) { ["acrId"] = acrId }));
            return findings;
        }

        if (!string.Equals(manifest.AcrId, acrId, StringComparison.Ordinal))
        {
            findings.Add(new ValidationFinding(
                ValidationLevel.L3,
                ValidationSeverity.Error,
                "L3-CAPABILITY-ACRID-MISMATCH",
                $"Capability manifest acrId '{manifest.AcrId}' does not match timeline acrId '{acrId}'.",
                origin));
        }

        CompiledTimelineScript? standaloneCompiled = null;
        string? standaloneCacheDir = null;
        var effectiveContext = context;
        try
        {
            if (!context.ScriptCompileAttempted && context.ResolvedScriptSources.Count > 0)
            {
                standaloneCacheDir = Path.Combine(Path.GetTempPath(), "ae-l3-cache-" + Guid.NewGuid().ToString("N"));
                effectiveContext = TimelineValidatorRunner.CompileAndExtractContext(context, standaloneCacheDir, compiledOverride: null);
                standaloneCompiled = effectiveContext.CompiledScript;
            }

            var jobPlan = publication?.JobPlan ?? effectiveContext.JobPlan;
            if (jobPlan is null)
                return findings;

            // 1. 能力清单与命令参数规格引用校验（直接监听 + 回调传递副作用）。
            ValidateCapabilityBindings(jobPlan, manifest, commandSpecs, findings);

            // 2. 减伤与爆发药 CD 可达性、互斥组、机制种类/伤害属性匹配及爆发停手重叠检查。
            var profile = explicitProfile ?? TryLoadDefaultProfile(acrId);
            var schedule = publication?.Schedule ?? effectiveContext.Schedule;
            if (schedule is not null)
            {
                ValidateMitigationPlan(jobPlan, schedule, profile, findings);
                ValidatePotionCooldowns(jobPlan, schedule, profile, findings);
                ValidateBurstDowntimeOverlap(jobPlan, schedule, findings);
            }

            return findings;
        }
        finally
        {
            standaloneCompiled?.Dispose();
            if (standaloneCacheDir is not null && Directory.Exists(standaloneCacheDir))
            {
                try { Directory.Delete(standaloneCacheDir, recursive: true); }
                catch { }
            }
        }
    }

    private static void ValidateCapabilityBindings(
        TimelineCompiledJobPlan plan,
        AcrCapabilityManifest manifest,
        IReadOnlyDictionary<string, CommandSpec>? commandSpecs,
        List<ValidationFinding> findings)
    {
        var mutationKeys = new HashSet<string>(manifest.MutationKeys, StringComparer.Ordinal);
        mutationKeys.Add(FrameworkBurst.Enable);
        mutationKeys.Add(FrameworkBurst.Disable);
        mutationKeys.Add(FrameworkInterrupt.Enable);
        mutationKeys.Add(FrameworkInterrupt.Disable);
        mutationKeys.Add(FrameworkAoe.Enable);
        mutationKeys.Add(FrameworkAoe.Disable);
        var commandNames = new HashSet<string>(manifest.CommandNames, StringComparer.Ordinal);
        foreach (var hostCmd in FrameworkHostCommands.All)
            commandNames.Add(hostCmd);
        var hotkeyKeys = new HashSet<string>(manifest.HotkeyKeys, StringComparer.Ordinal);
        var actionKeys = new HashSet<string>(manifest.ActionKeys, StringComparer.Ordinal);
        var factNames = new HashSet<string>(manifest.FactNames, StringComparer.Ordinal);

        foreach (var watch in plan.Watches)
        {
            var watchLoc = FormatLocation(watch.SourceSpan);

            switch (watch.ActionKind)
            {
                case TimelineWatchActionKind.Command:
                {
                    var cmdName = watch.CommandName ?? string.Empty;
                    if (!commandNames.Contains(cmdName))
                    {
                        findings.Add(new ValidationFinding(
                            ValidationLevel.L3,
                            ValidationSeverity.Error,
                            "L3-UNKNOWN-COMMAND",
                            $"Timeline watch references undeclared command '{cmdName}'.",
                            watchLoc,
                            new Dictionary<string, string>(StringComparer.Ordinal) { ["acrId"] = manifest.AcrId, ["key"] = cmdName }));
                    }
                    else if (ResolveCommandSpec(cmdName, commandSpecs) is { } spec)
                    {
                        ValidateDirectCommandArgs(cmdName, spec, watch.CommandArgs, watchLoc, findings);
                    }

                    if (watch.ConfirmActionKey is not null
                        && FrameworkHostCommands.IsCommand(cmdName)
                        && !FrameworkHostCommands.ProducesActionAttempt(cmdName))
                    {
                        findings.Add(new ValidationFinding(
                            ValidationLevel.L3,
                            ValidationSeverity.Error,
                            "L3-HOST-COMMAND-CONFIRM",
                            $"Timeline host command '{cmdName}' does not produce an action attempt and cannot use Confirm.",
                            watchLoc,
                            new Dictionary<string, string>(StringComparer.Ordinal) { ["acrId"] = manifest.AcrId, ["key"] = cmdName }));
                    }

                    if (watch.ConfirmActionKey is { } confirmKey && !actionKeys.Contains(confirmKey))
                    {
                        findings.Add(new ValidationFinding(
                            ValidationLevel.L3,
                            ValidationSeverity.Error,
                            "L3-UNKNOWN-ACTION",
                            $"Timeline confirmation references undeclared actionKey '{confirmKey}'.",
                            watchLoc,
                            new Dictionary<string, string>(StringComparer.Ordinal) { ["acrId"] = manifest.AcrId, ["key"] = confirmKey }));
                    }
                    break;
                }

                case TimelineWatchActionKind.Mutation:
                {
                    var mutKey = watch.MutationKey ?? string.Empty;
                    if (!mutationKeys.Contains(mutKey))
                    {
                        findings.Add(new ValidationFinding(
                            ValidationLevel.L3,
                            ValidationSeverity.Error,
                            "L3-UNKNOWN-MUTATION",
                            $"Timeline watch references undeclared mutationKey '{mutKey}'.",
                            watchLoc,
                            new Dictionary<string, string>(StringComparer.Ordinal) { ["acrId"] = manifest.AcrId, ["key"] = mutKey }));
                    }
                    break;
                }

                case TimelineWatchActionKind.Hotkey:
                {
                    var hkKey = watch.HotkeyKey ?? string.Empty;
                    if (!hotkeyKeys.Contains(hkKey))
                    {
                        findings.Add(new ValidationFinding(
                            ValidationLevel.L3,
                            ValidationSeverity.Error,
                            "L3-UNKNOWN-HOTKEY",
                            $"Timeline watch references undeclared hotkeyKey '{hkKey}'.",
                            watchLoc,
                            new Dictionary<string, string>(StringComparer.Ordinal) { ["acrId"] = manifest.AcrId, ["key"] = hkKey }));
                    }
                    break;
                }
            }

            if (watch.HandlerEffects is { } effects)
            {
                var handlerLoc = FormatLocation(watch.HandlerMethodSpan ?? watch.SourceSpan);

                foreach (var cmd in effects.Commands)
                {
                    if (!commandNames.Contains(cmd.CommandName))
                    {
                        findings.Add(new ValidationFinding(
                            ValidationLevel.L3,
                            ValidationSeverity.Error,
                            "L3-UNKNOWN-COMMAND",
                            $"Timeline handler references undeclared command '{cmd.CommandName}'.",
                            handlerLoc,
                            new Dictionary<string, string>(StringComparer.Ordinal) { ["acrId"] = manifest.AcrId, ["key"] = cmd.CommandName }));
                    }
                    else if (ResolveCommandSpec(cmd.CommandName, commandSpecs) is { } spec)
                    {
                        ValidateExtractedCommandArgs(cmd.CommandName, spec, cmd.Args, handlerLoc, findings);
                    }
                }

                foreach (var mutKey in effects.Mutations)
                {
                    if (!mutationKeys.Contains(mutKey))
                    {
                        findings.Add(new ValidationFinding(
                            ValidationLevel.L3,
                            ValidationSeverity.Error,
                            "L3-UNKNOWN-MUTATION",
                            $"Timeline handler references undeclared mutationKey '{mutKey}'.",
                            handlerLoc,
                            new Dictionary<string, string>(StringComparer.Ordinal) { ["acrId"] = manifest.AcrId, ["key"] = mutKey }));
                    }
                }

                foreach (var hkKey in effects.Hotkeys)
                {
                    if (!hotkeyKeys.Contains(hkKey))
                    {
                        findings.Add(new ValidationFinding(
                            ValidationLevel.L3,
                            ValidationSeverity.Error,
                            "L3-UNKNOWN-HOTKEY",
                            $"Timeline handler references undeclared hotkeyKey '{hkKey}'.",
                            handlerLoc,
                            new Dictionary<string, string>(StringComparer.Ordinal) { ["acrId"] = manifest.AcrId, ["key"] = hkKey }));
                    }
                }

                foreach (var factName in effects.FactsRead)
                {
                    if (!factNames.Contains(factName))
                    {
                        findings.Add(new ValidationFinding(
                            ValidationLevel.L3,
                            ValidationSeverity.Error,
                            "L3-UNKNOWN-FACT",
                            $"Timeline handler references undeclared rotation fact '{factName}'.",
                            handlerLoc));
                    }
                }
            }
        }
    }

    private static CommandSpec? ResolveCommandSpec(
        string commandName,
        IReadOnlyDictionary<string, CommandSpec>? commandSpecs)
    {
        if (commandSpecs is not null && commandSpecs.TryGetValue(commandName, out var spec))
            return spec;
        return FrameworkHostCommands.TryGetSpec(commandName);
    }

    private static void ValidateDirectCommandArgs(
        string commandName,
        CommandSpec spec,
        IReadOnlyList<TimelineCommandArg> args,
        string location,
        List<ValidationFinding> findings)
    {
        var parameters = spec.Parameters;
        if (parameters is null || parameters.Count == 0)
        {
            if (args.Count > 0)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L3,
                    ValidationSeverity.Error,
                    "L3-INVALID-COMMAND-ARGS",
                    $"Timeline command '{commandName}' does not accept arguments (got '{args[0].Name}').",
                    location));
            }
            return;
        }

        var seen = new HashSet<string>(args.Count, StringComparer.Ordinal);
        foreach (var arg in args)
        {
            if (!seen.Add(arg.Name))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L3,
                    ValidationSeverity.Error,
                    "L3-INVALID-COMMAND-ARGS",
                    $"Timeline command '{commandName}' specifies duplicate argument '{arg.Name}'.",
                    location));
                continue;
            }

            var param = FindParameter(parameters, arg.Name);
            if (param is null)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L3,
                    ValidationSeverity.Error,
                    "L3-INVALID-COMMAND-ARGS",
                    $"Timeline command '{commandName}' references undeclared argument '{arg.Name}'.",
                    location));
                continue;
            }

            if (arg.Value.Kind != param.Kind)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L3,
                    ValidationSeverity.Error,
                    "L3-INVALID-COMMAND-ARGS",
                    $"Timeline command '{commandName}' argument '{arg.Name}' expected {param.Kind} but got {arg.Value.Kind}.",
                    location));
                continue;
            }

            if (param.AllowedValues is { Count: > 0 } allowed && arg.Value.Kind == TimelineValueKind.Utf8String)
            {
                var text = arg.Value.Utf8String;
                if (text is null || !allowed.Contains(text, StringComparer.Ordinal))
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L3,
                        ValidationSeverity.Error,
                        "L3-INVALID-COMMAND-ARGS",
                        $"Timeline command '{commandName}' argument '{arg.Name}' value '{text}' is not in AllowedValues.",
                        location));
                }
            }
        }

        foreach (var p in parameters)
        {
            if (p.Required && !seen.Contains(p.Name))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L3,
                    ValidationSeverity.Error,
                    "L3-INVALID-COMMAND-ARGS",
                    $"Timeline command '{commandName}' is missing required parameter '{p.Name}'.",
                    location));
            }
        }
    }

    private static void ValidateExtractedCommandArgs(
        string commandName,
        CommandSpec spec,
        IReadOnlyList<ExtractedCommandArg> args,
        string location,
        List<ValidationFinding> findings)
    {
        var parameters = spec.Parameters;
        if (parameters is null || parameters.Count == 0)
        {
            if (args.Count > 0)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L3,
                    ValidationSeverity.Error,
                    "L3-INVALID-COMMAND-ARGS",
                    $"Timeline handler command '{commandName}' does not accept arguments (got '{args[0].Name}').",
                    location));
            }
            return;
        }

        var seen = new HashSet<string>(args.Count, StringComparer.Ordinal);
        foreach (var arg in args)
        {
            seen.Add(arg.Name);
            var param = FindParameter(parameters, arg.Name);
            if (param is null)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L3,
                    ValidationSeverity.Error,
                    "L3-INVALID-COMMAND-ARGS",
                    $"Timeline handler command '{commandName}' references undeclared argument '{arg.Name}'.",
                    location));
                continue;
            }

            if (arg.Kind is { } kind && kind != param.Kind)
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L3,
                    ValidationSeverity.Error,
                    "L3-INVALID-COMMAND-ARGS",
                    $"Timeline handler command '{commandName}' argument '{arg.Name}' expected {param.Kind} but got {kind}.",
                    location));
            }

            if (param.AllowedValues is { Count: > 0 } allowed
                && param.Kind == TimelineValueKind.Utf8String
                && arg.ConstantValueDisplay is { } text
                && !allowed.Contains(text, StringComparer.Ordinal))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L3,
                    ValidationSeverity.Error,
                    "L3-INVALID-COMMAND-ARGS",
                    $"Timeline handler command '{commandName}' argument '{arg.Name}' value '{text}' is not in AllowedValues.",
                    location));
            }
        }

        foreach (var p in parameters)
        {
            if (p.Required && !seen.Contains(p.Name))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L3,
                    ValidationSeverity.Error,
                    "L3-INVALID-COMMAND-ARGS",
                    $"Timeline handler command '{commandName}' is missing required parameter '{p.Name}'.",
                    location));
            }
        }
    }

    private static CommandParameterSpec? FindParameter(IReadOnlyList<CommandParameterSpec> parameters, string name)
    {
        for (var i = 0; i < parameters.Count; i++)
        {
            if (string.Equals(parameters[i].Name, name, StringComparison.Ordinal))
                return parameters[i];
        }
        return null;
    }

    private static void ValidateMitigationPlan(
        TimelineCompiledJobPlan plan,
        TimelineSchedule schedule,
        JobProfileDocument? profile,
        List<ValidationFinding> findings)
    {
        var eventLookup = BuildEventLookup(schedule);
        var navigator = JobTimelineGenerator.PhaseGraphNavigator.Build(schedule);
        var monotonicFalseFlags = ComputeMonotonicFalseFlags(plan);
        var entries = new List<ResolvedMitigationUse>();

        foreach (var watch in plan.Watches)
        {
            if (watch.Kind is not (TimelineWatchKind.Mechanic or TimelineWatchKind.PhaseTime))
                continue;

            string? phaseId;
            long triggerOffsetMs;
            string eventId;
            TimelineEncounterEvent? matchedEvent = null;

            if (watch.Kind == TimelineWatchKind.Mechanic)
            {
                if (watch.TriggerOffsetMs is not { } trig)
                    continue;

                eventId = watch.ResolvedEventId ?? watch.RequestedEventId ?? $"watch#{watch.Index}";
                phaseId = NormalizePhaseForNavigator(watch.ResolvedPhaseId ?? watch.PhaseId, schedule);
                triggerOffsetMs = trig;
                if (watch.ResolvedEventId is { } resId && eventLookup.TryGetValue(resId, out var pair))
                    matchedEvent = pair.Event;
            }
            else
            {
                phaseId = NormalizePhaseForNavigator(watch.PhaseId, schedule);
                triggerOffsetMs = watch.OffsetMs;
                matchedEvent = TryMatchWindowEvent(eventLookup, phaseId, triggerOffsetMs, triggerOffsetMs + watch.WindowMs);
                eventId = matchedEvent?.Id ?? $"phaseTime@{triggerOffsetMs}ms";
            }

            if (watch.ActionKind is TimelineWatchActionKind.Command or TimelineWatchActionKind.Mutation or TimelineWatchActionKind.Hotkey)
            {
                var cmd = watch.ActionKind switch
                {
                    TimelineWatchActionKind.Command => watch.CommandName,
                    TimelineWatchActionKind.Mutation => watch.MutationKey,
                    TimelineWatchActionKind.Hotkey => watch.HotkeyKey,
                    _ => null,
                };
                if (!string.IsNullOrWhiteSpace(cmd))
                {
                    var meta = ResolveMitigationMetadata(cmd!, profile);
                    var loc = FormatLocation(watch.SourceSpan);
                    if (matchedEvent is not null)
                        ValidateMitigationAgainstEvent(cmd!, meta, matchedEvent, eventId, loc, isConditional: false, findings);
                    if (meta is not null)
                        entries.Add(new ResolvedMitigationUse(entries.Count, eventId, phaseId, triggerOffsetMs, cmd!, meta, loc, IsConditional: false, [], watch.AllowedPositions));
                }
            }
            else if (watch.ActionKind is TimelineWatchActionKind.Run or TimelineWatchActionKind.Poll
                     && watch.HandlerEffects is { Commands.Count: > 0 } fx)
            {
                var loc = FormatLocation(watch.HandlerMethodSpan ?? watch.SourceSpan);
                var guardFlags = FilterMonotonicOnceFlags(fx.OnceGuardFlags, monotonicFalseFlags);
                foreach (var extractedCmd in fx.Commands)
                {
                    var meta = ResolveMitigationMetadata(extractedCmd.CommandName, profile);
                    if (meta is null)
                        continue;

                    if (matchedEvent is not null)
                        ValidateMitigationAgainstEvent(extractedCmd.CommandName, meta, matchedEvent, eventId, loc, isConditional: true, findings);

                    entries.Add(new ResolvedMitigationUse(
                        entries.Count,
                        eventId,
                        phaseId,
                        triggerOffsetMs,
                        extractedCmd.CommandName,
                        meta,
                        loc,
                        IsConditional: true,
                        guardFlags,
                        watch.AllowedPositions));
                }
            }
        }

        if (entries.Count == 0)
            return;

        // 1. 互斥组重叠检查。
        for (var i = 0; i < entries.Count; i++)
        {
            var a = entries[i];
            if (a.Meta is null || a.Meta.ExclusivityGroup is null || a.Meta.DurationMs <= 0)
                continue;

            for (var j = 0; j < entries.Count; j++)
            {
                if (i == j)
                    continue;
                var b = entries[j];
                if (b.Meta is null
                    || !string.Equals(a.Meta.ExclusivityGroup, b.Meta.ExclusivityGroup, StringComparison.Ordinal)
                    || string.Equals(a.Command, b.Command, StringComparison.Ordinal)
                    || (a.AllowedPositions & b.AllowedPositions) == PartyPositionMask.None
                    || SharesMonotonicOnceGuard(a.MonotonicOnceGuardFlags, b.MonotonicOnceGuardFlags))
                {
                    continue;
                }

                if (navigator.TryMinElapsedMs(a.PhaseId, a.TriggerOffsetMs, b.PhaseId, b.TriggerOffsetMs, out var gapMs)
                    && gapMs < a.Meta.DurationMs)
                {
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L3,
                        ValidationSeverity.Warning,
                        "L3-EXCLUSIVITY-OVERLAP",
                        $"Exclusivity group '{a.Meta.ExclusivityGroup}' overlap between '{a.Command}' ({a.EventId}) and '{b.Command}' ({b.EventId}) with gap {gapMs}ms < duration {a.Meta.DurationMs}ms.",
                        b.SourceOrigin));
                }
            }
        }

        // 2. 最坏路径 CD 可达性检查（支持多充能层数 charges、乱序池双向与共享复唱组）。
        var groups = new Dictionary<string, List<ResolvedMitigationUse>>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in entries)
        {
            if (entry.Meta is null || entry.Meta.CooldownMs <= 0)
                continue;

            var groupKey = entry.Meta.RecastGroup is { Length: > 0 } rg ? $"rg:{rg}" : $"cmd:{entry.Command}";
            if (!groups.TryGetValue(groupKey, out var list))
            {
                list = [];
                groups[groupKey] = list;
            }
            list.Add(entry);
        }

        foreach (var group in groups.Values)
        {
            if (group.Count <= 1)
                continue;

            var charges = Math.Max(1, group[0].Meta!.Charges);
            var cooldownMs = group[0].Meta!.CooldownMs;
            if (charges == 1)
            {
                for (var i = 0; i < group.Count; i++)
                {
                    var a = group[i];
                    for (var j = 0; j < group.Count; j++)
                    {
                        if (i == j)
                            continue;
                        var b = group[j];
                        if ((a.AllowedPositions & b.AllowedPositions) == PartyPositionMask.None)
                            continue;
                        if (SharesMonotonicOnceGuard(a.MonotonicOnceGuardFlags, b.MonotonicOnceGuardFlags))
                            continue;
                        if (navigator.TryMinElapsedMs(a.PhaseId, a.TriggerOffsetMs, b.PhaseId, b.TriggerOffsetMs, out var gapMs)
                            && gapMs < cooldownMs)
                        {
                            var severity = (a.IsConditional || b.IsConditional)
                                ? ValidationSeverity.Warning
                                : ValidationSeverity.Error;
                            findings.Add(new ValidationFinding(
                                ValidationLevel.L3,
                                severity,
                                "L3-CD-CONFLICT",
                                $"Cooldown conflict for '{b.Command}': min elapsed from '{a.PhaseId ?? "global"}@{a.TriggerOffsetMs}ms' ({a.EventId}) to '{b.PhaseId ?? "global"}@{b.TriggerOffsetMs}ms' ({b.EventId}) is {gapMs}ms < cooldown {cooldownMs}ms.",
                                b.SourceOrigin,
                                new Dictionary<string, string>(StringComparer.Ordinal)
                                {
                                    ["command"] = b.Command,
                                    ["gapMs"] = gapMs.ToString(CultureInfo.InvariantCulture),
                                    ["cooldownMs"] = cooldownMs.ToString(CultureInfo.InvariantCulture),
                                }));
                        }
                    }
                }
            }
            else if (group.Count > charges)
            {
                ValidateMultiChargeGroup(group, charges, cooldownMs, navigator, findings);
            }
        }
    }

    private static void ValidateMultiChargeGroup(
        List<ResolvedMitigationUse> group,
        int charges,
        long cooldownMs,
        JobTimelineGenerator.PhaseGraphNavigator navigator,
        List<ValidationFinding> findings)
    {
        const int MaxVisitsPerStart = 10_000;
        var count = group.Count;
        var reportedTargets = new HashSet<int>();
        var visited = new bool[count];
        var bestElapsed = new long[count * count];
        var activeOnceFlags = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < count; i++)
        {
            Array.Fill(bestElapsed, long.MaxValue);
            var visits = 0;
            visited[i] = true;
            foreach (var gf in group[i].MonotonicOnceGuardFlags)
                activeOnceFlags.Add(gf);
            Dfs(i, i, 0, 0L, group[i].AllowedPositions, ref visits);
            foreach (var gf in group[i].MonotonicOnceGuardFlags)
                activeOnceFlags.Remove(gf);
            visited[i] = false;
            if (reportedTargets.Count == count)
                break;
        }

        void Dfs(int startIdx, int currentIdx, int steps, long accumulatedMs, PartyPositionMask activeMask, ref int visits)
        {
            if (++visits > MaxVisitsPerStart)
                return;

            if (steps >= charges)
            {
                var requiredMs = (steps - charges + 1) * cooldownMs;
                var start = group[startIdx];
                var end = group[currentIdx];
                var effectiveGap = accumulatedMs;
                if (navigator.TryMinElapsedMs(start.PhaseId, start.TriggerOffsetMs, end.PhaseId, end.TriggerOffsetMs, out var directGap))
                    effectiveGap = Math.Max(effectiveGap, directGap);

                if (effectiveGap < requiredMs)
                {
                    if (reportedTargets.Add(end.Index))
                    {
                        var severity = (start.IsConditional || end.IsConditional)
                            ? ValidationSeverity.Warning
                            : ValidationSeverity.Error;
                        findings.Add(new ValidationFinding(
                            ValidationLevel.L3,
                            severity,
                            "L3-CD-CONFLICT",
                            $"Cooldown conflict for {charges}-charge '{end.Command}': {steps + 1} uses between '{start.PhaseId ?? "global"}@{start.TriggerOffsetMs}ms' ({start.EventId}) and '{end.PhaseId ?? "global"}@{end.TriggerOffsetMs}ms' ({end.EventId}) span {effectiveGap}ms < required {requiredMs}ms.",
                            end.SourceOrigin,
                            new Dictionary<string, string>(StringComparer.Ordinal)
                            {
                                ["command"] = end.Command,
                                ["gapMs"] = effectiveGap.ToString(CultureInfo.InvariantCulture),
                                ["cooldownMs"] = requiredMs.ToString(CultureInfo.InvariantCulture),
                            }));
                    }
                    return;
                }
            }

            var nextSteps = steps + 1;
            if (nextSteps >= count)
                return;

            var cur = group[currentIdx];
            for (var nextIdx = 0; nextIdx < count; nextIdx++)
            {
                if (visited[nextIdx])
                    continue;
                var next = group[nextIdx];
                var nextMask = activeMask & next.AllowedPositions;
                if (nextMask == PartyPositionMask.None)
                    continue;
                if (next.MonotonicOnceGuardFlags.Any(activeOnceFlags.Contains))
                    continue;
                if (!navigator.TryMinElapsedMs(cur.PhaseId, cur.TriggerOffsetMs, next.PhaseId, next.TriggerOffsetMs, out var stepGap))
                    continue;
                if (stepGap == 0 && next.Index <= cur.Index)
                    continue;

                var nextElapsed = accumulatedMs + stepGap;
                var stateIdx = (nextIdx * count) + nextSteps;
                if (nextElapsed >= bestElapsed[stateIdx])
                    continue;
                bestElapsed[stateIdx] = nextElapsed;

                visited[nextIdx] = true;
                var addedFlags = new List<string>();
                foreach (var gf in next.MonotonicOnceGuardFlags)
                {
                    if (activeOnceFlags.Add(gf))
                        addedFlags.Add(gf);
                }
                Dfs(startIdx, nextIdx, nextSteps, nextElapsed, nextMask, ref visits);
                foreach (var gf in addedFlags)
                    activeOnceFlags.Remove(gf);
                visited[nextIdx] = false;
            }
        }
    }

    private static void ValidateMitigationAgainstEvent(
        string command,
        MitigationSkillMeta? meta,
        TimelineEncounterEvent encounterEvent,
        string eventId,
        string entryOrigin,
        bool isConditional,
        List<ValidationFinding> findings)
    {
        if (meta is null)
            return;

        var severity = isConditional ? ValidationSeverity.Warning : ValidationSeverity.Error;

        if (meta.EffectiveDamageTypes.Count > 0 && encounterEvent.DamageType != TimelineDamageType.Unknown)
        {
            var dmgName = encounterEvent.DamageType.ToString();
            if (!meta.EffectiveDamageTypes.Contains(dmgName, StringComparer.OrdinalIgnoreCase))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L3,
                    severity,
                    "L3-DAMAGE-TYPE-MISMATCH",
                    $"Mitigation '{command}' (effectiveDamageTypes=[{string.Join(",", meta.EffectiveDamageTypes)}]) does not mitigate {encounterEvent.DamageType} event '{eventId}'.",
                    entryOrigin));
            }
        }

        if (meta.EffectiveAgainst.Count > 0)
        {
            var kindName = encounterEvent.Kind.ToString();
            if (!meta.EffectiveAgainst.Contains(kindName, StringComparer.OrdinalIgnoreCase))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L3,
                    severity,
                    "L3-EFFECTIVE-AGAINST-MISMATCH",
                    $"Mitigation '{command}' (effectiveAgainst=[{string.Join(",", meta.EffectiveAgainst)}]) is mismatched for {encounterEvent.Kind}/{encounterEvent.DamageType} event '{eventId}'.",
                    entryOrigin));
            }
        }
    }

    private static void ValidatePotionCooldowns(
        TimelineCompiledJobPlan plan,
        TimelineSchedule schedule,
        JobProfileDocument? profile,
        List<ValidationFinding> findings)
    {
        var potionCdMs = profile?.BurstProfile.PotionCooldownMs ?? DefaultPotionCooldownMs;
        var monotonicFalseFlags = ComputeMonotonicFalseFlags(plan);
        var initialPhaseId = schedule.PhaseGraph?.InitialPhaseId;
        var potionUses = new List<(string? PhaseId, long OffsetMs, long PrePullLeadMs, bool IsCountdown, string Source, bool IsConditional, IReadOnlyList<string> MonotonicOnceGuardFlags)>();

        foreach (var watch in plan.Watches)
        {
            if (watch.Kind is not (TimelineWatchKind.Mechanic or TimelineWatchKind.PhaseTime or TimelineWatchKind.Countdown))
                continue;

            var isCountdown = watch.Kind == TimelineWatchKind.Countdown;
            var phaseId = isCountdown
                ? initialPhaseId
                : NormalizePhaseForNavigator(watch.ResolvedPhaseId ?? watch.PhaseId, schedule);
            var offsetMs = watch.Kind switch
            {
                TimelineWatchKind.Mechanic => watch.TriggerOffsetMs ?? -1L,
                TimelineWatchKind.PhaseTime => watch.OffsetMs,
                TimelineWatchKind.Countdown => 0L,
                _ => -1L,
            };
            var prePullLeadMs = isCountdown ? Math.Max(0L, watch.CountdownRemainingMs) : 0L;
            if (offsetMs < 0)
                continue;

            var directKey = watch.ActionKind switch
            {
                TimelineWatchActionKind.Command => watch.CommandName,
                TimelineWatchActionKind.Mutation => watch.MutationKey,
                TimelineWatchActionKind.Hotkey => watch.HotkeyKey,
                _ => null,
            };

            if (!string.IsNullOrWhiteSpace(directKey) && directKey!.Contains("potion", StringComparison.OrdinalIgnoreCase))
            {
                potionUses.Add((phaseId, offsetMs, prePullLeadMs, isCountdown, FormatLocation(watch.SourceSpan), IsConditional: false, []));
                continue;
            }

            if (watch.HandlerEffects is { } fx)
            {
                var hasHandlerPotion = fx.Commands.Any(static c => c.CommandName.Contains("potion", StringComparison.OrdinalIgnoreCase))
                    || fx.Mutations.Any(static m => m.Contains("potion", StringComparison.OrdinalIgnoreCase))
                    || fx.Hotkeys.Any(static h => h.Contains("potion", StringComparison.OrdinalIgnoreCase));

                if (hasHandlerPotion)
                {
                    potionUses.Add((
                        phaseId,
                        offsetMs,
                        prePullLeadMs,
                        isCountdown,
                        FormatLocation(watch.HandlerMethodSpan ?? watch.SourceSpan),
                        IsConditional: true,
                        FilterMonotonicOnceFlags(fx.OnceGuardFlags, monotonicFalseFlags)));
                }
            }
        }

        if (potionUses.Count <= 1)
            return;

        var navigator = JobTimelineGenerator.PhaseGraphNavigator.Build(schedule);
        for (var i = 0; i < potionUses.Count; i++)
        {
            for (var j = 0; j < potionUses.Count; j++)
            {
                if (i == j)
                    continue;

                var a = potionUses[i];
                var b = potionUses[j];
                if (SharesMonotonicOnceGuard(a.MonotonicOnceGuardFlags, b.MonotonicOnceGuardFlags))
                    continue;

                long gapMs;
                if (a.IsCountdown && b.IsCountdown)
                {
                    if (i > j)
                        continue;
                    gapMs = Math.Abs(a.PrePullLeadMs - b.PrePullLeadMs);
                }
                else if (a.IsCountdown)
                {
                    if (!navigator.TryMinElapsedMs(initialPhaseId, 0L, b.PhaseId, b.OffsetMs, out var postPullMs))
                        continue;
                    gapMs = a.PrePullLeadMs + postPullMs;
                }
                else if (b.IsCountdown)
                {
                    continue;
                }
                else if (!navigator.TryMinElapsedMs(a.PhaseId, a.OffsetMs, b.PhaseId, b.OffsetMs, out gapMs))
                {
                    continue;
                }

                if (gapMs < potionCdMs)
                {
                    var severity = (a.IsConditional || b.IsConditional)
                        ? ValidationSeverity.Warning
                        : ValidationSeverity.Error;
                    findings.Add(new ValidationFinding(
                        ValidationLevel.L3,
                        severity,
                        "L3-POTION-CD-CONFLICT",
                        $"Potion cooldown conflict between {a.Source} and {b.Source}: min elapsed {gapMs}ms < {potionCdMs}ms.",
                        b.Source));
                }
            }
        }
    }

    private static void ValidateBurstDowntimeOverlap(
        TimelineCompiledJobPlan plan,
        TimelineSchedule schedule,
        List<ValidationFinding> findings)
    {
        if (plan.PhaseBurstWindows.Count == 0)
            return;

        var downtime = JobTimelineGenerator.TypicalDowntime(schedule);
        var graph = schedule.PhaseGraph;
        if (downtime.Count == 0 && graph is null)
            return;

        Dictionary<string, long>? phaseStarts = null;
        if (graph is not null)
            phaseStarts = JobTimelineGenerator.ComputeNominalPhaseStarts(graph, schedule.LengthMs);

        foreach (var bw in plan.PhaseBurstWindows)
        {
            if (bw.Mode != TimelineBurstMode.Allowed || bw.StartMs < 0 || bw.EndMs <= bw.StartMs)
                continue;

            long startMs;
            long endMs;
            var overlapMs = 0L;
            if (bw.PhaseId != "*" && graph is not null)
            {
                var phase = graph.Phases.FirstOrDefault(p => string.Equals(p.Id, bw.PhaseId, StringComparison.Ordinal));
                if (phase is null)
                    continue;
                // 阶段本地窗口直接对阶段自身的不可选中/免疫窗比对：绝对投影与典型停手路径的阶段起点口径可能
                // 不一致（expectedDuration 累加 vs max(event, expected)），会产生假重叠/漏报。
                startMs = bw.StartMs;
                endMs = bw.EndMs;
                foreach (var w in phase.Windows)
                {
                    if (w.TargetId is not null
                        || (w.Window & (TimelineWindowFlags.Untargetable | TimelineWindowFlags.Invulnerable)) == TimelineWindowFlags.None)
                    {
                        continue;
                    }
                    var oStart = Math.Max(startMs, w.OffsetMs);
                    var oEnd = Math.Min(endMs, w.OffsetMs + w.DurationMs);
                    if (oEnd > oStart)
                        overlapMs += oEnd - oStart;
                }
            }
            else
            {
                if (downtime.Count == 0)
                    continue;
                long baseStart = 0;
                if (phaseStarts is not null && bw.PhaseId != "*"
                    && !phaseStarts.TryGetValue(bw.PhaseId, out baseStart))
                    continue;
                startMs = baseStart + bw.StartMs;
                endMs = baseStart + bw.EndMs;
                foreach (var d in downtime)
                {
                    var oStart = Math.Max(startMs, d.StartMs);
                    var oEnd = Math.Min(endMs, d.EndMs);
                    if (oEnd > oStart)
                        overlapMs += oEnd - oStart;
                }
            }

            var duration = endMs - startMs;
            if (overlapMs >= 3_000L || (duration > 0 && overlapMs * 2 >= duration))
            {
                findings.Add(new ValidationFinding(
                    ValidationLevel.L3,
                    ValidationSeverity.Warning,
                    "L3-BURST-DOWNTIME-OVERLAP",
                    $"Allowed burst window [{startMs},{endMs}) in phase '{bw.PhaseId}' overlaps {overlapMs}ms with untargetable/invulnerable downtime.",
                    FormatLocation(bw.SourceSpan)));
            }
        }
    }

    private static TimelineEncounterEvent? TryMatchWindowEvent(
        Dictionary<string, (TimelineEncounterEvent Event, string? PhaseId)> eventLookup,
        string? phaseId,
        long startMs,
        long endMs)
    {
        if (endMs <= startMs)
            return null;

        TimelineEncounterEvent? fallback = null;
        foreach (var (ev, evPhaseId) in eventLookup.Values)
        {
            if (!string.Equals(evPhaseId, phaseId, StringComparison.Ordinal))
                continue;

            if (ev.OffsetMs >= startMs && ev.OffsetMs < endMs)
                return ev;

            if (fallback is null && ev.ImpactAtMs >= startMs && ev.OffsetMs <= endMs)
                fallback = ev;
        }

        return fallback;
    }

    private static string? NormalizePhaseForNavigator(string? phaseId, TimelineSchedule schedule)
    {
        if (schedule.PhaseGraph is null)
            return null;
        return string.IsNullOrWhiteSpace(phaseId) || phaseId == "*" ? null : phaseId;
    }

    private static string FormatLocation(TimelineSourceSpan span)
        => string.Create(CultureInfo.InvariantCulture, $"{span.RelativePath}:{Math.Max(1, span.StartLine)}");

    private static MitigationSkillMeta? ResolveMitigationMetadata(string command, JobProfileDocument? profile)
    {
        if (profile is not null)
        {
            var match = profile.MitigationProfile.FirstOrDefault(m => string.Equals(m.Command, command, StringComparison.OrdinalIgnoreCase));
            if (match is not null)
            {
                var hasBuiltIn = BuiltInMitigations.TryGetValue(command, out var b);
                string? recastGroup = hasBuiltIn ? b.RecastGroup : null;
                var charges = match.Charges > 1 ? match.Charges : (hasBuiltIn ? Math.Max(1, b.Charges) : 1);
                return new MitigationSkillMeta(
                    match.CooldownMs,
                    match.DurationMs,
                    match.Scope,
                    match.EffectiveAgainst,
                    match.EffectiveDamageTypes,
                    match.ExclusivityGroup,
                    recastGroup,
                    charges);
            }
        }

        if (BuiltInMitigations.TryGetValue(command, out var builtIn))
        {
            return new MitigationSkillMeta(
                builtIn.CooldownMs,
                builtIn.DurationMs,
                builtIn.Scope,
                builtIn.EffectiveAgainst,
                builtIn.EffectiveDamageTypes,
                builtIn.ExclusivityGroup,
                builtIn.RecastGroup,
                Math.Max(1, builtIn.Charges));
        }

        return null;
    }

    private static JobProfileDocument? TryLoadDefaultProfile(string acrId)
    {
        var shortName = acrId switch
        {
            "ai.bard" => "bard",
            "ai.mch" => "machinist",
            "ai.dnc" => "dancer",
            "ai.war" => "warrior",
            "ai.pld" => "paladin",
            "ai.drk" => "darkknight",
            "ai.gnb" => "gunbreaker",
            "ai.whm" => "whitemage",
            "ai.sch" => "scholar",
            "ai.ast" => "astrologian",
            "ai.sge" => "sage",
            "ai.blm" => "blackmage",
            "ai.smn" => "summoner",
            "ai.rdm" => "redmage",
            "ai.pct" => "pictomancer",
            "ai.mnk" => "monk",
            "ai.drg" => "dragoon",
            "ai.nin" => "ninja",
            "ai.sam" => "samurai",
            "ai.rpr" => "reaper",
            "ai.vpr" => "viper",
            _ => null,
        };

        if (shortName is null)
            return null;

        try
        {
            return JobProfileLoader.Load(shortName);
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    private static Dictionary<string, (TimelineEncounterEvent Event, string? PhaseId)> BuildEventLookup(TimelineSchedule schedule)
    {
        var map = new Dictionary<string, (TimelineEncounterEvent, string?)>(StringComparer.Ordinal);
        foreach (var ev in schedule.Events)
            map[ev.Id] = (ev, ev.PhaseId);

        if (schedule.PhaseGraph is { } graph)
        {
            foreach (var phase in graph.Phases)
            {
                foreach (var ev in phase.Events)
                    map[ev.Id] = (ev, ev.PhaseId ?? phase.Id);
            }
        }

        return map;
    }

    private static HashSet<string> ComputeMonotonicFalseFlags(TimelineCompiledJobPlan plan)
    {
        var flags = new HashSet<string>(StringComparer.Ordinal);
        foreach (var flag in plan.Flags)
        {
            if (!flag.DefaultValue)
                flags.Add(flag.Name);
        }

        if (flags.Count == 0)
            return flags;

        foreach (var watch in plan.Watches)
        {
            if (watch.HandlerEffects?.FlagsCleared is not { Count: > 0 } cleared)
                continue;

            foreach (var name in cleared)
                flags.Remove(name);
        }

        return flags;
    }

    private static IReadOnlyList<string> FilterMonotonicOnceFlags(
        IReadOnlyList<string>? onceGuardFlags,
        HashSet<string> monotonicFalseFlags)
    {
        if (onceGuardFlags is null || onceGuardFlags.Count == 0 || monotonicFalseFlags.Count == 0)
            return [];

        List<string>? filtered = null;
        for (var i = 0; i < onceGuardFlags.Count; i++)
        {
            var flag = onceGuardFlags[i];
            if (!monotonicFalseFlags.Contains(flag))
                continue;

            filtered ??= [];
            filtered.Add(flag);
        }

        return filtered is null ? [] : filtered;
    }

    private static bool SharesMonotonicOnceGuard(IReadOnlyList<string> a, IReadOnlyList<string> b)
    {
        if (a.Count == 0 || b.Count == 0)
            return false;

        for (var i = 0; i < a.Count; i++)
        {
            for (var j = 0; j < b.Count; j++)
            {
                if (string.Equals(a[i], b[j], StringComparison.Ordinal))
                    return true;
            }
        }

        return false;
    }

    private sealed record MitigationSkillMeta(
        long CooldownMs,
        long DurationMs,
        string Scope,
        IReadOnlyList<string> EffectiveAgainst,
        IReadOnlyList<string> EffectiveDamageTypes,
        string? ExclusivityGroup,
        string? RecastGroup,
        int Charges);

    private sealed record ResolvedMitigationUse(
        int Index,
        string EventId,
        string? PhaseId,
        long TriggerOffsetMs,
        string Command,
        MitigationSkillMeta? Meta,
        string SourceOrigin,
        bool IsConditional,
        IReadOnlyList<string> MonotonicOnceGuardFlags,
        PartyPositionMask AllowedPositions = PartyPositionMask.All);
}
