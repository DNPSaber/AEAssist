using System.Runtime.InteropServices;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using Dalamud.Game;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.Object;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Lumina;
using Lumina.Data;
using Lumina.Excel;
using Xunit;
using ContractActionKind = AEAssist4.CombatRoutine.Contracts.ActionKind;

namespace AEAssist4.NativeLayout.Tests;

// 验证真机帧与 MemApiAction.SampleActionState 的替换解析、多充能复唱、附加复唱组及队列读数行为。
// 桩会改写进程级 ActionManager/UIState 地址，须与其他读原生单例的测试串行。
[Collection("NativeActionManagerStubs")]
public sealed class MemApiActionStateTests
{
    private static readonly object NativeAddressesGate = new();

    [ThreadStatic]
    private static NativeActionStubState? _stub;

    [Theory]
    [InlineData(true, false, false, false, false)]
    [InlineData(false, true, false, false, false)]
    [InlineData(true, true, true, false, false)]
    [InlineData(true, true, true, true, false)]
    [InlineData(true, true, true, true, true)]
    public void QueuableGcdRequiresResolvedIdNativeUnlockAndEnoughLevels(bool nativeUnlock, bool levelEnough, bool usable,
        bool beginsWithZeroId, bool exact)
    {
        const uint canonicalId = 123;
        const uint adjustedId = 456;
        var observedId = beginsWithZeroId ? 0u : adjustedId;
        var client = DispatchProxyStub.Create<IClientState>((method, _) => method.Name == "get_IsLoggedIn"
            ? true : DispatchProxyStub.Default(method.ReturnType));
        var player = DispatchProxyStub.Create<IPlayerCharacter>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var objects = DispatchProxyStub.Create<IObjectTable>((method, _) => method.Name == "get_LocalPlayer"
            ? player : DispatchProxyStub.Default(method.ReturnType));
        var targets = DispatchProxyStub.Create<ITargetManager>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var actions = DispatchProxyStub.Create<IMemApiAction>((method, args) => method.Name switch
        {
            nameof(IMemApiAction.CheckActionChange) => observedId,
            _ when method.GetParameters() is [{ ParameterType: var parameterType }, ..] && parameterType == typeof(uint)
                && (uint)args![0]! == 0u => throw new InvalidOperationException($"Sampled ID 0 through {method.Name}"),
            nameof(IMemApiAction.IsUnlocked) => nativeUnlock,
            nameof(IMemApiAction.IsLevelEnough) => (uint)args![0]! == adjustedId && levelEnough,
            nameof(IMemApiAction.GetCooldownMs) => 400f,
            nameof(IMemApiAction.CanQueueGcd) or nameof(IMemApiAction.IsResourceSufficient) => true,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var source = new MemApiCombatFrameSnapshotSource(
            clientState: client, playerState: null!, objectTable: objects, partyList: null!, targetManager: targets,
            condition: null!, jobGauges: null!, countdown: null!, duty: null!, actions: actions, combat: null!,
            target: null!, potions: null!, clock: null!, data: null!);
        var entry = ActionSamplerEntry.FromCatalogEntry(new ActionCatalogEntry(
            new("tool"), ContractActionKind.Gcd, canonicalId, ActionTargetCompatibility.Hostile,
            RequiresReplacementResolution: !exact) { RequiresExactActionId = exact });
        var states = new ActionStateSnapshot[1];

        if (beginsWithZeroId)
        {
            Assert.True(source.TryCopyActionStates([entry], states, out var unavailableCount));
            Assert.Equal(1, unavailableCount);
            AssertUnavailable(entry, states[0]);
            observedId = adjustedId;
        }

        Assert.True(source.TryCopyActionStates([entry], states, out var count));

        Assert.Equal(1, count);
        Assert.Equal(adjustedId, states[0].ResolvedId);
        Assert.Equal(400, states[0].CooldownRemainingMs);
        Assert.Equal(usable, states[0].IsUnlocked);
        Assert.Equal(usable, states[0].IsUsable);
    }

    [Fact]
    public void SampleActionStateWhenActionManagerUnavailableReportsConservativeUnusableFallback()
    {
        var api = CreateMemApiAction();
        var entry = new ActionSamplerEntry(
            new("gcd.test"),
            CanonicalId: 100,
            Kind: (byte)ContractActionKind.Gcd,
            TargetCompatibility: (byte)ActionTargetCompatibility.Hostile,
            RequiresReplacementResolution: true);

        WithNativeStub(null, () =>
        {
            var snapshot = api.SampleActionState(entry, effectiveLevel: 100, animationLockMs: 250, out var resolved, out var unlocked);
            Assert.Equal(100u, resolved);
            Assert.False(unlocked);
            Assert.Equal(Availability.Available, snapshot.Availability);
            Assert.Equal(100u, snapshot.CanonicalId);
            Assert.Equal(100u, snapshot.ResolvedId);
            Assert.False(snapshot.IsUnlocked);
            Assert.False(snapshot.IsUsable);
            Assert.Equal(0L, snapshot.CooldownDurationMs);
            Assert.Equal((byte)0, snapshot.CurrentCharges);
            Assert.Equal((byte)0, snapshot.MaximumCharges);
            Assert.Equal(0L, snapshot.CastTimeMs);
            Assert.Equal(250L, snapshot.AnimationLockMs);
            Assert.Null(snapshot.RecastGroup);
            Assert.False(snapshot.IsOffCooldown);
            Assert.False(snapshot.IsResourceSufficient);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NativeAdjustedActionSamplingSkipsZeroIdAndRecovers(bool exact)
    {
        const uint canonicalId = 100;
        const uint adjustedId = 3558;
        var api = CreateMemApiAction();
        var entry = ActionSamplerEntry.FromCatalogEntry(new ActionCatalogEntry(
            new("test"), ContractActionKind.Gcd, canonicalId, ActionTargetCompatibility.Hostile,
            RequiresReplacementResolution: !exact) { RequiresExactActionId = exact });
        var state = new NativeActionStubState { AdjustedByAction = { [canonicalId] = 0 } };

        WithNativeStub(state, () =>
        {
            var snapshot = api.SampleActionState(entry, 100, 250, out var resolved, out var unlocked);
            Assert.Equal(0u, resolved);
            Assert.False(unlocked);
            AssertUnavailable(entry, snapshot);
            Assert.Equal(0, state.ZeroIdChargeQueries);
        });

        state.AdjustedByAction[canonicalId] = adjustedId;
        WithNativeStub(state, () =>
        {
            var snapshot = api.SampleActionState(entry, 100, 250, out var resolved, out _);
            Assert.Equal(adjustedId, resolved);
            Assert.Equal(Availability.Available, snapshot.Availability);
            Assert.Equal(adjustedId, snapshot.ResolvedId);
        });
    }

    private static void AssertUnavailable(in ActionSamplerEntry entry, ActionStateSnapshot snapshot) =>
        Assert.Equal(new ActionStateSnapshot(entry.Key, Availability.Unavailable, entry.CanonicalId, null, null,
            null, null, null, null, null, null, null, null, null, null, null), snapshot);

    [Fact]
    public void DetailReadsRecastGroupsBeyondAdvanceDetectorSnapshotRange()
    {
        // 新月岛辅助技能用 83/87 号复唱组（这里取邻近的 82/86 验证边界），
        // 防止 Detail() 的读取上限日后被误改回 RecastAdvanceDetector 的 80 组快照范围。
        var api = CreateMemApiAction();
        var state = new NativeActionStubState
        {
            MaxChargesByAction = { [100] = 1 },
            RecastGroupByAction = { [100] = 83 },
            SingleChargeMsByAction = { [100] = 40_000 },
            GroupDurationSeconds = { [83] = 40f },
            GroupDetails = { [83] = new RecastDetail { IsActive = true, Elapsed = 1f, Total = 40f } },
        };

        WithNativeStub(state, () =>
        {
            Assert.Equal(39_000f, api.GetCooldownMs(100));
        });
    }

    [Theory]
    [InlineData(12, 0f, false, 15_000, 0)]
    [InlineData(12, 12f, false, 12_000, 0)]
    [InlineData(12, 12f, true, 12_000, 11_000)]
    [InlineData(57, 0f, false, 0, 0)]
    public void SingleChargeDurationFallsBackOnlyForAnEmptyNonGcdGroup(
        int group, float groupSeconds, bool active, long durationMs, long remainingMs)
    {
        var api = CreateMemApiAction();
        var state = new NativeActionStubState
        {
            AdjustedByAction = { [100] = 3558 },
            MaxChargesByAction = { [3558] = 1 },
            RecastGroupByAction = { [3558] = group },
            GroupDurationSeconds = { [group] = groupSeconds },
            SingleChargeMsByAction = { [3558] = 15_000 },
            OffCooldownByAction = { [3558] = !active },
            GroupDetails =
            {
                [group] = new RecastDetail { IsActive = active, Elapsed = active ? 1f : 0f, Total = groupSeconds },
            },
        };

        WithNativeStub(state, () =>
        {
            var kind = group == 57 ? ContractActionKind.Gcd : ContractActionKind.Ogcd;
            var entry = new ActionSamplerEntry(new("single"), 100, (byte)kind,
                (byte)ActionTargetCompatibility.Hostile, RequiresReplacementResolution: true);
            var sample = api.SampleActionState(entry, effectiveLevel: 100, animationLockMs: 0, out _, out _);
            Assert.Equal(3558u, sample.ResolvedId);
            Assert.Equal((byte)1, sample.MaximumCharges);
            Assert.Equal(durationMs, sample.CooldownDurationMs);
            Assert.Equal(remainingMs, sample.CooldownRemainingMs);
            Assert.Equal(!active, sample.IsOffCooldown);
            Assert.Equal(TimeSpan.FromMilliseconds(durationMs), api.GetRecastTime(100));
            Assert.Equal((float)remainingMs, api.GetCooldownMs(100));
        });
    }

    [Fact]
    public void SampleActionStateResolvesReplacementMultiChargeProgressAndAdditionalGcdCooldown()
    {
        var api = CreateMemApiAction();
        var state = new NativeActionStubState
        {
            AdjustedByAction = { [100] = 7406, [200] = 200 },
            MaxChargesByAction = { [7406] = 2, [200] = 1 },
            CurrentChargesByAction = { [7406] = 1, [200] = 0 },
            RecastGroupByAction = { [7406] = 12, [200] = 9 },
            AdditionalGroupByAction = { [7406] = -1, [200] = 57 },
            GroupDurationSeconds = { [12] = 60f, [9] = 20f, [57] = 2.5f },
            SingleChargeMsByAction = { [7406] = 30_000, [200] = 20_000 },
            CastTimeMsByAction = { [7406] = 0, [200] = 1_500 },
            RangeByAction = { [7406] = 25f, [200] = 15f },
            OffCooldownByAction = { [7406] = true, [200] = false },
            ResourceStatusByAction = { [7406] = 0, [200] = 572 },
            GroupDetails =
            {
                [12] = new RecastDetail { IsActive = true, ActionId = 7406, Elapsed = 42f, Total = 60f },
                [9] = new RecastDetail { IsActive = false, ActionId = 200, Elapsed = 20f, Total = 20f },
                [57] = new RecastDetail { IsActive = true, ActionId = 100, Elapsed = 1.1f, Total = 2.5f },
            },
        };

        WithNativeStub(state, () =>
        {
            var multiChargeEntry = new ActionSamplerEntry(
                new("ogcd.charged"),
                CanonicalId: 100,
                Kind: (byte)ContractActionKind.Ogcd,
                TargetCompatibility: (byte)ActionTargetCompatibility.Hostile,
                RequiresReplacementResolution: true);

            var charged = api.SampleActionState(multiChargeEntry, effectiveLevel: 100, animationLockMs: 0, out var resolved, out _);
            Assert.Equal(7406u, resolved);
            Assert.Equal(7406u, charged.ResolvedId);
            Assert.Equal(30_000L, charged.CooldownDurationMs);
            Assert.Equal(0L, charged.CooldownRemainingMs);
            Assert.Equal((byte)1, charged.CurrentCharges);
            Assert.Equal((byte)2, charged.MaximumCharges);
            Assert.Equal(18_000L, charged.NextChargeRemainingMs);
            Assert.Equal((ushort)12, charged.RecastGroup);
            Assert.Equal(25f, charged.RangeYalms);
            Assert.True(charged.IsOffCooldown);
            Assert.True(charged.IsResourceSufficient);

            var extraGroupEntry = new ActionSamplerEntry(
                new("gcd.tool"),
                CanonicalId: 200,
                Kind: (byte)ContractActionKind.Gcd,
                TargetCompatibility: (byte)ActionTargetCompatibility.Hostile,
                RequiresReplacementResolution: false);

            var tool = api.SampleActionState(extraGroupEntry, effectiveLevel: 100, animationLockMs: 100, out var toolResolved, out _);
            Assert.Equal(200u, toolResolved);
            Assert.Equal(20_000L, tool.CooldownDurationMs);
            // 主复唱已就绪（0s），附加公共 GCD 组 57 剩余 2.5 - 1.1 = 1.4s -> 1400ms。
            Assert.Equal(1_400L, tool.CooldownRemainingMs);
            Assert.Equal(0L, tool.NextChargeRemainingMs);
            Assert.Equal(1_500L, tool.CastTimeMs);
            Assert.Equal(100L, tool.AnimationLockMs);
            Assert.Equal((ushort)9, tool.RecastGroup);
            Assert.Equal(15f, tool.RangeYalms);
            Assert.False(tool.IsOffCooldown);
            Assert.False(tool.IsResourceSufficient);
        });
    }

    [Fact]
    public void CanQueueGcdReadActionQueueAndReadComboReflectNativeActionManagerState()
    {
        var api = CreateMemApiAction();
        var state = new NativeActionStubState
        {
            Manager = new ActionManager
            {
                ActionQueued = false,
                QueuedActionType = ActionType.Action,
                QueuedActionId = 16495,
                QueuedTargetId = new GameObjectId { Id = 7 },
                LastUsedActionSequence = 19,
                Combo = new ComboDetail { Action = 3559, Timer = 14.2f },
            },
            GroupDurationSeconds = { [57] = 2.5f },
            GroupDetails = { [57] = new RecastDetail { IsActive = true, ActionId = 16495, Elapsed = 2.15f, Total = 2.5f } },
        };

        WithNativeStub(state, () =>
        {
            Assert.True(api.CanQueueGcd(16495, cooldownRemainingMs: 350f, targetObjectId: 7));
            Assert.False(api.CanQueueGcd(16495, cooldownRemainingMs: 480f, targetObjectId: 7));
            Assert.Equal(new ActionQueueRead(0, 0, 19), api.ReadActionQueue());

            var combo = api.ReadCombo();
            Assert.NotNull(combo);
            Assert.Equal(3559u, combo.Value.LastActionId);
            Assert.Equal(14_200L, combo.Value.RemainingMs);

            state.ManagerBox![0].ActionQueued = true;
            Assert.False(api.CanQueueGcd(16495, cooldownRemainingMs: 350f, targetObjectId: 7));
            Assert.Equal(new ActionQueueRead(16495, 7, 19), api.ReadActionQueue());
        });
    }

    [Fact]
    public void InactiveGcdDetailReturnsZeroRemainingAndDurationAndZeroAdditionalGroupCooldown()
    {
        var api = CreateMemApiAction();
        var state = new NativeActionStubState
        {
            RecastGroupByAction = { [200] = 9 },
            AdditionalGroupByAction = { [200] = 57 },
            GroupDurationSeconds = { [9] = 20f, [57] = 1.5f },
            SingleChargeMsByAction = { [200] = 20_000 },
            GroupDetails =
            {
                [9] = new RecastDetail { IsActive = false, ActionId = 200, Elapsed = 0f, Total = 20f },
                [57] = new RecastDetail { IsActive = false, ActionId = 0, Elapsed = 0f, Total = 1.5f },
            },
        };

        WithNativeStub(state, () =>
        {
            Assert.Equal(0f, api.GetRemainingGCDMs());
            Assert.Equal(0f, api.GetGCDDurationMs());
            Assert.Equal(0f, api.GetCooldownMs(200));

            var entry = new ActionSamplerEntry(
                new("gcd.tool"),
                CanonicalId: 200,
                Kind: (byte)ContractActionKind.Gcd,
                TargetCompatibility: (byte)ActionTargetCompatibility.Hostile,
                RequiresReplacementResolution: false);

            var sampled = api.SampleActionState(entry, effectiveLevel: 100, animationLockMs: 0, out _, out _);
            Assert.Equal(0L, sampled.CooldownRemainingMs);
        });
    }

    [Fact]
    public void ActiveGcdDetailComputesRemainingAndDurationFromGroupRecastTime()
    {
        var api = CreateMemApiAction();
        var state = new NativeActionStubState
        {
            GroupDurationSeconds = { [57] = 1.5f },
            GroupDetails =
            {
                [57] = new RecastDetail { IsActive = true, ActionId = 100, Elapsed = 0.6f, Total = 1.5f },
            },
        };

        WithNativeStub(state, () =>
        {
            Assert.Equal(900f, api.GetRemainingGCDMs(), precision: 2);
            Assert.Equal(1500f, api.GetGCDDurationMs(), precision: 2);
        });
    }

    [Fact]
    public void UnreadableActionManagerOrMissingGcdDetailKeepsConservativeRemainingAndZeroDuration()
    {
        var api = CreateMemApiAction();

        WithNativeStub(null, () =>
        {
            Assert.Equal(600f, api.GetRemainingGCDMs());
            Assert.Equal(0f, api.GetGCDDurationMs());
        });

        WithNativeStub(new NativeActionStubState(), () =>
        {
            Assert.Equal(600f, api.GetRemainingGCDMs());
            Assert.Equal(0f, api.GetGCDDurationMs());
        });
    }

    [Fact]
    public void QuestLockedActionChecksUnlockLinkOnBothCanonicalAndReplacedIds()
    {
        const uint chiCanonicalId = 2261;
        const uint chiMudraStepId = 18806;
        const uint chiQuestUnlockLink = 67_222;
        const uint spinningEdgeId = 2240;

        var api = CreateMemApiAction();
        api.SeedActionMetaForTest(chiCanonicalId, classJobLevel: 35, unlockLink: chiQuestUnlockLink);
        api.SeedActionMetaForTest(chiMudraStepId, classJobLevel: 35, unlockLink: 0);
        api.SeedActionMetaForTest(spinningEdgeId, classJobLevel: 1, unlockLink: 0);

        var state = new NativeActionStubState
        {
            AdjustedByAction = { [chiCanonicalId] = chiCanonicalId, [spinningEdgeId] = spinningEdgeId },
            StatusByAction = { [chiCanonicalId] = 0, [chiMudraStepId] = 0, [spinningEdgeId] = 0 },
            OffCooldownByAction = { [chiCanonicalId] = true, [chiMudraStepId] = true, [spinningEdgeId] = true },
            ResourceStatusByAction = { [chiCanonicalId] = 0, [chiMudraStepId] = 0, [spinningEdgeId] = 0 },
        };
        var chiEntry = new ActionSamplerEntry(
            new("chi"),
            CanonicalId: chiCanonicalId,
            Kind: (byte)ContractActionKind.Gcd,
            TargetCompatibility: (byte)ActionTargetCompatibility.Self,
            RequiresReplacementResolution: true);
        var spinningEntry = new ActionSamplerEntry(
            new("spinning-edge"),
            CanonicalId: spinningEdgeId,
            Kind: (byte)ContractActionKind.Gcd,
            TargetCompatibility: (byte)ActionTargetCompatibility.Hostile,
            RequiresReplacementResolution: false);

        WithNativeStub(state, () =>
        {
            // 1. Lv40 未完成 35 级职业任务（UnlockLink 未解锁）：即使 GetActionStatus != 559，地之印仍须判定为未解锁。
            Assert.False(api.IsUnlocked(chiCanonicalId));
            var baseLocked = api.SampleActionState(chiEntry, effectiveLevel: 40, animationLockMs: 0, out var baseResolved, out var baseUnlocked);
            Assert.Equal(chiCanonicalId, baseResolved);
            Assert.False(baseUnlocked);
            Assert.False(baseLocked.IsUnlocked);
            Assert.False(baseLocked.IsUsable);

            // 2. 结印中地之印替换为 18806（自身 UnlockLink=0），仍按规范 ID 2261 的 UnlockLink 判定未解锁。
            state.AdjustedByAction[chiCanonicalId] = chiMudraStepId;
            var replacedLocked = api.SampleActionState(chiEntry, effectiveLevel: 40, animationLockMs: 0, out var replacedResolved, out var replacedUnlocked);
            Assert.Equal(chiMudraStepId, replacedResolved);
            Assert.False(replacedUnlocked);
            Assert.False(replacedLocked.IsUnlocked);
            Assert.False(replacedLocked.IsUsable);

            // 3. 无任务门槛的基础技能（UnlockLink=0）不受影响且无需查询 UIState。
            var queriesBeforeBasic = state.UnlockLinkQueries;
            var basic = api.SampleActionState(spinningEntry, effectiveLevel: 40, animationLockMs: 0, out _, out var basicUnlocked);
            Assert.True(basicUnlocked);
            Assert.True(basic.IsUnlocked);
            Assert.True(basic.IsUsable);
            Assert.Equal(queriesBeforeBasic, state.UnlockLinkQueries);

            // 4. 完成职业任务后（UnlockLink 解锁）：规范与替换态均恢复为已解锁可用。
            state.UnlockedLinks.Add(chiQuestUnlockLink);
            Assert.True(api.IsUnlocked(chiCanonicalId));
            var replacedAfterQuest = api.SampleActionState(chiEntry, effectiveLevel: 40, animationLockMs: 0, out _, out var afterQuestUnlocked);
            Assert.True(afterQuestUnlocked);
            Assert.True(replacedAfterQuest.IsUnlocked);
            Assert.True(replacedAfterQuest.IsUsable);
        });
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void HotkeySamplingQueriesNativeConditionsOnlyWithLocalPlayer(bool targetSelf)
    {
        const uint fullMetalFieldId = 36982;
        const uint unlockLink = 1;
        var player = DispatchProxyStub.Create<IPlayerCharacter>((method, _) => method.Name switch
        {
            "get_Level" => (byte)100,
            "get_EntityId" => 0x1000_0001u,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var zoning = CreateMemApiAction(localPlayer: null);
        var onMap = CreateMemApiAction(player);
        zoning.SeedActionMetaForTest(fullMetalFieldId, classJobLevel: 1, unlockLink: unlockLink);
        onMap.SeedActionMetaForTest(fullMetalFieldId, classJobLevel: 1, unlockLink: unlockLink);
        var state = new NativeActionStubState
        {
            CurrentChargesByAction = { [fullMetalFieldId] = 1 },
            GroupDetails = { [57] = new RecastDetail { IsActive = true, ActionId = fullMetalFieldId, Elapsed = 2.15f, Total = 2.5f } },
            UnlockedLinks = { unlockLink },
        };

        WithNativeStub(state, () =>
        {
            // 1. 切图期间本地角色为空：仍返回充能读数，条件全判不满足，且不调用会解引用自身角色的原生条件查询。
            var sampled = zoning.SampleHotkeyUiState(fullMetalFieldId, includeConditionChecks: true, targetSelfForConditions: targetSelf);
            Assert.Equal(fullMetalFieldId, sampled.ActualActionId);
            Assert.Equal(1u, sampled.CurrentCharges);
            Assert.False(sampled.IsUnlocked);
            Assert.False(sampled.IsLevelEnough);
            Assert.False(sampled.IsResourceSufficient);
            Assert.False(sampled.AreConditionsMet);
            Assert.False(zoning.AreUseConditionsMet(fullMetalFieldId, targetSelf));
            Assert.False(zoning.IsUnlocked(fullMetalFieldId));
            Assert.False(zoning.IsReady(fullMetalFieldId));
            Assert.False(zoning.IsReadyOnTarget(fullMetalFieldId, 7));
            Assert.False(zoning.IsResourceSufficient(fullMetalFieldId));
            Assert.False(zoning.CanQueueGcd(fullMetalFieldId, 350, 7, ignoreActionQueued: true));
            var entry = new ActionSamplerEntry(new("zoning"), fullMetalFieldId, (byte)ContractActionKind.Gcd,
                (byte)ActionTargetCompatibility.Hostile, RequiresReplacementResolution: true);
            var action = zoning.SampleActionState(entry, 100, 0, out _, out var unlocked);
            Assert.False(unlocked);
            Assert.False(action.IsUsable);
            Assert.False(action.IsResourceSufficient);
            Assert.Equal(0, state.ActionStatusQueries);
            Assert.Equal(0, state.ResourceQueries);
            Assert.Equal(0, state.UnlockLinkQueries);

            // 2. 回到地图后本地角色存在：照常查询原生使用条件并校验等级门槛。
            sampled = onMap.SampleHotkeyUiState(fullMetalFieldId, includeConditionChecks: true, targetSelfForConditions: targetSelf);
            Assert.True(sampled.IsUnlocked);
            Assert.True(sampled.IsLevelEnough);
            Assert.True(sampled.IsResourceSufficient);
            Assert.True(sampled.AreConditionsMet);
            Assert.True(state.ActionStatusQueries > 0);
            Assert.True(state.ResourceQueries > 0);
            Assert.True(state.UnlockLinkQueries > 0);

            var statusQueriesBefore = state.ActionStatusQueries;
            Assert.True(onMap.AreUseConditionsMet(fullMetalFieldId, targetSelf));
            Assert.True(onMap.IsUnlocked(fullMetalFieldId));
            Assert.True(onMap.IsReady(fullMetalFieldId));
            Assert.True(onMap.IsReadyOnTarget(fullMetalFieldId, 7));
            Assert.True(onMap.IsResourceSufficient(fullMetalFieldId));
            Assert.True(onMap.CanQueueGcd(fullMetalFieldId, 350, 7, ignoreActionQueued: true));
            Assert.True(state.ActionStatusQueries > statusQueriesBefore);
        });
    }

    [Theory]
    [InlineData(2265u)]
    [InlineData(2266u)]
    [InlineData(2267u)]
    [InlineData(2270u)]
    [InlineData(2271u)]
    [InlineData(2272u)]
    [InlineData(16491u)]
    [InlineData(16492u)]
    public void TryUseActionDispatchesNinjaDerivedNinjutsuThroughBaseActionWhenAdjustedMatches(uint derivedId)
    {
        const uint targetId = 0x4000_0123u;
        var targetObj = DispatchProxyStub.Create<IGameObject>((method, _) => method.Name switch
        {
            "get_EntityId" => targetId,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var objects = DispatchProxyStub.Create<IObjectTable>((method, args) => method.Name switch
        {
            "SearchByEntityId" when (uint)args![0]! == targetId => targetObj,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var api = CreateMemApiAction(objects: objects);
        var state = new NativeActionStubState();
        state.AdjustedByAction[2260u] = derivedId;
        state.AdjustedByAction[derivedId] = derivedId;
        state.UseActionReturn = 1;

        WithNativeStub(state, () =>
        {
            var result = api.TryUseAction(derivedId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(targetId));
            Assert.True(result.Succeeded);
            Assert.Equal(2260u, result.NativeSubmittedActionId);
            Assert.Equal(1, state.UseActionCalls);
            Assert.Equal(ActionType.Action, state.LastUseActionType);
            Assert.Equal(2260u, state.LastUseActionId);
            Assert.Equal((ulong)targetId, state.LastUseTargetId);
        });
    }

    [Theory]
    [InlineData(2271u, 2260u)]
    [InlineData(2271u, 2272u)]
    public void TryUseActionKeepsDerivedNinjutsuIdWhenLiveAdjustedBaseDoesNotMatch(uint requestedId, uint liveAdjustedBase)
    {
        const uint targetId = 0x4000_0124u;
        var targetObj = DispatchProxyStub.Create<IGameObject>((method, _) => method.Name switch
        {
            "get_EntityId" => targetId,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var objects = DispatchProxyStub.Create<IObjectTable>((method, args) => method.Name switch
        {
            "SearchByEntityId" when (uint)args![0]! == targetId => targetObj,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var api = CreateMemApiAction(objects: objects);
        var state = new NativeActionStubState();
        state.AdjustedByAction[2260u] = liveAdjustedBase;
        state.AdjustedByAction[requestedId] = requestedId;
        state.UseActionReturn = 1;

        WithNativeStub(state, () =>
        {
            var result = api.TryUseAction(requestedId, NativeActionKind.Action, ResolvedActionTarget.ForObjectId(targetId));
            Assert.True(result.Succeeded);
            Assert.Null(result.NativeSubmittedActionId);
            Assert.Equal(1, state.UseActionCalls);
            Assert.Equal(requestedId, state.LastUseActionId);
        });
    }

    [Fact]
    public void TryUseActionExactActionDoesNotRewriteDerivedNinjutsuToBase()
    {
        const uint targetId = 0x4000_0125u;
        const uint suitonId = 2271u;
        var targetObj = DispatchProxyStub.Create<IGameObject>((method, _) => method.Name switch
        {
            "get_EntityId" => targetId,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var objects = DispatchProxyStub.Create<IObjectTable>((method, args) => method.Name switch
        {
            "SearchByEntityId" when (uint)args![0]! == targetId => targetObj,
            _ => DispatchProxyStub.Default(method.ReturnType),
        });
        var api = CreateMemApiAction(objects: objects);
        var state = new NativeActionStubState();
        state.AdjustedByAction[2260u] = suitonId;
        state.AdjustedByAction[suitonId] = suitonId;
        state.UseActionReturn = 1;

        WithNativeStub(state, () =>
        {
            var result = api.TryUseAction(suitonId, NativeActionKind.ExactAction, ResolvedActionTarget.ForObjectId(targetId));
            Assert.True(result.Succeeded);
            Assert.Null(result.NativeSubmittedActionId);
            Assert.Equal(1, state.UseActionCalls);
            Assert.Equal(suitonId, state.LastUseActionId);
        });
    }

    [Fact]
    public void SecondaryAcceptanceRecognizesBaseOrDerivedNinjutsuQueueWrite()
    {
        Assert.True(MemApiAction.IsSecondaryAcceptanceObserved(
            beforeSequence: 10,
            beforeQueued: false,
            beforeQueuedActionId: 0,
            beforeQueuedTargetId: 0,
            afterSequence: 10,
            afterQueued: true,
            afterQueuedActionId: 2260u,
            afterQueuedTargetId: 99UL,
            expectedAdjustedActionId: 2271u,
            expectedTargetEntityId: 99UL,
            expectedNativeActionId: 2260u));

        Assert.True(MemApiAction.IsSecondaryAcceptanceObserved(
            beforeSequence: 10,
            beforeQueued: false,
            beforeQueuedActionId: 0,
            beforeQueuedTargetId: 0,
            afterSequence: 10,
            afterQueued: true,
            afterQueuedActionId: 2271u,
            afterQueuedTargetId: 99UL,
            expectedAdjustedActionId: 2271u,
            expectedTargetEntityId: 99UL,
            expectedNativeActionId: 2260u));

        Assert.False(MemApiAction.IsSecondaryAcceptanceObserved(
            beforeSequence: 10,
            beforeQueued: true,
            beforeQueuedActionId: 2260u,
            beforeQueuedTargetId: 99UL,
            afterSequence: 10,
            afterQueued: true,
            afterQueuedActionId: 2260u,
            afterQueuedTargetId: 99UL,
            expectedAdjustedActionId: 2271u,
            expectedTargetEntityId: 99UL,
            expectedNativeActionId: 2260u));
    }

    private static MemApiAction CreateMemApiAction() =>
        CreateMemApiAction(DispatchProxyStub.Create<IPlayerCharacter>((method, _) => DispatchProxyStub.Default(method.ReturnType)));

    private static MemApiAction CreateMemApiAction(IPlayerCharacter? localPlayer = null, IObjectTable? objects = null)
    {
        objects ??= DispatchProxyStub.Create<IObjectTable>((method, _) => method.Name == "get_LocalPlayer"
            ? localPlayer : DispatchProxyStub.Default(method.ReturnType));
        var playerState = DispatchProxyStub.Create<IPlayerState>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        var clock = DispatchProxyStub.Create<IClock>((method, _) => DispatchProxyStub.Default(method.ReturnType));
        return new MemApiAction(new NullDataManager(), objects, playerState, clock);
    }

    private static unsafe void WithNativeStub(NativeActionStubState? state, Action testBody)
    {
        lock (NativeAddressesGate)
        {
            // 桩的 pin 数组按写入的最大复唱组号分配（至少 64 项）：新月岛辅助技用 83/87 号组，
            // 常量 64 的数组会让越界组号的用例在桩里崩掉，而不是测到 Detail() 的真实行为。
            var maxDetailGroup = 0;
            if (state is not null)
                foreach (var detailGroup in state.GroupDetails.Keys)
                    maxDetailGroup = Math.Max(maxDetailGroup, detailGroup);
            var pinnedDetails = new GCHandle[Math.Max(64, maxDetailGroup + 1)];
            var managerPin = default(GCHandle);
            var uiStatePin = default(GCHandle);
            try
            {
                if (state is not null)
                {
                    foreach (var pair in state.GroupDetails)
                    {
                        var boxed = new[] { pair.Value };
                        var handle = GCHandle.Alloc(boxed, GCHandleType.Pinned);
                        pinnedDetails[pair.Key] = handle;
                        state.GroupDetailPointers[pair.Key] = (nint)handle.AddrOfPinnedObject();
                    }

                    var managerBox = new[] { state.Manager };
                    managerPin = GCHandle.Alloc(managerBox, GCHandleType.Pinned);
                    state.ManagerBox = managerBox;
                    state.ManagerPointer = (nint)managerPin.AddrOfPinnedObject();

                    var uiStateBuffer = new byte[16];
                    uiStatePin = GCHandle.Alloc(uiStateBuffer, GCHandleType.Pinned);
                    state.UiStatePointer = (nint)uiStatePin.AddrOfPinnedObject();
                }

                _stub = state;
                ActionManager.Addresses.Instance.Value = state?.ManagerPointer ?? 0;
                UIState.Addresses.Instance.Value = state?.UiStatePointer ?? 0;
                UIState.Addresses.IsUnlockLinkUnlockedOrQuestCompleted.Value =
                    state is not null
                        ? (nint)(delegate* unmanaged<UIState*, uint, byte, byte, byte>)&StubIsUnlockLinkUnlockedOrQuestCompleted
                        : 0;
                ActionManager.Addresses.GetAdjustedActionId.Value = (nint)(delegate* unmanaged<ActionManager*, uint, uint>)&StubGetAdjustedActionId;
                ActionManager.Addresses.GetMaxCharges.Value = (nint)(delegate* unmanaged<uint, uint, ushort>)&StubGetMaxCharges;
                ActionManager.Addresses.GetCurrentCharges.Value = (nint)(delegate* unmanaged<ActionManager*, uint, uint>)&StubGetCurrentCharges;
                ActionManager.Addresses.GetRecastGroup.Value = (nint)(delegate* unmanaged<ActionManager*, int, uint, int>)&StubGetRecastGroup;
                ActionManager.Addresses.GetAdditionalRecastGroup.Value = (nint)(delegate* unmanaged<ActionManager*, ActionType, uint, int>)&StubGetAdditionalRecastGroup;
                ActionManager.Addresses.GetRecastGroupDetail.Value = (nint)(delegate* unmanaged<ActionManager*, int, RecastDetail*>)&StubGetRecastGroupDetail;
                ActionManager.Addresses.GetRecastTimeForGroup.Value = (nint)(delegate* unmanaged<ActionManager*, int, float>)&StubGetRecastTimeForGroup;
                ActionManager.Addresses.GetAdjustedRecastTime.Value = (nint)(delegate* unmanaged<ActionType, uint, byte, int>)&StubGetAdjustedRecastTime;
                ActionManager.Addresses.GetAdjustedCastTime.Value = (nint)(delegate* unmanaged<ActionType, uint, byte, ActionManager.CastTimeProc*, int>)&StubGetAdjustedCastTime;
                ActionManager.Addresses.GetActionStatus.Value = (nint)(delegate* unmanaged<ActionManager*, ActionType, uint, ulong, byte, byte, uint*, uint>)&StubGetActionStatus;
                ActionManager.Addresses.GetActionRange.Value = (nint)(delegate* unmanaged<uint, float>)&StubGetActionRange;
                ActionManager.Addresses.IsActionOffCooldown.Value = (nint)(delegate* unmanaged<ActionManager*, ActionType, uint, byte>)&StubIsActionOffCooldown;
                ActionManager.Addresses.CheckActionResources.Value = (nint)(delegate* unmanaged<ActionManager*, ActionType, uint, void*, uint>)&StubCheckActionResources;
                ActionManager.Addresses.UseAction.Value = (nint)(delegate* unmanaged<ActionManager*, ActionType, uint, ulong, uint, ActionManager.UseActionMode, uint, bool*, byte>)&StubUseAction;

                testBody();
            }
            finally
            {
                _stub = null;
                ActionManager.Addresses.Instance.Value = 0;
                UIState.Addresses.Instance.Value = 0;
                UIState.Addresses.IsUnlockLinkUnlockedOrQuestCompleted.Value = 0;
                ActionManager.Addresses.GetAdjustedActionId.Value = 0;
                ActionManager.Addresses.GetMaxCharges.Value = 0;
                ActionManager.Addresses.GetCurrentCharges.Value = 0;
                ActionManager.Addresses.GetRecastGroup.Value = 0;
                ActionManager.Addresses.GetAdditionalRecastGroup.Value = 0;
                ActionManager.Addresses.GetRecastGroupDetail.Value = 0;
                ActionManager.Addresses.GetRecastTimeForGroup.Value = 0;
                ActionManager.Addresses.GetAdjustedRecastTime.Value = 0;
                ActionManager.Addresses.GetAdjustedCastTime.Value = 0;
                ActionManager.Addresses.GetActionStatus.Value = 0;
                ActionManager.Addresses.GetActionRange.Value = 0;
                ActionManager.Addresses.IsActionOffCooldown.Value = 0;
                ActionManager.Addresses.CheckActionResources.Value = 0;
                ActionManager.Addresses.UseAction.Value = 0;

                if (managerPin.IsAllocated)
                    managerPin.Free();
                if (uiStatePin.IsAllocated)
                    uiStatePin.Free();
                for (var i = 0; i < pinnedDetails.Length; i++)
                {
                    if (pinnedDetails[i].IsAllocated)
                        pinnedDetails[i].Free();
                }
            }
        }
    }

    [UnmanagedCallersOnly]
    private static unsafe uint StubGetAdjustedActionId(ActionManager* _, uint actionId) =>
        _stub is { } s && s.AdjustedByAction.TryGetValue(actionId, out var adjusted) ? adjusted : actionId;

    [UnmanagedCallersOnly]
    private static ushort StubGetMaxCharges(uint actionId, uint _)
    {
        if (_stub is not { } state)
            return 1;
        if (actionId == 0)
            state.ZeroIdChargeQueries++;
        return state.MaxChargesByAction.TryGetValue(actionId, out var max) ? max : (ushort)1;
    }

    [UnmanagedCallersOnly]
    private static unsafe uint StubGetCurrentCharges(ActionManager* _, uint actionId) =>
        _stub is { } s && s.CurrentChargesByAction.TryGetValue(actionId, out var cur) ? cur : 0u;

    [UnmanagedCallersOnly]
    private static unsafe int StubGetRecastGroup(ActionManager* _, int __, uint actionId) =>
        _stub is { } s && s.RecastGroupByAction.TryGetValue(actionId, out var grp) ? grp : 57;

    [UnmanagedCallersOnly]
    private static unsafe int StubGetAdditionalRecastGroup(ActionManager* _, ActionType __, uint actionId) =>
        _stub is { } s && s.AdditionalGroupByAction.TryGetValue(actionId, out var extra) ? extra : -1;

    [UnmanagedCallersOnly]
    private static unsafe RecastDetail* StubGetRecastGroupDetail(ActionManager* _, int group) =>
        _stub is { } s && s.GroupDetailPointers.TryGetValue(group, out var ptr) ? (RecastDetail*)ptr : null;

    [UnmanagedCallersOnly]
    private static unsafe float StubGetRecastTimeForGroup(ActionManager* _, int group) =>
        _stub is { } s && s.GroupDurationSeconds.TryGetValue(group, out var sec) ? sec : 2.5f;

    [UnmanagedCallersOnly]
    private static int StubGetAdjustedRecastTime(ActionType _, uint actionId, byte __) =>
        _stub is { } s && s.SingleChargeMsByAction.TryGetValue(actionId, out var ms) ? ms : 2_500;

    [UnmanagedCallersOnly]
    private static unsafe int StubGetAdjustedCastTime(ActionType _, uint actionId, byte __, ActionManager.CastTimeProc* ___) =>
        _stub is { } s && s.CastTimeMsByAction.TryGetValue(actionId, out var ms) ? ms : 0;

    [UnmanagedCallersOnly]
    private static unsafe uint StubGetActionStatus(ActionManager* _, ActionType __, uint actionId, ulong ___, byte ____, byte _____, uint* ______)
    {
        if (_stub is not { } state)
            return 0u;
        state.ActionStatusQueries++;
        return state.StatusByAction.TryGetValue(actionId, out var status) ? status : 0u;
    }

    [UnmanagedCallersOnly]
    private static float StubGetActionRange(uint actionId) =>
        _stub is { } s && s.RangeByAction.TryGetValue(actionId, out var range) ? range : 25f;

    [UnmanagedCallersOnly]
    private static unsafe byte StubIsActionOffCooldown(ActionManager* _, ActionType __, uint actionId) =>
        _stub is { } s && s.OffCooldownByAction.TryGetValue(actionId, out var off) && off ? (byte)1 : (byte)0;

    [UnmanagedCallersOnly]
    private static unsafe uint StubCheckActionResources(ActionManager* _, ActionType __, uint actionId, void* ___)
    {
        if (_stub is not { } state)
            return 0u;
        state.ResourceQueries++;
        return state.ResourceStatusByAction.TryGetValue(actionId, out var res) ? res : 0u;
    }

    [UnmanagedCallersOnly]
    private static unsafe byte StubIsUnlockLinkUnlockedOrQuestCompleted(UIState* _, uint unlockLinkOrQuestId, byte __, byte ___)
    {
        if (_stub is not { } state)
            return 0;
        state.UnlockLinkQueries++;
        return state.UnlockedLinks.Contains(unlockLinkOrQuestId) ? (byte)1 : (byte)0;
    }

    [UnmanagedCallersOnly]
    private static unsafe byte StubUseAction(
        ActionManager* _,
        ActionType type,
        uint actionId,
        ulong targetId,
        uint __,
        ActionManager.UseActionMode ___,
        uint ____,
        bool* _____)
    {
        if (_stub is not { } state)
            return 0;
        state.UseActionCalls++;
        state.LastUseActionType = type;
        state.LastUseActionId = actionId;
        state.LastUseTargetId = targetId;
        return state.UseActionReturn;
    }

    private sealed class NativeActionStubState
    {
        public ActionManager Manager;
        public ActionManager[]? ManagerBox;
        public nint ManagerPointer;
        public nint UiStatePointer;
        public int ZeroIdChargeQueries;
        public int ActionStatusQueries;
        public int ResourceQueries;
        public int UnlockLinkQueries;
        public int UseActionCalls;
        public ActionType LastUseActionType;
        public uint LastUseActionId;
        public ulong LastUseTargetId;
        public byte UseActionReturn;
        public HashSet<uint> UnlockedLinks { get; } = [];
        public Dictionary<uint, uint> AdjustedByAction { get; } = [];
        public Dictionary<uint, ushort> MaxChargesByAction { get; } = [];
        public Dictionary<uint, uint> CurrentChargesByAction { get; } = [];
        public Dictionary<uint, int> RecastGroupByAction { get; } = [];
        public Dictionary<uint, int> AdditionalGroupByAction { get; } = [];
        public Dictionary<int, float> GroupDurationSeconds { get; } = [];
        public Dictionary<uint, int> SingleChargeMsByAction { get; } = [];
        public Dictionary<uint, int> CastTimeMsByAction { get; } = [];
        public Dictionary<uint, uint> StatusByAction { get; } = [];
        public Dictionary<uint, float> RangeByAction { get; } = [];
        public Dictionary<uint, bool> OffCooldownByAction { get; } = [];
        public Dictionary<uint, uint> ResourceStatusByAction { get; } = [];
        public Dictionary<int, RecastDetail> GroupDetails { get; } = [];
        public Dictionary<int, nint> GroupDetailPointers { get; } = [];
    }

    private sealed class NullDataManager : IDataManager
    {
        public ExcelModule Excel => null!;
        public GameData GameData => null!;
        public bool HasModifiedGameDataFiles => false;
        public ClientLanguage Language => ClientLanguage.English;
        public bool FileExists(string path) => false;
        public FileResource GetFile(string path) => throw new NotImplementedException();
        public T GetFile<T>(string path) where T : FileResource => throw new NotImplementedException();
        public Task<T> GetFileAsync<T>(string path, CancellationToken cancellationToken) where T : FileResource => throw new NotImplementedException();
        public ExcelSheet<T> GetExcelSheet<T>(ClientLanguage? language = null, string? name = null) where T : struct, IExcelRow<T> => null!;
        public SubrowExcelSheet<T> GetSubrowExcelSheet<T>(ClientLanguage? language = null, string? name = null) where T : struct, IExcelSubrow<T> => null!;
    }
}
