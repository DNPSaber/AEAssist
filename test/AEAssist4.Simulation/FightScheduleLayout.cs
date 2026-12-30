using System.Numerics;

namespace AEAssist4.Simulation;

/// <summary>某个时间轴目标在战斗毫秒 <see cref="AtMs"/> 起所在的平面位置（X/Z，单位 yalms）。</summary>
public readonly record struct TargetKeyframe(long AtMs, float X, float Z);

/// <summary>
/// 时间轴目标的"站位表"：让多个敌对目标在世界里有各自的位置，AoE 才有"圈住几个"这个问题。
///
/// 它是 Simulation 侧的数据，不进 Contracts：`TimelineTarget` 是跨层 ABI，坐标只有世界要用
/// （AI 在真机上读的是帧里的实体位置，不是这张表）。
///
/// 语义：
/// * 每个目标一条轨迹，关键帧按 `AtMs` 升序；取"不晚于此刻的最后一个关键帧"（阶梯保持，不插值）；
///   此刻早于第一个关键帧时取第一个——轨迹没声明的时间段不会让目标凭空回到原点。
/// * 没有轨迹的目标保持原位（原点或其绑定实体自带的位置）。
/// * <see cref="DummyHost"/>：声明后目标出现时直接认领场景中已有的训练假人实体，避免原点多出一个常驻敌对目标影响 AoE 统计。
/// </summary>
public sealed class FightScheduleLayout
{
    private readonly Dictionary<string, TargetKeyframe[]> _tracks;

    /// <param name="tracks">目标 id → 关键帧（升序、非负时刻；会复制）。</param>
    /// <param name="dummyHost">认领训练假人的目标 id；null = 不认领。</param>
    public FightScheduleLayout(IReadOnlyDictionary<string, IReadOnlyList<TargetKeyframe>> tracks, string? dummyHost = null)
    {
        ArgumentNullException.ThrowIfNull(tracks);
        _tracks = new Dictionary<string, TargetKeyframe[]>(tracks.Count, StringComparer.Ordinal);
        foreach (var (id, frames) in tracks)
        {
            if (string.IsNullOrWhiteSpace(id))
                throw new ArgumentException("站位表里有一条轨迹没有目标 id。", nameof(tracks));
            if (frames.Count == 0)
                throw new ArgumentException($"目标 {id} 的站位轨迹是空的。", nameof(tracks));
            var copy = new TargetKeyframe[frames.Count];
            for (var index = 0; index < copy.Length; index++)
            {
                var frame = frames[index];
                if (frame.AtMs < 0)
                    throw new ArgumentException($"目标 {id} 的站位关键帧时刻 {frame.AtMs} 为负。", nameof(tracks));
                if (index > 0 && frame.AtMs <= copy[index - 1].AtMs)
                    throw new ArgumentException($"目标 {id} 的站位关键帧没有严格升序（{copy[index - 1].AtMs} → {frame.AtMs}）。", nameof(tracks));
                copy[index] = frame;
            }

            _tracks[id] = copy;
        }

        DummyHost = dummyHost;
    }

    /// <summary>训练假人的 DataId；<see cref="DummyHost"/> 认领该实体。</summary>
    public const uint DummyDataId = 1;

    /// <summary>认领训练假人的目标 id；null = 不认领。</summary>
    public string? DummyHost { get; }

    /// <summary>有轨迹的目标 id（无序）。</summary>
    public IEnumerable<string> TrackedTargetIds => _tracks.Keys;

    /// <summary>某个目标在 <paramref name="atMs"/> 的位置；没有轨迹返回 false。</summary>
    public bool TryPositionAt(string targetId, long atMs, out Vector3 position)
    {
        position = default;
        if (!_tracks.TryGetValue(targetId, out var frames))
            return false;

        // 线性扫：一条轨迹是几十个点，且每帧最多调两次。
        var pick = frames[0];
        for (var index = 1; index < frames.Length; index++)
        {
            if (frames[index].AtMs > atMs)
                break;
            pick = frames[index];
        }

        position = new Vector3(pick.X, 0f, pick.Z);
        return true;
    }

    /// <summary>某个目标的关键帧（报告与测试用）；没有轨迹返回空。</summary>
    public IReadOnlyList<TargetKeyframe> TrackOf(string targetId) =>
        _tracks.TryGetValue(targetId, out var frames) ? frames : [];
}
