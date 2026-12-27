using System.Collections.Frozen;

namespace AEAssist4.Jobs;

/// <summary>技能位置锁定静态目录（21 个三段极限技、龙骑士跳跃/高跳与幻影职业技能 OccultJump，零堆分配查询）。</summary>
public static class ActionPositionLockCatalog
{
    /// <summary>收录的位置锁定技能数量。</summary>
    public const int Count = 24;

    private static readonly FrozenDictionary<uint, float> LocksSec = Build();

    /// <summary>尝试查询指定技能的位置锁定时长（秒）；未收录时返回 false 且输出 0。</summary>
    public static bool TryGetPositionLockSec(uint actionId, out float lockSec)
    {
        if (actionId != 0 && LocksSec.TryGetValue(actionId, out lockSec))
            return true;

        lockSec = 0f;
        return false;
    }

    /// <summary>查询指定技能的位置锁定时长（秒）；未收录时返回 0。</summary>
    public static float GetPositionLockSec(uint actionId) =>
        actionId != 0 && LocksSec.TryGetValue(actionId, out var lockSec) ? lockSec : 0f;

    /// <summary>查询指定技能的位置锁定时长（毫秒，四舍五入为整数）；未收录时返回 0。</summary>
    public static int GetPositionLockMs(uint actionId) =>
        TryGetPositionLockSec(actionId, out var lockSec) ? (int)MathF.Round(lockSec * 1000f) : 0;

    private static FrozenDictionary<uint, float> Build() => new Dictionary<uint, float>(Count)
    {
        [92u] = 0.33f, // DRG.Jump
        [199u] = 3.77f, // PLD.LastBastion
        [202u] = 3.67f, // MNK.FinalHeaven
        [205u] = 6.87f, // BLM.Meteor
        [208u] = 8.0f, // WHM.PulseOfLife
        [4240u] = 3.77f, // WAR.LandWaker
        [4241u] = 3.77f, // DRK.DarkForce
        [4242u] = 3.67f, // DRG.DragonsongDive
        [4243u] = 3.67f, // NIN.Chimatsuri
        [4244u] = 4.5f, // BRD.SagittariusArrow
        [4245u] = 4.5f, // MCH.SatelliteBeam
        [4246u] = 6.87f, // SMN.Teraflare
        [4247u] = 8.0f, // SCH.AngelFeathers
        [4248u] = 8.0f, // AST.AstralStasis
        [7861u] = 3.67f, // SAM.DoomOfTheLiving
        [7862u] = 6.87f, // RDM.VermilionScourge
        [16478u] = 0.33f, // DRG.HighJump
        [17105u] = 3.77f, // GNB.GunmetalSoul
        [17106u] = 4.5f, // DNC.CrimsonLotus
        [24858u] = 3.67f, // RPR.TheEnd
        [24859u] = 8.0f, // SGE.TechneMakre
        [34866u] = 3.67f, // VPR.WorldSwallower
        [34867u] = 6.87f, // PCT.ChromaticFantasy
        [49077u] = 2.5f, // PhantomID.OccultJump
    }.ToFrozenDictionary();
}
