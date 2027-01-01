using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.Framework.MemApi;

namespace AEAssist4.Framework.Automation;

// 单个可配置的辅助动作；阈值、状态或范围由其触发条件解释。
internal sealed record PhantomAction(uint Id, bool IsGcd, PhantomTrigger Trigger, uint Parameter = 0,
    long MinimumIntervalMs = 0, PhantomWeakness Weakness = PhantomWeakness.None, int WeaknessPotency = 0,
    PhantomMitigation Mitigation = PhantomMitigation.None, ActionDamageType? DamageType = null, int MitigationRadius = 0,
    bool OptInOnly = false, bool IsRisky = false)
{
    public ActionCatalogKey Key { get; } = new($"{DutyActionAutomation.KeyPrefix}{Id}");
    public bool TargetsDead => Trigger == PhantomTrigger.Raise;
    // 复活由框架复活流程统一处理（与常规/多变复活共享优先级与落地防重）。
    public bool HandledByRaise => TargetsDead;
    public PhantomOptionDefinition[] Options { get; } = PhantomOptionDefinition.Describe(Id, Trigger, (int)Parameter);

    public PhantomActionPolicy Policy(DutyActionSettings settings) =>
        new(this, settings.OccultCrescentConditions.GetValueOrDefault(Id));
}

// 已知伤害来临时，按实际保护对象决定施法目标。
internal enum PhantomMitigation : byte
{
    None,
    Self,
    Party,
    Ally,
    Counterattack
}

// 魔侦测揭示的四种弱点，以 Status 表的行号表示。
internal enum PhantomWeakness : uint
{
    None = 0,
    Fire = 5322,
    Ice = 5323,
    Lightning = 5324,
    Wind = 5325
}
