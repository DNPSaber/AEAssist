using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.TankSupportBar;

/// <summary>职业和模式对应的基础技能，派发时由宿主处理技能替换。</summary>
public readonly record struct TankSupportActionSelection(
    JobId Job, uint BaseActionId, TankSupportMode Mode, bool SupportsCover);
