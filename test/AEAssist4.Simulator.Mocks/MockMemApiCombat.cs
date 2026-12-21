using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Simulation;
using Dalamud.Game.ClientState.Objects.Types;

namespace AEAssist4.Simulator.Mocks;

// IMemApiCombat 的模拟实现：从模拟战斗世界读取移动、可选中、GCD 剩余与 Boss/假人分类，避免触碰客户端内存或 Lumina 表。
public sealed class MockMemApiCombat(SimulatedCombatWorld world) : IMemApiCombat
{
    private const uint TrainingDummyNameId = 541;

    public float LastGcdRemainingMs() => world.GetRemainingGCDMs();

    public bool IsBehind(IBattleChara? target)
        => TryComputePositionalAngle(target, out var angle) && angle < 45f;

    public bool IsFront(IBattleChara? target)
        => TryComputePositionalAngle(target, out var angle) && angle > 135f;

    public bool IsFlanking(IBattleChara? target)
        => TryComputePositionalAngle(target, out var angle) && angle is >= 45f and <= 135f;

    private bool TryComputePositionalAngle(IBattleChara? target, out float angleDeg)
    {
        angleDeg = 0f;
        if (target == null || world.IsSourceLost)
            return false;

        var delta = target.Position - world.Player.PositionYalms;
        var flat = new Vector3(delta.X, 0f, delta.Z);
        if (flat.LengthSquared() < 0.000001f)
            return false;

        var forward = new Vector3(MathF.Sin(target.Rotation), 0f, MathF.Cos(target.Rotation));
        angleDeg = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(flat), forward), -1f, 1f)) * 57.29578f;
        return true;
    }

    public bool? IsMoving() => world.IsSourceLost ? null : world.Player.IsMoving;

    public void SetRotation(float rotation)
    {
        if (!float.IsFinite(rotation) || world.IsSourceLost)
            return;
        var normalized = rotation % (2 * MathF.PI);
        if (normalized < 0)
            normalized += 2 * MathF.PI;
        world.SetPlayer(world.Player with { FacingRadians = normalized });
    }

    public void FaceTarget(IBattleChara? target)
    {
        if (target == null || world.IsSourceLost)
            return;
        var dir = target.Position - world.Player.PositionYalms;
        SetRotation(MathF.Atan2(dir.X, dir.Z));
    }

    public void FaceAwayFromTarget(IBattleChara? target)
    {
        if (target == null || world.IsSourceLost)
            return;
        var dir = world.Player.PositionYalms - target.Position;
        SetRotation(MathF.Atan2(dir.X, dir.Z));
    }

    public void SetAutoMove(bool enable) { }

    public float CurrentHpPercent(IBattleChara? chara) =>
        chara is { MaxHp: > 0 } ? (float)chara.CurrentHp / chara.MaxHp : 0f;

    public bool IsTargetable(ICharacter? chara) => chara?.IsTargetable ?? false;

    public byte Role(ICharacter? chara)
    {
        if (chara is null || world.IsSourceLost)
            return 0;
        if (chara.GameObjectId == world.Player.ObjectId && world.Player.Role is { } playerRole)
            return (byte)playerRole;
        if (world.TryGetEntity(chara.GameObjectId, out var entity) && entity.Snapshot.Role is { } entityRole)
            return (byte)entityRole;
        foreach (var member in world.Party)
        {
            if (member.ObjectId == chara.GameObjectId && member.Role is { } partyRole)
                return (byte)partyRole;
        }
        return 0;
    }

    public bool IsBoss(IBattleChara? chara)
    {
        if (chara == null || world.IsSourceLost)
            return false;
        if (chara.NameId == TrainingDummyNameId)
            return true;
        if (world.TryGetEntity(chara.GameObjectId, out var entity) && entity.Snapshot.IsBoss is { } declaredBoss)
            return declaredBoss;
        var playerMaxHp = world.Player.MaxHp;
        return playerMaxHp > 0 && chara.MaxHp >= (ulong)playerMaxHp * 20;
    }

    public bool IsDummy(IBattleChara? chara) => chara is not null && chara.NameId == TrainingDummyNameId;
}
