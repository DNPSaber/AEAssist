using static AEAssist4.Jobs.BlueMage.BlueMageGaugeModel;
using static AEAssist4.Jobs.BlueMage.BlueMageJobFacts;

namespace AEAssist4.Jobs.BlueMage;

/// <summary>
/// 结算青魔法师专属模拟机制：月之笛狂战士化副作用、怒发冲冠/口笛/哔哩哔哩消耗与增威、
/// 穿甲散弹连击增伤、断罪飞翔四段蓄力、醒梦回蓝与即刻咏唱。
/// </summary>
internal sealed class BlueMageSimulationHooks : IJobSimulationHooks
{
    public bool? EvaluateCondition(uint actionId, ISimulatedWorldView world)
    {
        // 显式副作用状态或月之笛结束后的 15 秒窗口期间封锁全部行动。
        if (world.HasPlayerStatus(WaningNocturneStatus) || world.HasPlayerStatus(DiamondbackStatus))
            return false;

        if (!world.HasPlayerStatus(WaxingNocturneStatus)
            && world.TryReadCustomGaugeField(WaningStartSlot, out var waningStart)
            && world.TryReadCustomGaugeField(WaningEndSlot, out var waningEnd)
            && waningEnd > waningStart
            && world.NowMs >= waningStart
            && world.NowMs < waningEnd)
        {
            return false;
        }

        return null;
    }

    public int? AdjustPotency(uint actionId, int basePotency, ISimulatedWorldView world)
    {
        if (actionId == 18323)
        {
            var stacks = Math.Clamp(world.PlayerStatusStacks(SurpanakhaFuryStatus), 0, 3);
            return basePotency + stacks * 100;
        }

        var potency = (float)basePotency;
        var modified = false;

        if (actionId == 34576 && world.PlayerStatusStacks(WingedReprobationStatus) >= 3)
        {
            potency = 400f;
            modified = true;
        }
        else if (actionId == 34574 && world.HasPlayerStatus(WingedRedemptionStatus))
        {
            potency = 440f;
            modified = true;
        }
        else if (actionId == 23285 && world.HasPlayerStatus(MimicryDpsStatus))
        {
            potency = 100f;
            modified = true;
        }
        else if (actionId == 11400 && world.HasTargetStatus(StunStatus))
        {
            potency = 450f;
            modified = true;
        }
        else if (actionId == 34563 && world.HasPlayerStatus(MightyGuardStatus))
        {
            potency = 220f;
            modified = true;
        }

        if (IsMagicalDirectSpell(actionId) && world.HasPlayerStatus(BristleStatus))
        {
            potency *= 1.5f;
            modified = true;
        }
        else if (IsPhysicalSpell(actionId))
        {
            if (world.HasPlayerStatus(TingleStatus))
            {
                potency += 100f;
                modified = true;
            }
            if (world.HasPlayerStatus(HarmonizeStatus))
            {
                potency *= 1.8f;
                modified = true;
            }
        }

        return modified ? (int)MathF.Round(potency) : null;
    }

    public void ApplyAfterAction(uint actionId, ISimulatedWorldView world, ISimulatedWorldMutator mutator)
    {
        // 穿甲散弹连击：每段叠加至多 3 层（+50%/层），打出任意其他技能立刻清除。
        if (actionId == 18323)
        {
            var nextStacks = (byte)Math.Min(3, world.PlayerStatusStacks(SurpanakhaFuryStatus) + 1);
            mutator.ApplyPlayerStatus(SurpanakhaFuryStatus, SurpanakhaBuffDurationMs, nextStacks);
        }
        else if (world.HasPlayerStatus(SurpanakhaFuryStatus))
        {
            mutator.RemovePlayerStatus(SurpanakhaFuryStatus);
        }

        // 怒发冲冠与口笛互斥。
        if (actionId == 11393)
            mutator.RemovePlayerStatus(HarmonizeStatus);
        else if (actionId == 18309)
            mutator.RemovePlayerStatus(BristleStatus);

        // 怒发冲冠消耗于任意魔法攻击/DoT（含怒发冲冠自己之外的进攻魔法）。
        if (IsMagicalSpellConsumingBristle(actionId) && world.HasPlayerStatus(BristleStatus))
            mutator.RemovePlayerStatus(BristleStatus);

        // 口笛与哔哩哔哩消耗于物理攻击魔法。
        if (IsPhysicalSpell(actionId))
        {
            if (world.HasPlayerStatus(HarmonizeStatus))
                mutator.RemovePlayerStatus(HarmonizeStatus);
            if (world.HasPlayerStatus(TingleStatus))
                mutator.RemovePlayerStatus(TingleStatus);
        }

        switch (actionId)
        {
            case 11415: // 月之笛：15s 狂战士化后接 15s 副作用锁技能窗口。
                var startMs = (int)Math.Min(int.MaxValue, world.NowMs + WaxingNocturneDurationMs);
                var endMs = (int)Math.Min(int.MaxValue, world.NowMs + WaxingNocturneDurationMs + WaningNocturneDurationMs);
                mutator.TryWriteCustomGaugeField(WaningStartSlot, startMs);
                mutator.TryWriteCustomGaugeField(WaningEndSlot, endMs);
                break;

            case 11424: // 超硬化解除狂战士化并清除延迟副作用。
                mutator.TryWriteCustomGaugeField(WaningStartSlot, 0);
                mutator.TryWriteCustomGaugeField(WaningEndSlot, 0);
                break;

            case 34576: // 断罪飞翔：前 3 次重置冷却并叠层，第 4 次转完美神的祝福（10s）。
                var stacks = world.PlayerStatusStacks(WingedReprobationStatus);
                if (stacks < 3)
                {
                    mutator.ApplyPlayerStatus(WingedReprobationStatus, WingedReprobationDurationMs, (byte)(stacks + 1));
                    mutator.AdvanceActionRecastMs(34576, WingedReprobationRecastMs);
                }
                else
                {
                    mutator.RemovePlayerStatus(WingedReprobationStatus);
                    mutator.ApplyPlayerStatus(WingedRedemptionStatus, WingedRedemptionDurationMs);
                }
                break;

            case 7561: // 即刻咏唱
                mutator.ApplyPlayerStatus(SwiftcastStatus, SwiftcastDurationMs);
                break;

            case 7562: // 醒梦
                mutator.ApplyPlayerStatus(LucidStatus, LucidDurationMs);
                mutator.ModifyMp(3850);
                break;
        }
    }

    private static bool IsMagicalDirectSpell(uint actionId) => actionId is
        11385 or // 水炮
        18308 or // 音爆
        23275 or // 斗灵弹
        23285 or // 马特拉魔术
        34574 or // 加强信音
        18305 or // 魔法锤
        34578 or // 糖果手杖
        11386 or // 苦闷之歌
        23265 or // 哔哩哔哩
        11419 or // 寒冰咆哮
        23282 or // 水力吸引
        23278;   // 冰焰

    private static bool IsMagicalSpellConsumingBristle(uint actionId) =>
        IsMagicalDirectSpell(actionId) || actionId is 34567 or 34579;

    private static bool IsPhysicalSpell(uint actionId) => actionId is
        11400 or // 锋利菜刀
        34563 or // 哥布林乱拳
        23264 or // 渔叉三段
        34576 or // 断罪飞翔
        11407;   // 终极针
}
