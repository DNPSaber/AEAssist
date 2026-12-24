using AEAssist4.Jobs;

namespace AEAssist4.Jobs.Bard;

/// <summary>
/// 动画锁档位表：把"每个动作锁多久"做成可切换的数据档，而不是散落在动作表的隐式默认值。
/// `Default` 原样返回动作表（全部 600ms、药水 800ms），默认路径逐位不变；
/// `Stress` 只改 <see cref="SimulatedActionSpec.AnimationLockMs"/>，不动复唱、威力、状态与量谱效果。
/// </summary>
public static class BardLockProfile
{
    /// <summary>压力档：武器技能与普通 oGCD 的动画锁。</summary>
    public const float StressWeaponSkillLockMs = 600f;

    /// <summary>压力档：带咏唱的 GCD 与三首歌的动画锁。</summary>
    public const float StressSongOrCastLockMs = 700f;

    /// <summary>压力档：短复唱 oGCD 的动画锁。这组数人为取值，不是实测值（真机 lock 峰值全在 589~593ms）。</summary>
    public const float StressShortOgcdLockMs = 500f;

    // 三首歌：贤者之歌 / 军神之歌 / 放浪神之歌。它们是 oGCD，但语义上属于"咏唱/歌"族。
    private static readonly uint[] SongActionIds = [114, 116, 3559];

    // 短复唱 oGCD（≤30 秒）：失血箭 / 雨箭 / 碎心箭 / 九天连箭 / 绝峰箭 / 后跃射击 / 速行。
    private static readonly uint[] ShortOgcdActionIds = [110, 112, 117, 3558, 7404, 7557, 36975];

    /// <summary>按档位取动作表：`Default` 返回同一个实例，其余档位返回重写锁值的新数组。</summary>
    public static IReadOnlyList<SimulatedActionSpec> Apply(
        IReadOnlyList<SimulatedActionSpec> actions, BardLockProfileKind profile)
    {
        ArgumentNullException.ThrowIfNull(actions);
        if (profile == BardLockProfileKind.Default)
            return actions;

        var result = new SimulatedActionSpec[actions.Count];
        for (var index = 0; index < actions.Count; index++)
        {
            var spec = actions[index];
            result[index] = spec with { AnimationLockMs = LockMsFor(spec, profile) };
        }

        return result;
    }

    /// <summary>单个动作在该档位下的动画锁；默认档返回动作表里声明的值。</summary>
    public static float LockMsFor(in SimulatedActionSpec spec, BardLockProfileKind profile)
    {
        if (profile == BardLockProfileKind.Default)
            return spec.AnimationLockMs;

        // 药水不参与动作族划分：两档都保持 800ms，避免把道具锁混进武器技能的压力档。
        if (spec.Kind == SimulatedActionKind.Potion)
            return spec.AnimationLockMs;

        if (spec.CastMs > 0 || Array.IndexOf(SongActionIds, spec.ActionId) >= 0)
            return StressSongOrCastLockMs;

        if (spec.Kind == SimulatedActionKind.Gcd)
            return StressWeaponSkillLockMs;

        if (Array.IndexOf(ShortOgcdActionIds, spec.ActionId) >= 0)
            return StressShortOgcdLockMs;

        return StressWeaponSkillLockMs;
    }
}
