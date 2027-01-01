using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Jobs;

namespace AEAssist4.Framework.MemApi;

// 当前职业量谱载荷构造器（纯函数，便于用假 IMemApiJobGauge 覆盖全部职业分支）。
// 职业定义随宿主发布，按 `JobCatalog` 查表；仅对游戏内原生具备量谱的基础职业（格斗家/咒术师/秘术师）
// 映射读取真实量谱，其余没有量谱分区的职业（其余基础职业、能工采集匠、青魔法师）返回 false（不影响帧发布）。
internal static class JobGaugeMapping
{
    // 载荷结构版本。加职业槽位不改已有槽位的结构语义，所以它固定为 1（理由见 JobGaugePayload 的说明）。
    public const int PayloadSchemaVersion = 1;

    /// <summary>按当前职业读那唯一一份量谱并装成载荷；该职业没有量谱分区或读取失败时返回 false。</summary>
    public static bool TryBuild(JobId job, IMemApiJobGauge source, out JobGaugePayload payload)
    {
        payload = default;
        if (source is null) return false;

        try
        {
            return JobCatalog.For(ResolveGaugeJob(job)) is { } definition && definition.Client.TryReadGauge(source, out payload);
        }
        catch (Exception boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 来源抛错（量谱类型在当前客户端不存在、职业刚切换导致缓存里那个对象还没建起来）时，
            // 这一帧就是"没有量谱"。异常不能往上抛：发布器遇到异常是整帧跳过，那会把别的分区一起丢掉。
            payload = default;
            return false;
        }
    }

    // 游戏内格斗家、咒术师与秘术师直接拥有对应特职量谱分区（斗气/冰火/宝石兽与以太超流）。
    private static JobId ResolveGaugeJob(JobId job) => job switch
    {
        JobId.Pugilist => JobId.Monk,
        JobId.Thaumaturge => JobId.BlackMage,
        JobId.Arcanist => JobId.Summoner,
        _ => job,
    };
}
