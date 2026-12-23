using AEAssist4.Framework.MemApi;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 在独立测试进程中以安装的 SDK 结构验证有界原生数据复制与伤害槽位解析。
public sealed unsafe class EnemyAoePacketTests
{
    [Fact]
    public void NativeCopyAcceptsUniqueDamageTargetsAndRejectsInvalidPointers()
    {
        Assert.Equal(0x28, sizeof(ActionEffectHandler.Header));
        Assert.Equal(64, sizeof(ActionEffectHandler.TargetEffects));
        Assert.Equal(8, sizeof(GameObjectId));
        var meta = new ActionEffectHandler.Header { ActionId = 400, ActionType = (byte)ActionType.Action, NumTargets = 5 };
        var effects = stackalloc ActionEffectHandler.TargetEffects[5];
        var targets = stackalloc ulong[] { 101, 102, 103, 104, 104 };
        new Span<ActionEffectHandler.TargetEffects>(effects, 5).Clear();
        for (var index = 0; index < 5; index++)
            effects[index].Effects[0] = new ActionEffectHandler.Effect { Type = 3, Value = 50 };
        effects[0].Effects[0] = new ActionEffectHandler.Effect { Type = 3, Param0 = 6 };

        Assert.True(MemApiEnemyActionEffects.TryReadDamagedTargets(20, &meta, effects, (GameObjectId*)targets, 9, out var recorded));
        Assert.Equal(new ulong[] { 101, 102, 103, 104 }, recorded.DamagedTargets.ToArray());

        effects[1].Effects[0] = new ActionEffectHandler.Effect { Type = 3, Value = 50, Param4 = 0x80 };
        Assert.False(MemApiEnemyActionEffects.TryReadDamagedTargets(20, &meta, effects, (GameObjectId*)targets, 9, out _));
        Assert.False(MemApiEnemyActionEffects.TryReadDamagedTargets(20, (ActionEffectHandler.Header*)1, effects, (GameObjectId*)targets, 9, out _));
        Assert.False(MemApiEnemyActionEffects.TryReadDamagedTargets(20, &meta, (ActionEffectHandler.TargetEffects*)1, (GameObjectId*)targets, 9, out _));
        meta.NumTargets = 33;
        Assert.False(MemApiEnemyActionEffects.TryReadDamagedTargets(20, &meta, effects, (GameObjectId*)targets, 9, out _));
    }

    [Fact]
    public void SharedActionEffectForwardingCapturesZeroSingleTargetAndLocalPlayerActions()
    {
        var clock = new TestClock { ElapsedMs = 500 };
        var interop = DispatchProxyStub.Create<Dalamud.Plugin.Services.IGameInteropProvider>((_, _) =>
            throw new NotSupportedException("Offline test host"));
        var player = DispatchProxyStub.Create<Dalamud.Game.ClientState.Objects.SubKinds.IPlayerCharacter>((method, _) =>
            method.Name == "get_EntityId" ? 1u : DispatchProxyStub.Default(method.ReturnType));
        var objects = DispatchProxyStub.Create<Dalamud.Plugin.Services.IObjectTable>((method, _) =>
            method.Name == "get_LocalPlayer" ? player : DispatchProxyStub.Default(method.ReturnType));

        using var effectsApi = new MemApiEnemyActionEffects(interop, clock);
        using var capture = new MemApiCombatEventCapture(interop, objects, clock, effectsApi);

        // 离线状态下 Start() 不抛异常且安全降级，不阻塞队列转发验证。
        Assert.NotNull(effectsApi.Start());
        capture.Start();
        Assert.False(capture.IsActionEffectHookActive);

        var zeroTargetHeader = new ActionEffectHandler.Header
        {
            ActionId = 9001,
            ActionType = (byte)ActionType.Action,
            NumTargets = 0
        };
        Assert.True(MemApiCombatEventCapture.TryDecodeActionEffect(20, &zeroTargetHeader, null, out var zeroActionId, out var zeroTarget));
        Assert.Equal(9001u, zeroActionId);
        Assert.Null(zeroTarget);

        var singleTargetHeader = new ActionEffectHandler.Header
        {
            ActionId = 9002,
            ActionType = (byte)ActionType.Action,
            NumTargets = 2
        };
        var singleEffects = stackalloc ActionEffectHandler.TargetEffects[2];
        new Span<ActionEffectHandler.TargetEffects>(singleEffects, 2).Clear();
        var targets = stackalloc ulong[] { 0xE0000000UL, 77UL };

        Assert.True(MemApiCombatEventCapture.TryDecodeActionEffect(20, &singleTargetHeader, (GameObjectId*)targets, out var singleActionId, out var singleTarget));
        Assert.Equal(9002u, singleActionId);
        Assert.Equal(77UL, singleTarget);

        // 本地玩家自身触发的战果同样入事件流（供三段式确认关联）。
        Assert.True(MemApiCombatEventCapture.TryDecodeActionEffect(1, &singleTargetHeader, (GameObjectId*)targets, out var localActionId, out var localTarget));
        Assert.Equal(9002u, localActionId);
        Assert.Equal(77UL, localTarget);

        // 验证 MemApiEnemyActionEffects 共享转发链路在 AoE 录制关闭时能把敌方与本地玩家战果送达采集器。
        Assert.NotNull(effectsApi.RegisterEventObserver(capture.OnActionEffect));
        capture.OnActionEffect(20, null, null, &singleTargetHeader, singleEffects, (GameObjectId*)targets);
        capture.OnActionEffect(1, null, null, &singleTargetHeader, singleEffects, (GameObjectId*)targets);
        capture.OnActionEffect(20, null, null, &zeroTargetHeader, null, null);

        Span<AEAssist4.CombatRoutine.Contracts.CombatEvent> events = new AEAssist4.CombatRoutine.Contracts.CombatEvent[4];
        var count = capture.CopyPendingEvents(events, out var overflowed);
        Assert.False(overflowed);
        Assert.Equal(3, count);
        Assert.Equal(AEAssist4.CombatRoutine.Contracts.CombatEventKind.ActionEffect, events[0].Kind);
        Assert.Equal(20UL, events[0].ActorObjectId);
        Assert.Equal(9002u, events[0].ActionId);
        Assert.Equal(77UL, events[0].TargetObjectId);
        Assert.Equal(AEAssist4.CombatRoutine.Contracts.CombatEventKind.ActionEffect, events[1].Kind);
        Assert.Equal(1UL, events[1].ActorObjectId);
        Assert.Equal(9002u, events[1].ActionId);
        Assert.Equal(77UL, events[1].TargetObjectId);
        Assert.Equal(AEAssist4.CombatRoutine.Contracts.CombatEventKind.ActionEffect, events[2].Kind);
        Assert.Equal(9001u, events[2].ActionId);
        Assert.Null(events[2].TargetObjectId);
    }

    [Fact]
    public void NativeCopyReadsPerTargetDamageAndMarksAbsorbedBlockedParried()
    {
        var meta = new ActionEffectHandler.Header { ActionId = 600, ActionType = (byte)ActionType.Action, NumTargets = 4 };
        var effects = stackalloc ActionEffectHandler.TargetEffects[4];
        var targets = stackalloc ulong[] { 201, 0xE0000000UL, 202, 203 };
        new Span<ActionEffectHandler.TargetEffects>(effects, 4).Clear();
        effects[0].Effects[0] = new ActionEffectHandler.Effect { Type = 3, Value = 120 };
        effects[0].Effects[1] = new ActionEffectHandler.Effect { Type = 3, Value = 30 };
        effects[2].Effects[0] = new ActionEffectHandler.Effect { Type = 3, Param0 = 6 };
        effects[3].Effects[0] = new ActionEffectHandler.Effect { Type = 6, Value = 10 };

        Assert.True(MemApiEnemyActionEffects.TryReadDamageHits(20, &meta, effects, (GameObjectId*)targets, 9, 201, 15, out var damage));
        Assert.Equal(600u, damage.ActionId);
        Assert.Equal(201UL, damage.TargetObjectId);
        Assert.Equal(150u, damage.Amount);
        Assert.Equal(15, damage.PreHitShieldPercent);
        Assert.False(damage.Absorbed);
        Assert.True(MemApiEnemyActionEffects.TryReadDamageHits(20, &meta, effects, (GameObjectId*)targets, 9, 202, 0, out var absorbed));
        Assert.Equal(0u, absorbed.Amount);
        Assert.True(absorbed.Absorbed);
        Assert.True(MemApiEnemyActionEffects.TryReadDamageHits(20, &meta, effects, (GameObjectId*)targets, 9, 203, 0, out var parried));
        Assert.True(parried.Parried);
        // 只采集本地玩家自己的受击：其他目标、空目标与非法来源均不入队。
        Assert.False(MemApiEnemyActionEffects.TryReadDamageHits(20, &meta, effects, (GameObjectId*)targets, 9, 999, 0, out _));
        Assert.False(MemApiEnemyActionEffects.TryReadDamageHits(20, &meta, effects, (GameObjectId*)targets, 9, 0, 0, out _));
        Assert.False(MemApiEnemyActionEffects.TryReadDamageHits(0, &meta, effects, (GameObjectId*)targets, 9, 201, 0, out _));
    }

    [Fact]
    public void DamageAboveUshortRangeUsesParam3HighBits()
    {
        // 100000 = 0x186A0：低 16 位 0x86A0 放进 Value，高 8 位 1 放进 Param3，Param4 置 0x40。
        var large = new ActionEffectHandler.Effect { Type = 3, Value = 0x86A0, Param3 = 1, Param4 = 0x40 };
        Assert.Equal(100_000u, MemApiEnemyActionEffects.DecodeDamage(in large));
        // 131072 = 0x20000：低 16 位为 0，仅靠高位还原，不能被当作无伤害。
        var multiple = new ActionEffectHandler.Effect { Type = 3, Value = 0, Param3 = 2, Param4 = 0x40 };
        Assert.Equal(131_072u, MemApiEnemyActionEffects.DecodeDamage(in multiple));
        var normal = new ActionEffectHandler.Effect { Type = 3, Value = 120 };
        Assert.Equal(120u, MemApiEnemyActionEffects.DecodeDamage(in normal));

        var meta = new ActionEffectHandler.Header { ActionId = 700, ActionType = (byte)ActionType.Action, NumTargets = 5 };
        var effects = stackalloc ActionEffectHandler.TargetEffects[5];
        var targets = stackalloc ulong[] { 201, 202, 203, 204, 205 };
        new Span<ActionEffectHandler.TargetEffects>(effects, 5).Clear();
        for (var i = 0; i < 5; i++)
            effects[i].Effects[0] = new ActionEffectHandler.Effect { Type = 3, Value = 0, Param3 = 2, Param4 = 0x40 };
        Assert.True(MemApiEnemyActionEffects.TryReadDamagedTargets(20, &meta, effects, (GameObjectId*)targets, 9, out var aoe));
        Assert.Equal(new ulong[] { 201, 202, 203, 204, 205 }, aoe.DamagedTargets.ToArray());
        Assert.True(MemApiEnemyActionEffects.TryReadDamageHits(20, &meta, effects, (GameObjectId*)targets, 9, 201, 0, out var damage));
        Assert.Equal(131_072u, damage.Amount);
    }

    private sealed class TestClock : AEAssist4.Framework.Services.IClock
    {
        public long ElapsedMs { get; set; }
        public long ElapsedMicroseconds => ElapsedMs * 1_000L;
    }
}
