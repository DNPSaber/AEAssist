using AEAssist4.Framework.MemApi;
using AEAssist4.Simulation;
using Dalamud.Game.ClientState.Objects.Types;

namespace AEAssist4.Simulator.Mocks;

// IMemApiCombat 的模拟实现：从模拟战斗世界读取移动、可选中、GCD 剩余与 Boss/假人分类，避免触碰客户端内存或 Lumina 表。
public sealed class MockMemApiCombat(SimulatedCombatWorld world) : IMemApiCombat
{
    private const uint TrainingDummyNameId = 541;

    public float LastGcdRemainingMs() => world.GetRemainingGCDMs();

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
