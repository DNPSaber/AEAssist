using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Modules;
using AEAssist4.Framework.Services;

namespace AEAssist4.TankSupportBar;

/// <summary>只保留当前帧的玩家与小队成员值，不依赖战斗调度服务。</summary>
[Service]
public sealed class TankSupportFrameState : ICombatFrameConsumer
{
    private readonly Configuration _configuration;
    private readonly TankSupportPartySlot[] _party = new TankSupportPartySlot[9];

    public TankSupportFrameState(Configuration configuration)
    {
        _configuration = configuration;
    }

    // 支援栏启用且当前是坦克时，脱战也不得跳过小队采样；否则浮层会退化成 7 个空槽。
    public bool RequiresFullFrameSampling =>
        _configuration.TankSupportBar.Enabled &&
        PlayerJob is { } job && TankSupportActions.IsTank(job);

    public bool HasFrame { get; private set; }
    public ulong PlayerObjectId { get; private set; }
    public JobId? PlayerJob { get; private set; }
    public Vector3? PlayerPosition { get; private set; }
    public float PlayerHitboxRadius { get; private set; }
    public bool PlayerDead { get; private set; }

    // 即使两次读取之间切走再切回骑士，也要丢弃先前的保护模式。
    internal long JobRevision { get; private set; }

    public void OnCombatFrame(in CombatFrame frame, bool isCombatPaused, bool isCombatStopped)
    {
        Array.Clear(_party);
        foreach (var member in frame.Party.Span)
        {
            if (member.Slot is not (>= 1 and <= 8))
                continue;

            var slot = (byte)member.Slot;
            _party[slot] = new(slot, member.ObjectId, member.JobId, member.CurrentHp ?? 0,
                member.MaxHp ?? 0, member.IsDead == true, member.PositionYalms, member.HitboxRadiusYalms ?? 0,
                member.IsTargetable != false);
        }

        var player = frame.Player;
        if (PlayerJob != player.JobId)
            JobRevision++;
        PlayerJob = player.JobId;
        PlayerObjectId = player.ObjectId;
        PlayerPosition = player.PositionYalms;
        PlayerHitboxRadius = player.HitboxRadiusYalms ?? 0.5f;
        PlayerDead = player.IsDead == true;
        HasFrame = true;
    }

    public void OnFrameUnavailable()
    {
        HasFrame = false;
        Array.Clear(_party);
        if (PlayerJob is not null)
            JobRevision++;
        PlayerJob = null;
        PlayerObjectId = 0;
        PlayerPosition = null;
        PlayerHitboxRadius = 0;
        PlayerDead = false;
    }

    public bool TryGetPartySlot(byte slot, out TankSupportPartySlot member)
    {
        member = slot is >= 1 and <= 8 ? _party[slot] : default;
        return member.ObjectId != 0;
    }
}
