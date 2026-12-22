using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.ACR.Common;

/// <summary>
/// 跟踪「强制压到 1 血」机制（如佐迪亚克「悲痛」），在机制掉血后暂缓自动无敌，避免把机制 1 血误当濒死。
/// 状态由每个循环实例持有，在重置/读写档时清空。
/// </summary>
public sealed class TankHpToOneTracker
{
    private const long SuppressWindowMs = 6_000;

    private readonly int _emergencyHpPercent;
    private long _suppressUntilMs = long.MinValue;
    private bool _sawLowHp;

    /// <summary>按职业自动减伤无敌阈值配置抑制解除线（默认 12%）。</summary>
    public TankHpToOneTracker(int emergencyHpPercent = 12)
    {
        _emergencyHpPercent = emergencyHpPercent is >= 1 and <= 100 ? emergencyHpPercent : 12;
    }

    /// <summary>清空跟踪状态（切换/重载循环时调用）。</summary>
    public void Reset()
    {
        _suppressUntilMs = long.MinValue;
        _sawLowHp = false;
    }

    /// <summary>
    /// 观测当前帧：已知强制 1 血技能结算或玩家 HP 恰为 1 时开启/续期抑制窗；
    /// 血量恢复到 12% 以上且本帧没有命中名单的技能时清除抑制窗。
    /// </summary>
    public void Observe(ICombatFrame frame)
    {
        var now = frame.Header.SampledAtMs;
        var player = frame.Player;
        var observedPercent = FrameQuery.HpPercent(player);
        var sawKnownAction = false;
        var events = frame.Events.Events.Span;
        for (var i = 0; i < events.Length; i++)
        {
            ref readonly var ev = ref events[i];
            if (ev.Kind is not (CombatEventKind.ActionEffect or CombatEventKind.CastFinished))
                continue;
            // 只点名单个/部分队员的 1 血技能，不应因他人命中而给无关坦克加抑制窗。
            // ActionEffect 的目标只是首个命中目标，玩家是否受击看完整命中列表的 TargetsLocalPlayer；
            // CastFinished 带的目标则是读条目标，可直接按是否指向自己判断。
            if (ev.Kind == CombatEventKind.ActionEffect)
            {
                if (!ev.TargetsLocalPlayer
                    && ev.TargetObjectId is { } target
                    && target != 0
                    && target != ev.ActorObjectId
                    && target != player.ObjectId)
                    continue;
            }
            else if (ev.TargetObjectId is { } castTarget
                && castTarget != 0
                && castTarget != ev.ActorObjectId
                && castTarget != player.ObjectId)
                continue;
            if (ev.ActionId == 0 || ev.ActorObjectId == player.ObjectId || !IsKnownHpToOneAction(ev.ActionId))
                continue;
            _suppressUntilMs = Math.Max(_suppressUntilMs, now + SuppressWindowMs);
            sawKnownAction = true;
        }

        if (player.CurrentHp == 1)
        {
            // 强制 1 血机制留下的 1 HP，不按低血量濒死处理。
            _suppressUntilMs = Math.Max(_suppressUntilMs, now + SuppressWindowMs);
            _sawLowHp = true;
            return;
        }

        if (observedPercent is { } percent && percent <= _emergencyHpPercent)
            _sawLowHp = true;
        else if (sawKnownAction)
            _sawLowHp = false;

        // 事件后血量快照可能晚很多帧才落地；在真正见到低血量并恢复之前，不要提前清窗。
        if (!sawKnownAction
            && _sawLowHp
            && observedPercent is { } recoveredPercent
            && recoveredPercent > _emergencyHpPercent)
        {
            _suppressUntilMs = long.MinValue;
            _sawLowHp = false;
        }
    }

    /// <summary>
    /// 当前帧是否应暂缓自动无敌：玩家 HP 恰为 1，或刚被已知强制 1 血技能命中且血量仍在自动减伤阈值内。
    /// </summary>
    public bool IsSuppressed(ICombatFrame frame)
    {
        Observe(frame);
        if (frame.Player.CurrentHp == 1)
            return true;

        var hpPercent = FrameQuery.HpPercent(frame.Player);
        if (hpPercent is not { } percent)
            return false;

        if (percent > _emergencyHpPercent)
            return false;

        return frame.Header.SampledAtMs <= _suppressUntilMs;
    }

    // 名单来自 FFXIV 游戏数据（Lumina Action 表）与 wiki 的「HP to 1」机制页（FFXIV Wiki / Final Fantasy Wiki）。
    private static bool IsKnownHpToOneAction(uint actionId) => actionId switch
    {
        // Kokytos — Zodiark (The Dark Inside / The Minstrel's Ballad: Zodiark's Fall)
        27687 or 27743 or 27744 => true,
        // Charybdis — Alte Roite (Deltascape V1.0), Exdeath (Deltascape V4.0 Savage) and Omega (Alphascape V3.0)
        7891 or 9179 or 9251 or 12910 or 12936 => true,
        // Heartless Angel / Heartless Archangel — Kefka (Sigmascape V4.0 Savage)
        10490 or 10491 => true,
        // Hell Wind — Forgall (The Weeping City of Mhach) and Voidwalker (Eden's Gate: Descent)
        6091 or 15973 or 15974 or 15975 or 16563 or 16564 or 16565 => true,
        // Photon — Cruise Chaser (Alexander - The Heart of the Creator)
        6742 or 6743 or 6771 or 6772 => true,
        // Bowels of Agony — Chaos (Alphascape V1.0)
        12649 or 12682 or 12822 => true,
        // Cleansing Strike — Thunder God (The Orbonne Monastery)
        14161 or 14420 => true,
        // Zanma Zanmai — Gilgamesh (Kugane Ohashi)
        12788 or 14404 => true,
        // Terror Unleashed — Warrior of Light (The Seat of Sacrifice)
        20233 or 20263 => true,
        // Abyssal Nox — Zeromus (The Abyssal Fracture)
        35575 or 35647 => true,
        // Hell's Judgment — Oracle of Darkness (Eden's Promise: Eternity / Futures Rewritten Ultimate)
        22767 or 40265 => true,
        // Cryptcall — Ixtab (The Drowned City of Skalla / Rank S mark)
        17847 or 43265 => true,
        // Conception / Immortal Conception — Hephaistos (Abyssos: The Eighth Circle Savage)
        31152 => true,
        // Navigator's Dagger — Llymlaen (Thaleia)
        34875 => true,
        // Charybdistopia — The Tyrant (AAC Heavyweight M3)
        46039 or 46117 => true,
        // Cataclysmic Blade / Cataclysmic Vortex — Windurst: The Third Walk
        49161 or 49162 or 49163 or 49121 or 49122 or 49123 => true,
        // Earthquake — Chaos (Dancing Mad Ultimate; action rows are hidden/reserved, cactbot calls it BAFA)
        47866 or 50545 or 50546 => true,
        _ => false
    };
}
