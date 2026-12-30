using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace AEAssist4.DutyDataGen.Lumina;

/// <summary>SGB Timeline 中单条指令（Cxxx）的轻量解析结果。</summary>
internal sealed record SgbTimelineCommand(
    string Magic,
    ushort Id,
    ushort Time,
    int Duration,
    int? Enabled = null,
    Vector3? Translation = null,
    Vector3? Rotation = null,
    Vector3? Scale = null,
    int? Visibility = null,
    int? RawParam = null);

/// <summary>SGB Timeline 中针对单个场景实例（Actor）的一组指令。</summary>
internal sealed record SgbTimelineActorAction(
    int TimeSlot,
    int TargetInstanceId,
    List<SgbTimelineCommand> Commands);

/// <summary>从 SGB1 二进制块解析出的单个 Timeline 及其 MapEffect State 高位掩码。</summary>
internal sealed record SgbParsedTimeline(
    int Index,
    uint StateHiBit,
    int TimelineId,
    int DurationFrames,
    List<SgbTimelineActorAction> Actions);

/// <summary>SGB 内受控碰撞目标描述符（零 Lumina 类型依赖，供状态差分与单测复用）。</summary>
internal sealed record SgbCollisionTarget(
    uint InstanceId,
    string Kind,
    string AssetName,
    bool DefaultEnabled,
    Vector3 LocalCenter,
    Vector3 LocalScale,
    bool IsSubSgbWithCollision = false,
    bool IsPushPlayerOut = false);

/// <summary>单个 Timeline 对单个碰撞目标造成的变更详情。</summary>
internal sealed record SgbCollisionChange(
    uint InstanceId,
    string Kind,
    string AssetName,
    string ChangeType,
    string Detail);

/// <summary>单个 Timeline（对应 MapEffect StateHiBit）的碰撞状态分析结果。</summary>
internal sealed record SgbTimelineCollisionState(
    int TimelineIndex,
    uint StateHiBit,
    int TimelineId,
    int DurationFrames,
    bool AffectsCollision,
    List<string> ChangeKinds,
    List<SgbCollisionChange> Changes);

/// <summary>
/// FFXIV SGB1 二进制 Timeline（TMLB/TMDH/TMAC/TMTR/Cxxx）纯解析器与碰撞状态差分器（零 Lumina 依赖）。
/// </summary>
internal static class SgbTimelineParser
{
    private const int MinSgbHeaderSize = 0x54;
    private const int ScnBodyOffset = 0x14;
    private const int TimelineEntryStride = 44;
    private const int MaxTimelineCount = 256;
    private const int MaxNodeCount = 8192;
    private const float TransformShiftThreshold = 0.25f;

    /// <summary>从 SGB1 原始字节流解析全部 Timeline；畸形或无 Timeline 时安全返回空列表。</summary>
    public static List<SgbParsedTimeline> ParseTimelines(ReadOnlySpan<byte> sgbBytes)
    {
        var result = new List<SgbParsedTimeline>();
        if (sgbBytes.Length < MinSgbHeaderSize)
            return result;
        if (!MatchTag(sgbBytes, 0, "SGB1") || !MatchTag(sgbBytes, 0x0C, "SCN1"))
            return result;

        var tlRel = ReadI32(sgbBytes, ScnBodyOffset + 0x10);
        if (tlRel <= 0)
            return result;

        var tlBase = ScnBodyOffset + tlRel;
        if (!InBounds(sgbBytes.Length, tlBase, 8))
            return result;

        var entriesRel = ReadI32(sgbBytes, tlBase);
        var tlCount = ReadI32(sgbBytes, tlBase + 4);
        if (entriesRel < 0 || tlCount <= 0 || tlCount > MaxTimelineCount)
            return result;

        var entriesStart = tlBase + entriesRel;
        if (!InBounds(sgbBytes.Length, entriesStart, tlCount * TimelineEntryStride))
            return result;

        for (var ti = 0; ti < tlCount; ti++)
        {
            var e = entriesStart + ti * TimelineEntryStride;
            var timelineId = ReadI32(sgbBytes, e);
            var animOff = ReadI32(sgbBytes, e + 8);
            var animCnt = ReadI32(sgbBytes, e + 12);
            var tmlbOff = ReadI32(sgbBytes, e + 20);
            var tmlbSize = ReadI32(sgbBytes, e + 24);

            var stateHiBit = ti < 31 ? (1u << ti) : 0u;
            var actions = new List<SgbTimelineActorAction>();
            var durationFrames = 0;

            var absTmlb = e + tmlbOff;
            if (tmlbSize >= 12 && InBounds(sgbBytes.Length, absTmlb, 12) && MatchTag(sgbBytes, absTmlb, "TMLB"))
            {
                var safeEnd = Math.Min(sgbBytes.Length, absTmlb + tmlbSize);
                var timeToInst = ReadAnimatedBindings(sgbBytes, e, animOff, animCnt);
                ParseTmlbBody(sgbBytes, absTmlb, safeEnd, timeToInst, out durationFrames, actions);
            }

            result.Add(new SgbParsedTimeline(ti, stateHiBit, timelineId, durationFrames, actions));
        }

        return result;
    }

    /// <summary>分析 SGB 的各 Timeline 对已知碰撞目标的影响，输出状态位与变化分类。</summary>
    public static List<SgbTimelineCollisionState> AnalyzeCollisionStates(
        IReadOnlyList<SgbCollisionTarget> targets,
        IReadOnlyList<SgbParsedTimeline> timelines)
    {
        var states = new List<SgbTimelineCollisionState>(timelines.Count);
        var byId = new Dictionary<uint, SgbCollisionTarget>(targets.Count);
        for (var i = 0; i < targets.Count; i++)
            byId[targets[i].InstanceId] = targets[i];

        for (var i = 0; i < timelines.Count; i++)
        {
            var tl = timelines[i];
            var changes = new List<SgbCollisionChange>();
            var kindSet = new HashSet<string>(StringComparer.Ordinal);

            for (var a = 0; a < tl.Actions.Count; a++)
            {
                var action = tl.Actions[a];
                if (action.TargetInstanceId < 0)
                    continue;
                if (!byId.TryGetValue((uint)action.TargetInstanceId, out var target))
                    continue;

                var isColMeshOrBox = IsDirectCollisionTarget(target);
                if (!isColMeshOrBox && !target.IsSubSgbWithCollision)
                    continue;

                for (var c = 0; c < action.Commands.Count; c++)
                {
                    var cmd = action.Commands[c];
                    if (cmd.Magic == "C055" && cmd.Enabled.HasValue && isColMeshOrBox)
                    {
                        var enabled = cmd.Enabled.Value != 0;
                        kindSet.Add("CollisionToggle");
                        changes.Add(new SgbCollisionChange(
                            target.InstanceId,
                            target.Kind,
                            target.AssetName,
                            "CollisionToggle",
                            $"enabled={(enabled ? 1 : 0)} (default={(target.DefaultEnabled ? 1 : 0)}) @t={cmd.Time}"));
                    }
                    else if (cmd.Magic == "C018" && cmd.Translation.HasValue)
                    {
                        var tr = cmd.Translation.Value;
                        var deltaY = MathF.Abs(tr.Y);
                        var deltaXZ = MathF.Sqrt(tr.X * tr.X + tr.Z * tr.Z);
                        var rot = cmd.Rotation ?? Vector3.Zero;
                        var hasRot = rot.LengthSquared() > 1e-4f;
                        var scale = cmd.Scale ?? Vector3.One;
                        var hasScale = (scale - Vector3.One).LengthSquared() > 1e-4f;

                        if (deltaY >= TransformShiftThreshold || deltaXZ >= TransformShiftThreshold || hasRot || hasScale)
                        {
                            var changeType = deltaY >= TransformShiftThreshold ? "TransformYShift" : "TransformShift";
                            kindSet.Add(changeType);
                            var detail = $"pos=({tr.X:F1},{tr.Y:F1},{tr.Z:F1})";
                            if (hasRot)
                                detail += $" rot=({rot.X:F2},{rot.Y:F2},{rot.Z:F2})";
                            if (hasScale)
                                detail += $" scale=({scale.X:F2},{scale.Y:F2},{scale.Z:F2})";
                            detail += $" @t={cmd.Time}";
                            changes.Add(new SgbCollisionChange(
                                target.InstanceId,
                                target.Kind,
                                target.AssetName,
                                changeType,
                                detail));
                        }
                        else if (isColMeshOrBox || target.IsSubSgbWithCollision)
                        {
                            // 回到原点 (0,0,0) 也是显式的复位状态（如 P7N 的 TL[1]/TL[7]/TL[11]）。
                            kindSet.Add("TransformYShift");
                            changes.Add(new SgbCollisionChange(
                                target.InstanceId,
                                target.Kind,
                                target.AssetName,
                                "TransformYShift",
                                $"pos=(0.0,0.0,0.0) @t={cmd.Time}"));
                        }
                    }
                    else if (cmd.Magic == "C082" && target.IsSubSgbWithCollision)
                    {
                        kindSet.Add("SubSgbCollisionTrigger");
                        changes.Add(new SgbCollisionChange(
                            target.InstanceId,
                            target.Kind,
                            target.AssetName,
                            "SubSgbCollisionTrigger",
                            $"C082 param={cmd.RawParam?.ToString() ?? "?"} @t={cmd.Time}"));
                    }
                    else if (cmd.Magic == "C019" && cmd.Visibility.HasValue && isColMeshOrBox)
                    {
                        kindSet.Add("MeshVisibilityToggle");
                        changes.Add(new SgbCollisionChange(
                            target.InstanceId,
                            target.Kind,
                            target.AssetName,
                            "MeshVisibilityToggle",
                            $"vis=0x{cmd.Visibility.Value:X} @t={cmd.Time}"));
                    }
                    else if (cmd.Magic == "C013" && target.IsSubSgbWithCollision)
                    {
                        kindSet.Add("SubSgbCollisionTrigger");
                        changes.Add(new SgbCollisionChange(
                            target.InstanceId,
                            target.Kind,
                            target.AssetName,
                            "SubSgbCollisionTrigger",
                            $"C013 param={cmd.RawParam?.ToString() ?? "?"} @t={cmd.Time}"));
                    }
                }
            }

            states.Add(new SgbTimelineCollisionState(
                TimelineIndex: tl.Index,
                StateHiBit: tl.StateHiBit,
                TimelineId: tl.TimelineId,
                DurationFrames: tl.DurationFrames,
                AffectsCollision: changes.Count > 0,
                ChangeKinds: kindSet.OrderBy(static k => k, StringComparer.Ordinal).ToList(),
                Changes: changes));
        }

        return states;
    }

    private static bool IsDirectCollisionTarget(SgbCollisionTarget target) =>
        target.Kind is "CollisionBox(PushOut)" or "BG(ColReplace)" or "BG(ColBox)";

    private static Dictionary<int, int> ReadAnimatedBindings(ReadOnlySpan<byte> data, int entryOffset, int animOff, int animCnt)
    {
        var map = new Dictionary<int, int>();
        if (animCnt <= 0 || animCnt > 4096)
            return map;

        var absAnim = entryOffset + animOff;
        if (!InBounds(data.Length, absAnim, animCnt * 8))
            return map;

        for (var k = 0; k < animCnt; k++)
        {
            var timeSlot = ReadI32(data, absAnim + k * 8);
            var instId = ReadI32(data, absAnim + k * 8 + 4);
            map[timeSlot] = instId;
        }
        return map;
    }

    private static void ParseTmlbBody(
        ReadOnlySpan<byte> data,
        int absTmlb,
        int safeEnd,
        Dictionary<int, int> timeToInst,
        out int durationFrames,
        List<SgbTimelineActorAction> actions)
    {
        durationFrames = 0;
        var nodeCount = ReadI32(data, absTmlb + 8);
        if (nodeCount <= 0 || nodeCount > MaxNodeCount)
            return;

        var tracks = new Dictionary<ushort, (int Offset, int Size)>();
        var commands = new Dictionary<ushort, SgbTimelineCommand>();
        var tmacOffsets = new List<int>();

        var p = absTmlb + 12;
        for (var n = 0; n < nodeCount; n++)
        {
            if (p + 8 > safeEnd)
                break;

            var magic = ReadTag(data, p);
            var size = ReadI32(data, p + 4);
            if (size < 8 || p + size > safeEnd)
                break;

            if (magic == "TMDH" && size >= 16)
            {
                durationFrames = ReadU16(data, p + 12);
            }
            else if (magic == "TMAC" && size >= 28)
            {
                tmacOffsets.Add(p);
            }
            else if (magic == "TMTR" && size >= 20)
            {
                var id = ReadU16(data, p + 8);
                tracks[id] = (p, size);
            }
            else if (magic != "TMAL" && size >= 12)
            {
                var cmd = ParseCommand(data, p, size, magic);
                commands[cmd.Id] = cmd;
            }

            p += size;
        }

        for (var i = 0; i < tmacOffsets.Count; i++)
        {
            var mp = tmacOffsets[i];
            var timeSlot = (int)ReadU16(data, mp + 10);
            var tracksOff = ReadI32(data, mp + 20);
            var tracksCnt = ReadI32(data, mp + 24);
            var instId = timeToInst.TryGetValue(timeSlot, out var mapped) ? mapped : -1;

            var cmdList = new List<SgbTimelineCommand>();
            if (tracksOff >= 0 && tracksCnt > 0 && tracksCnt <= 512)
            {
                var listStart = mp + 8 + tracksOff;
                if (InBounds(safeEnd, listStart, tracksCnt * 2))
                {
                    for (var j = 0; j < tracksCnt; j++)
                    {
                        var trId = ReadU16(data, listStart + j * 2);
                        if (!tracks.TryGetValue(trId, out var tr))
                            continue;

                        var cmdOff = ReadI32(data, tr.Offset + 12);
                        var cmdCnt = ReadI32(data, tr.Offset + 16);
                        if (cmdOff < 0 || cmdCnt <= 0 || cmdCnt > 512)
                            continue;

                        var cmdListStart = tr.Offset + 8 + cmdOff;
                        if (!InBounds(safeEnd, cmdListStart, cmdCnt * 2))
                            continue;

                        for (var c = 0; c < cmdCnt; c++)
                        {
                            var cid = ReadU16(data, cmdListStart + c * 2);
                            if (commands.TryGetValue(cid, out var cmd))
                                cmdList.Add(cmd);
                        }
                    }
                }
            }

            actions.Add(new SgbTimelineActorAction(timeSlot, instId, cmdList));
        }
    }

    private static SgbTimelineCommand ParseCommand(ReadOnlySpan<byte> data, int p, int size, string magic)
    {
        var id = ReadU16(data, p + 8);
        var time = ReadU16(data, p + 10);
        var duration = size >= 16 ? ReadI32(data, p + 12) : 0;

        if (magic == "C055" && size >= 28)
            return new SgbTimelineCommand(magic, id, time, duration, Enabled: ReadI32(data, p + 20));

        if (magic == "C018" && size >= 56)
        {
            var tr = new Vector3(ReadF32(data, p + 20), ReadF32(data, p + 24), ReadF32(data, p + 28));
            var rot = new Vector3(ReadF32(data, p + 32), ReadF32(data, p + 36), ReadF32(data, p + 40));
            var scale = new Vector3(ReadF32(data, p + 44), ReadF32(data, p + 48), ReadF32(data, p + 52));
            return new SgbTimelineCommand(magic, id, time, duration, Translation: tr, Rotation: rot, Scale: scale);
        }

        if (magic == "C019" && size >= 24)
            return new SgbTimelineCommand(magic, id, time, duration, Visibility: ReadI32(data, p + 20));

        var rawParam = size >= 24 ? ReadI32(data, p + 20) : (int?)null;
        return new SgbTimelineCommand(magic, id, time, duration, RawParam: rawParam);
    }

    private static bool MatchTag(ReadOnlySpan<byte> data, int offset, string tag)
    {
        if (!InBounds(data.Length, offset, 4))
            return false;
        return data[offset] == (byte)tag[0]
            && data[offset + 1] == (byte)tag[1]
            && data[offset + 2] == (byte)tag[2]
            && data[offset + 3] == (byte)tag[3];
    }

    private static string ReadTag(ReadOnlySpan<byte> data, int offset) =>
        Encoding.ASCII.GetString(data.Slice(offset, 4));

    private static int ReadI32(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadInt32LittleEndian(data.Slice(offset, 4));

    private static ushort ReadU16(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(offset, 2));

    private static float ReadF32(ReadOnlySpan<byte> data, int offset) =>
        BinaryPrimitives.ReadSingleLittleEndian(data.Slice(offset, 4));

    private static bool InBounds(int length, int offset, int size) =>
        offset >= 0 && size >= 0 && offset <= length && size <= length - offset;
}
