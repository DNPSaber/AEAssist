using AEAssist4.Jobs.Dragoon;
using AEAssist4.Jobs.Monk;
using AEAssist4.Jobs.Ninja;
using AEAssist4.Jobs.Reaper;
using AEAssist4.Jobs.Samurai;
using AEAssist4.Jobs.Viper;

namespace AEAssist4.Jobs;

/// <summary>六近战职业技能的纯静态身位事实映射（0=无, 1=背, 2=侧, 3=正）。</summary>
public static class JobActionPositional
{
    /// <summary>无身位要求。</summary>
    public const byte None = 0;
    /// <summary>背面身位。</summary>
    public const byte Rear = 1;
    /// <summary>侧面身位。</summary>
    public const byte Flank = 2;
    /// <summary>正面身位。</summary>
    public const byte Front = 3;

    /// <summary>近战共通技能“真北”的动作 ID。</summary>
    public const uint TrueNorthActionId = 7546;
    /// <summary>近战共通状态“真北”的状态 ID。</summary>
    public const uint TrueNorthStatusId = 1250;

    /// <summary>将近战技能 ID 映射为身位要求常量（未命中或 0 返回 <see cref="None"/>）。</summary>
    public static byte Of(uint actionId)
    {
        if (actionId == 0)
            return None;

        if (actionId == MonkJobFacts.DemolishId
            || actionId == DragoonJobFacts.ChaosThrustId
            || actionId == DragoonJobFacts.ChaoticSpringId
            || actionId == DragoonJobFacts.WheelingThrustId
            || actionId == NinjaActions.AeolianEdge.CanonicalId
            || actionId == NinjaActions.TrickAttack.CanonicalId
            || actionId == SamuraiActions.Gekko.CanonicalId
            || actionId == ReaperJobFacts.GallowsId
            || actionId == ReaperJobFacts.ExecutionersGallowsId
            || actionId == ViperActions.HindstingStrike.CanonicalId
            || actionId == ViperActions.HindsbaneFang.CanonicalId
            || actionId == ViperActions.SwiftskinsCoil.CanonicalId)
        {
            return Rear;
        }

        if (actionId == MonkJobFacts.SnapPunchId
            || actionId == MonkJobFacts.PouncingCoeurlId
            || actionId == DragoonJobFacts.FangAndClawId
            || actionId == NinjaActions.ArmorCrush.CanonicalId
            || actionId == SamuraiActions.Kasha.CanonicalId
            || actionId == ReaperJobFacts.GibbetId
            || actionId == ReaperJobFacts.ExecutionersGibbetId
            || actionId == ViperActions.FlankstingStrike.CanonicalId
            || actionId == ViperActions.FlanksbaneFang.CanonicalId
            || actionId == ViperActions.HuntersCoil.CanonicalId)
        {
            return Flank;
        }

        return None;
    }

    /// <summary>
    /// 返回近战身位技能未命中身位时的威力损失（7.x 基准口径）；无身位要求的技能返回 0。
    /// 各职业技能表以命中身位后的威力为基准，模拟世界启用身位结算时从此值扣减。
    /// </summary>
    public static float MissedPotencyPenalty(uint actionId)
    {
        if (actionId == 0)
            return 0f;

        if (actionId == MonkJobFacts.DemolishId
            || actionId == MonkJobFacts.SnapPunchId
            || actionId == MonkJobFacts.PouncingCoeurlId
            || actionId == NinjaActions.AeolianEdge.CanonicalId
            || actionId == NinjaActions.ArmorCrush.CanonicalId
            || actionId == ReaperJobFacts.GibbetId
            || actionId == ReaperJobFacts.GallowsId
            || actionId == ReaperJobFacts.ExecutionersGibbetId
            || actionId == ReaperJobFacts.ExecutionersGallowsId
            || actionId == ViperActions.FlankstingStrike.CanonicalId
            || actionId == ViperActions.FlanksbaneFang.CanonicalId
            || actionId == ViperActions.HindstingStrike.CanonicalId
            || actionId == ViperActions.HindsbaneFang.CanonicalId)
        {
            return 60f;
        }

        if (actionId == SamuraiActions.Gekko.CanonicalId
            || actionId == SamuraiActions.Kasha.CanonicalId
            || actionId == ViperActions.HuntersCoil.CanonicalId
            || actionId == ViperActions.SwiftskinsCoil.CanonicalId)
        {
            return 50f;
        }

        if (actionId == DragoonJobFacts.ChaosThrustId
            || actionId == DragoonJobFacts.ChaoticSpringId
            || actionId == DragoonJobFacts.WheelingThrustId
            || actionId == DragoonJobFacts.FangAndClawId)
        {
            return 40f;
        }

        if (actionId == NinjaActions.TrickAttack.CanonicalId)
            return 100f;

        return 0f;
    }
}
