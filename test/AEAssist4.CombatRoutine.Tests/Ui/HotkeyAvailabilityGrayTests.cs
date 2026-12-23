using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.MemApi;
using AEAssist4.Jobs.Astrologian;
using AEAssist4.Jobs.Dragoon;
using AEAssist4.Jobs.Paladin;
using AEAssist4.Jobs.Scholar;
using AEAssist4.Jobs.WhiteMage;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 热键窗格除独立冷却外的置灰判据：动作未解锁、等级不足或使用条件不满足都视为不可用。
// 这里只测纯函数与动作查询分派，不触碰 ImGui 与游戏内存。
public sealed class HotkeyAvailabilityGrayTests
{
    [Theory]
    [InlineData(false, false, false)] // 无冷却、动作可用：不灰
    [InlineData(true, false, true)]   // 独立冷却：灰
    [InlineData(false, true, true)]   // 动作不可用：灰
    [InlineData(true, true, true)]    // 冷却叠加动作不可用：仍灰
    public void IconIsUnavailableOnCooldownOrUnavailableAction(bool coolingDown, bool actionUnavailable, bool expected)
        => Assert.Equal(expected, RotationOverlayRenderer.IsHotkeyIconUnavailable(coolingDown, actionUnavailable));

    // 自身目标走自身目标检查；友方/倒地队友/地面或非当前目标的自定义释放对象走不依赖当前目标的检查。
    [Theory]
    [InlineData(ActionTargetCompatibility.Friendly, null, RotationOverlayRenderer.HotkeyConditionCheck.TargetAgnostic)]
    [InlineData(ActionTargetCompatibility.DeadPartyMember, null, RotationOverlayRenderer.HotkeyConditionCheck.TargetAgnostic)]
    [InlineData(ActionTargetCompatibility.Ground, null, RotationOverlayRenderer.HotkeyConditionCheck.TargetAgnostic)]
    [InlineData(ActionTargetCompatibility.Self, null, RotationOverlayRenderer.HotkeyConditionCheck.SelfTarget)]
    [InlineData(ActionTargetCompatibility.Hostile, null, RotationOverlayRenderer.HotkeyConditionCheck.Native)]
    [InlineData(ActionTargetCompatibility.Any, null, RotationOverlayRenderer.HotkeyConditionCheck.Native)]
    [InlineData(ActionTargetCompatibility.Hostile, CustomHotkeyTargetKind.CurrentTarget, RotationOverlayRenderer.HotkeyConditionCheck.Native)]
    [InlineData(ActionTargetCompatibility.Self, CustomHotkeyTargetKind.CurrentTarget, RotationOverlayRenderer.HotkeyConditionCheck.SelfTarget)]
    [InlineData(ActionTargetCompatibility.Hostile, CustomHotkeyTargetKind.Self, RotationOverlayRenderer.HotkeyConditionCheck.SelfTarget)]
    [InlineData(ActionTargetCompatibility.Hostile, CustomHotkeyTargetKind.TargetOfTarget, RotationOverlayRenderer.HotkeyConditionCheck.TargetAgnostic)]
    [InlineData(ActionTargetCompatibility.Hostile, CustomHotkeyTargetKind.FocusTarget, RotationOverlayRenderer.HotkeyConditionCheck.TargetAgnostic)]
    [InlineData(ActionTargetCompatibility.Hostile, CustomHotkeyTargetKind.MouseOver, RotationOverlayRenderer.HotkeyConditionCheck.TargetAgnostic)]
    [InlineData(ActionTargetCompatibility.Hostile, CustomHotkeyTargetKind.LastSelectedHostile, RotationOverlayRenderer.HotkeyConditionCheck.TargetAgnostic)]
    [InlineData(ActionTargetCompatibility.Hostile, CustomHotkeyTargetKind.LowestHpPartyMember, RotationOverlayRenderer.HotkeyConditionCheck.TargetAgnostic)]
    [InlineData(ActionTargetCompatibility.Hostile, CustomHotkeyTargetKind.LastSelectedPartyMember, RotationOverlayRenderer.HotkeyConditionCheck.TargetAgnostic)]
    [InlineData(ActionTargetCompatibility.Hostile, CustomHotkeyTargetKind.PartySlot, RotationOverlayRenderer.HotkeyConditionCheck.TargetAgnostic)]
    [InlineData(ActionTargetCompatibility.Hostile, CustomHotkeyTargetKind.Default, RotationOverlayRenderer.HotkeyConditionCheck.Native)]
    public void ConditionCheckClassifiesCompatibilityAndCustomTargetKind(
        ActionTargetCompatibility? compatibility, CustomHotkeyTargetKind? customTargetKind, RotationOverlayRenderer.HotkeyConditionCheck expected)
        => Assert.Equal(expected, RotationOverlayRenderer.ConditionCheckFor(compatibility, customTargetKind));

    [Fact]
    public void MissingCompatibilityFallsBackToNativeConditionCheck()
        => Assert.Equal(RotationOverlayRenderer.HotkeyConditionCheck.Native, RotationOverlayRenderer.ConditionCheckFor(null, null));

    [Fact]
    public void SelfTargetUsesSelfTargetConditions()
    {
        var action = new RecordingAction(levelEnough: true, conditionsMet: true);
        Assert.False(RotationOverlayRenderer.IsHotkeyActionUnavailable(action, 43, ActionTargetCompatibility.Self, null));
        Assert.Equal(1, action.SelfTargetCalls);
        Assert.Equal(0, action.NativeCalls);
    }

    [Fact]
    public void CustomSelfTargetOverridesHostileCompatibility()
    {
        var action = new RecordingAction(levelEnough: true, conditionsMet: true);
        Assert.False(RotationOverlayRenderer.IsHotkeyActionUnavailable(
            action, 7549, ActionTargetCompatibility.Hostile, CustomHotkeyTargetKind.Self));
        Assert.Equal(1, action.SelfTargetCalls);
        Assert.Equal(0, action.NativeCalls);
    }

    [Theory]
    [InlineData(CustomHotkeyTargetKind.TargetOfTarget)]
    [InlineData(CustomHotkeyTargetKind.FocusTarget)]
    [InlineData(CustomHotkeyTargetKind.MouseOver)]
    [InlineData(CustomHotkeyTargetKind.LastSelectedHostile)]
    [InlineData(CustomHotkeyTargetKind.LowestHpPartyMember)]
    [InlineData(CustomHotkeyTargetKind.LastSelectedPartyMember)]
    [InlineData(CustomHotkeyTargetKind.PartySlot)]
    public void CustomNonCurrentTargetUsesTargetAgnosticConditions(CustomHotkeyTargetKind customTargetKind)
    {
        var action = new RecordingAction(levelEnough: true, conditionsMet: false);
        Assert.False(RotationOverlayRenderer.IsHotkeyActionUnavailable(action, 7549, ActionTargetCompatibility.Hostile, customTargetKind));
        Assert.True(action.UnlockedCalled);
        Assert.True(action.ResourceCalled);
        Assert.Equal(0, action.NativeCalls);
        Assert.Equal(0, action.SelfTargetCalls);
    }

    [Fact]
    public void HostileCurrentTargetUsesNativeConditions()
    {
        var action = new RecordingAction(levelEnough: true, conditionsMet: false);
        Assert.True(RotationOverlayRenderer.IsHotkeyActionUnavailable(action, 7549, ActionTargetCompatibility.Hostile, null));
        Assert.Equal(1, action.NativeCalls);
        Assert.Equal(0, action.SelfTargetCalls);
    }

    [Fact]
    public void LevelInsufficientShortCircuitsConditionQueries()
    {
        var action = new RecordingAction(levelEnough: false, conditionsMet: true);
        Assert.True(RotationOverlayRenderer.IsHotkeyActionUnavailable(action, 43, ActionTargetCompatibility.Self, null));
        Assert.False(action.UnlockedCalled);
        Assert.False(action.ResourceCalled);
        Assert.Equal(0, action.NativeCalls);
        Assert.Equal(0, action.SelfTargetCalls);
    }

    [Fact]
    public void TargetCompatibilityResolvesFromCatalogByCanonicalId()
    {
        var catalog = new ActionCatalog(
        [
            new ActionCatalogEntry(new("friendly"), ActionKind.Ogcd, 123, ActionTargetCompatibility.Friendly, false),
            new ActionCatalogEntry(new("hostile"), ActionKind.Ogcd, 456, ActionTargetCompatibility.Hostile, false),
        ]);

        Assert.Equal(ActionTargetCompatibility.Friendly, HotkeyIconResolver.TargetCompatibilityFor(catalog, 123));
        Assert.Equal(ActionTargetCompatibility.Hostile, HotkeyIconResolver.TargetCompatibilityFor(catalog, 456));
        Assert.Null(HotkeyIconResolver.TargetCompatibilityFor(catalog, 999));
        Assert.Null(HotkeyIconResolver.TargetCompatibilityFor(catalog, 0));
    }

    // 未在动作目录中声明的自定义技能热键，用游戏动作表的目标标记补出同一套兼容类别。
    [Fact]
    public void TargetInfoMapsToCompatibilityForCustomHotkeys()
    {
        Assert.Equal(ActionTargetCompatibility.Ground, HotkeyIconResolver.CompatibilityFromTargetInfo(Info(targetArea: true)));
        Assert.Equal(ActionTargetCompatibility.DeadPartyMember, HotkeyIconResolver.CompatibilityFromTargetInfo(Info(dead: true)));
        Assert.Equal(ActionTargetCompatibility.Friendly, HotkeyIconResolver.CompatibilityFromTargetInfo(Info(party: true, ally: true)));
        Assert.Equal(ActionTargetCompatibility.Hostile, HotkeyIconResolver.CompatibilityFromTargetInfo(Info(hostile: true)));
        Assert.Equal(ActionTargetCompatibility.Self, HotkeyIconResolver.CompatibilityFromTargetInfo(Info(self: true)));
        Assert.Null(HotkeyIconResolver.CompatibilityFromTargetInfo(new ActionTargetInfo(false, false, false, false, false, false, false)));

        static ActionTargetInfo Info(bool targetArea = false, bool self = false, bool hostile = false,
            bool party = false, bool ally = false, bool dead = false)
            => new(false, targetArea, self, hostile, party, ally, dead);
    }

    // 各职业实际动作目录里的目标兼容类别保持不变：友方/地面/自身类热键走对应的判定分支。
    [Fact]
    public void RepresentativeJobHotkeyActionsKeepExpectedCompatibility()
    {
        static ActionTargetCompatibility? Resolve(ActionCatalog catalog, ActionCatalogEntry entry)
            => HotkeyIconResolver.TargetCompatibilityFor(catalog, entry.CanonicalId);

        Assert.Equal(ActionTargetCompatibility.Friendly, Resolve(WhiteMageActions.Catalog, WhiteMageActions.Benison));
        Assert.Equal(ActionTargetCompatibility.Friendly, Resolve(AstrologianActions.Catalog, AstrologianActions.Exaltation));
        Assert.Equal(ActionTargetCompatibility.Friendly, Resolve(ScholarActions.Catalog, ScholarActions.Excogitation));
        Assert.Equal(ActionTargetCompatibility.Friendly, Resolve(PaladinActions.Catalog, PaladinActions.Shirk));
        Assert.Equal(ActionTargetCompatibility.Ground, Resolve(ScholarActions.Catalog, ScholarActions.SacredSoil));
        Assert.Equal(ActionTargetCompatibility.Ground, Resolve(WhiteMageActions.Catalog, WhiteMageActions.Bell));
        Assert.Equal(ActionTargetCompatibility.Hostile, Resolve(DragoonActions.Catalog, DragoonActions.Feint));
        Assert.Equal(ActionTargetCompatibility.Self, Resolve(DragoonActions.Catalog, DragoonActions.TrueNorth));
    }

    // 记录动作查询方式的最小替身：验证各分支调用的是自身目标、不依赖目标还是当前目标的条件判定。
    private sealed class RecordingAction(bool levelEnough, bool conditionsMet) : IMemApiAction
    {
        public int NativeCalls { get; private set; }
        public int SelfTargetCalls { get; private set; }
        public bool UnlockedCalled { get; private set; }
        public bool ResourceCalled { get; private set; }

        public float AnimationLock => 0f;
        public uint? SkillSpeed => 420;
        public uint? SpellSpeed => 420;
        public uint? CriticalHit => 2000;
        public uint? DirectHit => 1500;
        public uint? Determination => 1500;

        public bool IsUnlocked(uint spellId)
        {
            UnlockedCalled = true;
            return true;
        }

        public bool IsReady(uint spellId) => conditionsMet;

        public bool AreUseConditionsMet(uint spellId, bool targetSelf = false)
        {
            if (targetSelf)
                SelfTargetCalls++;
            else
                NativeCalls++;
            return conditionsMet;
        }

        public bool IsLevelEnough(uint spellId) => levelEnough;
        public bool IsActionOffCooldown(uint spellId) => true;

        public bool IsResourceSufficient(uint spellId)
        {
            ResourceCalled = true;
            return true;
        }

        public float GetGCDDurationMs() => 2500f;
        public float GetRemainingGCDMs() => 0f;
        public float GetCooldownMs(uint spellId) => 0f;
        public float GetNextChargeMs(uint spellId) => 0f;
        public TimeSpan GetRecastTime(uint spellId) => TimeSpan.FromSeconds(60);
        public uint CurrentCharges(uint spellId) => 1;
        public int MaxCharges(uint spellId) => 1;
        public uint CheckActionChange(uint spellId) => spellId;
        public ActionRangeCheck CheckActionRange(uint spellId, ResolvedActionTarget frozenTarget) => ActionRangeCheck.Ok;
        public float GetActionRange(uint spellId) => 25f;
        public ushort? RecastGroup(uint spellId) => 57;
        public uint CurrentCastingActionId() => 0;
        public long GetCastTimeMs(uint spellId) => 0;
        public ItemStateRead ReadItemState(uint itemId) => new(false, false, 0f, 0f);
        public ActionSequenceRead ReadActionSequence() => new(true, false, 0, 0);
        public ActionUseResult TryUseAction(uint actionId, NativeActionKind actionKind, ResolvedActionTarget target)
            => ActionUseResult.Success;
    }
}
