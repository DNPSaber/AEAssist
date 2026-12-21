using System.Globalization;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.Jobs;

/// <summary>
/// 职业事实与动作表的确定性 SHA-256 指纹计算器：供各职业定义离线对账与初始化
/// <see cref="IJobDefinition.FactsHash"/>，避免在每个职业定义内重复实现反射与动作规格序列化逻辑。
/// </summary>
public static class JobFactsHasher
{
    /// <summary>
    /// 按确定性格式拼接公开字面量常量、可选动作目录、增伤修正、法术时序与 1..100 级动作表，
    /// 并返回小写十六进制 SHA-256 摘要。
    /// </summary>
    public static string ComputeHash(
        Type factsType,
        ActionCatalog? catalog = null,
        IReadOnlyList<SimulatedDamageModifier>? damageModifiers = null,
        JobWorldTiming? spellTiming = null,
        Func<byte, IReadOnlyList<SimulatedActionSpec>>? actionsForLevel = null,
        string constPrefix = "const:",
        string factsHashFieldName = "FactsHash")
    {
        ArgumentNullException.ThrowIfNull(factsType);

        var text = new StringBuilder(16_384);
        var fields = factsType
            .GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(field => field.IsLiteral && !string.Equals(field.Name, factsHashFieldName, StringComparison.Ordinal))
            .OrderBy(field => field.Name, StringComparer.Ordinal);
        foreach (var field in fields)
        {
            var value = Convert.ToString(field.GetRawConstantValue(), CultureInfo.InvariantCulture);
            text.Append(constPrefix).Append(field.Name).Append('=').Append(value).Append('\n');
        }

        if (catalog is not null)
        {
            foreach (var entry in catalog.Entries)
            {
                text.Append(CultureInfo.InvariantCulture,
                    $"cat:{entry.Key.Value}|{entry.Kind}|{entry.CanonicalId}|{entry.TargetCompatibility}|{entry.RequiresReplacementResolution}|{entry.StartsBurst}|{entry.IsOffensiveAoe}|{entry.AoeReplacementId}");
                if (entry.DealsAreaDamage || entry.AreaDamageReplacementId != 0)
                    text.Append(CultureInfo.InvariantCulture, $"|{entry.DealsAreaDamage}|{entry.AreaDamageReplacementId}");
                text.Append('\n');
            }
        }

        if (damageModifiers is not null)
        {
            foreach (var mod in damageModifiers)
            {
                text.Append(CultureInfo.InvariantCulture,
                    $"dmg:{mod.StatusId}|{mod.Side}|{mod.Multiplier}|{mod.PerStackBonus}|{mod.PartyWide}|{mod.Condition?.Kind}|{mod.Condition?.StatusId}|{mod.Condition?.Field.Id}|{mod.Condition?.Value}\n");
            }
        }

        if (spellTiming is not null)
        {
            text.Append(CultureInfo.InvariantCulture,
                $"timing:{spellTiming.GcdRecastMs}|{spellTiming.GcdRecastGroup}|{spellTiming.DotTickMs}|{spellTiming.DefaultAnimationLockMs}|{spellTiming.HasteStatusId}|{spellTiming.HasteMultiplier}\n");
        }

        if (actionsForLevel is not null)
        {
            for (byte level = 1; level <= 100; level++)
            {
                text.Append("lvl:").Append(level.ToString(CultureInfo.InvariantCulture)).Append('\n');
                var specs = actionsForLevel(level);
                for (var index = 0; index < specs.Count; index++)
                    AppendSpec(text, specs[index]);
            }
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
    }

    /// <summary>将单条 <see cref="SimulatedActionSpec"/> 及嵌套前提/状态/量谱效果确定性追加到文本缓冲区。</summary>
    public static void AppendSpec(StringBuilder text, in SimulatedActionSpec spec)
    {
        ArgumentNullException.ThrowIfNull(text);

        text.Append(CultureInfo.InvariantCulture,
            $"  act:{spec.ActionId}|{spec.CanonicalId}|{spec.Kind}|{spec.Level}|{spec.Potency}|{spec.RecastMs}|{spec.Charges}|{spec.RangeYalms}|{spec.ResourceCost}|{spec.ReplacementInto}|{spec.ReplacementMinLevel}|{spec.CastMs}|{spec.AnimationLockMs}|{spec.RecastGroup}|{spec.UsesAdditionalGlobalCooldown}|{spec.UsesSpellSpeed}|{spec.AoeRadiusYalms}|{spec.AoeSecondaryPotencyMultiplier}|{spec.AoeFromSelf}|{spec.AoeConeHalfAngleRadians}|{spec.AoeLineHalfWidthYalms}|{spec.AoeAppliesTargetStatuses}|{spec.ComboDurationMs}|{spec.BreaksCombo}|{spec.ComboFromActionId}|{spec.ComboPotency}|{spec.RequiresDeadPartyMember}|{spec.RequiresDeadPlayer}|{spec.DispelsTargetStatus}|{spec.RestoreMpPercent}|{spec.InstantCastStatus}|{spec.FreeResourceStatus}|{spec.ConsumedStatusStack}|{spec.ReducedRecastActionId}|{spec.RecastReductionMs}|{spec.GuaranteedCriticalDirectHit}|{spec.GuaranteedCriticalDirectHitStatus}|{spec.ConsumeOnlyFirstAvailableStatus}\n");

        if (spec.FixedAdditionalGcdMs != 0)
            text.Append(CultureInfo.InvariantCulture, $"    fixedAdditionalGcd:{spec.FixedAdditionalGcdMs}\n");
        if (spec.GuaranteedCriticalHitStatus != 0)
            text.Append(CultureInfo.InvariantCulture, $"    crit:{spec.GuaranteedCriticalHitStatus}\n");
        if (spec.GuaranteedCriticalHit)
            text.Append("    guaranteed-crit\n");
        if (spec.Preconditions is { Count: > 0 } preconditions)
        {
            for (var i = 0; i < preconditions.Count; i++)
            {
                var c = preconditions[i];
                text.Append(CultureInfo.InvariantCulture, $"    pre:{c.Kind}|{c.StatusId}|{c.Field.Id}|{c.Value}\n");
            }
        }

        if (spec.AppliedStatuses is { Count: > 0 } statuses)
        {
            for (var i = 0; i < statuses.Count; i++)
            {
                var s = statuses[i];
                text.Append(CultureInfo.InvariantCulture,
                    $"    st:{s.StatusId}|{s.DurationMs}|{s.Stacks}|{s.Potency}|{s.TickIntervalMs}|{s.Side}|{s.RefreshOnly}|{s.Proc}|{s.ProcPermille}|{s.MaximumExtendedDurationMs}|{s.MpPerTick}|{s.CanDispel}|{s.StacksFromGauge.Id}|{s.Condition?.Kind}|{s.Condition?.StatusId}|{s.Condition?.Field.Id}|{s.Condition?.Value}\n");
            }
        }

        if (spec.GaugeEffects is { Count: > 0 } effects)
        {
            for (var i = 0; i < effects.Count; i++)
            {
                var g = effects[i];
                text.Append(CultureInfo.InvariantCulture,
                    $"    ge:{g.Kind}|{g.Field.Id}|{g.Value}|{g.Delta}|{g.DurationMs}|{g.SuppressRecastAdvance}|{g.Condition?.Kind}|{g.Condition?.StatusId}|{g.Condition?.Field.Id}|{g.Condition?.Value}\n");
            }
        }

        if (spec.ConsumedStatuses is { Count: > 0 } consumed)
        {
            text.Append("    cs:");
            for (var i = 0; i < consumed.Count; i++)
            {
                if (i > 0) text.Append(',');
                text.Append(consumed[i].ToString(CultureInfo.InvariantCulture));
            }
            text.Append('\n');
        }
    }
}
