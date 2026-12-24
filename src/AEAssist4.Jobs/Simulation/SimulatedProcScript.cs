using System.Collections.Frozen;
using System.Collections.ObjectModel;

namespace AEAssist4.Jobs;

/// <summary>proc 通道的证据等级，决定世界按因果脚本还是概率采样判定。</summary>
public enum SimulatedProcEvidence : byte
{
    /// <summary>无脚本：按 <c>ProcPermille</c> 概率采样。</summary>
    Unscripted = 0,

    /// <summary>仅依施法记录反推的序号假设（结合回看窗口补齐可挂点）。</summary>
    CastOnlyInference = 1,

    /// <summary>基于日志因果证据的观测脚本：仅触发集合内记录的次序，空集合表示零次发放且不回落概率采样。</summary>
    GrantObserved = 2,
}

/// <summary>
/// 不可变的显式 proc 脚本；未声明或集合为空的接缝回落到世界内置概率采样。
/// </summary>
public sealed class SimulatedProcScript
{
    /// <summary>空脚本（两个接缝均不声明）。</summary>
    public static SimulatedProcScript Empty { get; } = new();

    /// <summary>全局武器技能提交序号集合（1-based）；空集合表示不按全局序号声明。</summary>
    public IReadOnlySet<int> HawksEyeAfterWeaponUse { get; }

    /// <summary>按 <c>(动作 id, 该动作自身成功提交序号 1-based)</c> 声明的逐发 proc 通道，不受其他动作漏发错位影响。</summary>
    public IReadOnlyDictionary<uint, IReadOnlySet<int>> HawksEyeAfterActionUse { get; }

    /// <summary>按第 N 首歌（1-based）及歌内第 M 次判定声明的诗心触发脚本；越界或空列表视为不给。</summary>
    public IReadOnlyList<IReadOnlyList<bool>> RepertoirePerSong { get; }

    /// <summary>脚本声明的发放总次数（供报告统计）。</summary>
    public int ScriptedGrantCount { get; }

    /// <summary>鹰眼接缝的证据等级；未显式指定但声明了任一通道时解析为 <see cref="SimulatedProcEvidence.CastOnlyInference"/>。</summary>
    public SimulatedProcEvidence HawksEyeEvidence { get; }

    private readonly Dictionary<SimulatedProcKind, SimulatedStatusProcChannel> _statusProcs;

    /// <summary>构造只读 proc 脚本；鹰眼 1-based 序号必须 ≥ 1，传 0 或负数立即抛异常。</summary>
    public SimulatedProcScript(
        IEnumerable<int>? hawksEyeAfterWeaponUse = null,
        IEnumerable<IEnumerable<bool>>? repertoirePerSong = null,
        IReadOnlyDictionary<uint, IReadOnlySet<int>>? hawksEyeAfterActionUse = null,
        SimulatedProcEvidence hawksEyeEvidence = SimulatedProcEvidence.Unscripted,
        IReadOnlyDictionary<SimulatedProcKind, SimulatedStatusProcChannel>? statusProcs = null)
    {
        HawksEyeAfterWeaponUse = hawksEyeAfterWeaponUse is not null
            ? SimulatedStatusProcChannel.CopyOrdinals(hawksEyeAfterWeaponUse, nameof(hawksEyeAfterWeaponUse))
            : FrozenSet<int>.Empty;

        // 逐发通道序号同样严格 1-based，0 或负数立即抛出异常。
        var (perAction, perActionGrants) = CopyPerActionMap(hawksEyeAfterActionUse, nameof(hawksEyeAfterActionUse));
        HawksEyeAfterActionUse = perAction;

        var songs = new List<IReadOnlyList<bool>>();
        var grants = 0;
        if (repertoirePerSong is not null)
        {
            foreach (var song in repertoirePerSong)
            {
                ArgumentNullException.ThrowIfNull(song, nameof(repertoirePerSong));
                var ticks = new List<bool>(song);
                foreach (var grant in ticks)
                {
                    if (grant)
                        grants++;
                }

                songs.Add(new ReadOnlyCollection<bool>(ticks));
            }
        }

        RepertoirePerSong = new ReadOnlyCollection<IReadOnlyList<bool>>(songs);

        // 显式 GrantObserved 允许双通道均空（表示观测到零次发放）；未显式指定但声明了通道时归为 CastOnlyInference。
        HawksEyeEvidence = hawksEyeEvidence != SimulatedProcEvidence.Unscripted
            ? hawksEyeEvidence
            : HawksEyeAfterWeaponUse.Count > 0 || perActionGrants > 0
                ? SimulatedProcEvidence.CastOnlyInference
                : SimulatedProcEvidence.Unscripted;

        var channels = new Dictionary<SimulatedProcKind, SimulatedStatusProcChannel>();
        var extraStatusGrants = 0;
        if (statusProcs is not null)
        {
            foreach (var (kind, channel) in statusProcs)
            {
                if (kind == SimulatedProcKind.None)
                    continue;
                ArgumentNullException.ThrowIfNull(channel, nameof(statusProcs));
                // 调用方可能复用输入集合，脚本的触发序号在构造时固定并重新校验 1-based 约束。
                var weapon = SimulatedStatusProcChannel.CopyOrdinals(channel.AfterWeaponUse, nameof(statusProcs));
                var (actionMap, actionGrants) = CopyPerActionMap(channel.AfterActionUse, nameof(statusProcs));
                channels[kind] = new SimulatedStatusProcChannel(weapon, actionMap, channel.Evidence);
                extraStatusGrants += weapon.Count + actionGrants;
            }
        }

        if (!channels.ContainsKey(SimulatedProcKind.HawksEye)
            && (HawksEyeEvidence != SimulatedProcEvidence.Unscripted
                || HawksEyeAfterActionUse.Count > 0
                || HawksEyeAfterWeaponUse.Count > 0))
        {
            channels[SimulatedProcKind.HawksEye] = new SimulatedStatusProcChannel(
                HawksEyeAfterWeaponUse,
                HawksEyeAfterActionUse,
                HawksEyeEvidence);
            extraStatusGrants += HawksEyeAfterWeaponUse.Count + perActionGrants;
        }

        ScriptedGrantCount = extraStatusGrants + grants;
        _statusProcs = channels;
    }

    private static (IReadOnlyDictionary<uint, IReadOnlySet<int>> Map, int GrantCount) CopyPerActionMap(
        IReadOnlyDictionary<uint, IReadOnlySet<int>>? source,
        string paramName)
    {
        if (source is null)
            return (FrozenDictionary<uint, IReadOnlySet<int>>.Empty, 0);

        var perAction = new Dictionary<uint, IReadOnlySet<int>>();
        var total = 0;
        foreach (var (actionId, ordinals) in source)
        {
            ArgumentNullException.ThrowIfNull(ordinals, paramName);
            var set = SimulatedStatusProcChannel.CopyOrdinals(ordinals, paramName);
            if (set.Count == 0)
                continue;
            total += set.Count;
            perAction[actionId] = set;
        }

        return (perAction.ToFrozenDictionary(), total);
    }

    /// <summary>
    /// 按通用 proc 种类查询脚本裁决：命中已声明的脚本通道时返回 <c>true</c>/<c>false</c>；
    /// 未声明该通道（且不是 <see cref="SimulatedProcEvidence.GrantObserved"/>）时返回 <c>null</c>，由调用方回落到概率采样。
    /// </summary>
    public bool? TryEvaluateStatusProc(SimulatedProcKind kind, uint actionId, int useOrdinal, int weaponUseOrdinal)
    {
        if (kind == SimulatedProcKind.None || !_statusProcs.TryGetValue(kind, out var channel))
            return null;

        if (channel.Evidence == SimulatedProcEvidence.GrantObserved)
        {
            if (channel.AfterActionUse.Count > 0
                && channel.AfterActionUse.TryGetValue(actionId, out var observed)
                && observed.Contains(useOrdinal))
            {
                return true;
            }

            if (channel.AfterWeaponUse.Count > 0
                && weaponUseOrdinal > 0
                && channel.AfterWeaponUse.Contains(weaponUseOrdinal))
            {
                return true;
            }

            return false;
        }

        if (channel.AfterActionUse.Count > 0
            && channel.AfterActionUse.TryGetValue(actionId, out var ordinals)
            && ordinals.Contains(useOrdinal))
        {
            return true;
        }

        if (channel.AfterWeaponUse.Count > 0
            && weaponUseOrdinal > 0
            && channel.AfterWeaponUse.Contains(weaponUseOrdinal))
        {
            return true;
        }

        if (channel.AfterActionUse.Count > 0 || channel.AfterWeaponUse.Count > 0)
            return false;

        return null;
    }
}
