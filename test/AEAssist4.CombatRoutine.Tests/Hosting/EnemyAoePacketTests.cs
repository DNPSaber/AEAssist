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

    private sealed class TestClock : AEAssist4.Framework.Services.IClock
    {
        public long ElapsedMs { get; set; }
        public long ElapsedMicroseconds => ElapsedMs * 1_000L;
    }
}
