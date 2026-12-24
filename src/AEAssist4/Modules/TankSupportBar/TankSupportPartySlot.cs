using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;

namespace AEAssist4.TankSupportBar;

/// <summary>从当前战斗帧复制的小队成员值。</summary>
public readonly record struct TankSupportPartySlot(
    byte Slot, ulong ObjectId, JobId? JobId, uint CurrentHp, uint MaxHp, bool IsDead,
    Vector3? PositionYalms, float HitboxRadiusYalms, bool Targetable);
