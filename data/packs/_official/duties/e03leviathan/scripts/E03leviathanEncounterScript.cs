using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E03leviathan;

/// <summary>
/// Encounter script for Eden's Gate: Inundation Normal ('e03leviathan', Territory 851, CFC 682).
/// Verified against FFLogs v2 cleared logs (B3N769jwqYfyPJXD#1, 9V7nv3BYq1QC2HFJ#9) and Lumina sqpack.
/// Monster Wave (16330, Omen 1 target-area circle) is intentionally left to AutoHazardSensor.
/// </summary>
public sealed class E03leviathanEncounterScript : EcsEncounterModule
{
    public const string Key = "e03leviathan";
    public const uint MapTerritoryId = 851u;

    private const uint OidLeviathan = 0x296Bu;

    private const uint AidTidalRoarCast = 16324u;
    private const uint AidTidalRoarHit = 16325u;
    private const uint AidRipCurrentCast = 16326u;
    private const uint AidRipCurrentResolve = 16327u;
    private const uint AidDrenchingPulseShell = 16328u;
    private const uint AidCrashingPulseShell = 16329u;
    private const uint AidFreakWaveSpread = 16331u;
    private const uint AidKillerWaveStack = 16332u;
    private const uint AidTemporaryCurrentA = 16333u;
    private const uint AidTemporaryCurrentB = 16334u;
    private const uint AidUnderseaQuakeCenter = 16335u;
    private const uint AidUnderseaQuakeShell = 16336u;
    private const uint AidUnderseaQuakeSides = 16337u;
    private const uint AidTidalWaveShell = 16338u;
    private const uint AidTidalWaveKnockback = 16339u;
    private const uint AidTsunamiBossCast = 16340u;
    private const uint AidSwirlingTsunami = 16341u;
    private const uint AidSplashingTsunami = 16342u;
    private const uint AidSmotheringTsunami = 16343u;
    private const uint AidMaelstromShell = 16344u;
    private const uint AidMaelstromPuddle = 16345u;
    private const uint AidSpinningDive = 16347u;
    private const uint AidTidalWaveCompanion = 16400u;
    private const uint AidSurgingTsunami = 16401u;
    private const uint AidSpinningDiveVisual = 16254u;
    private const uint AidTsunamiHelperCast = 17435u;

    private const uint IconRipCurrentTb = 23u;
    private const uint IconSharedStack = 62u;
    private const uint IconSwirlingDonut = 153u;
    private const uint IconFreakWaveSpread = 169u;
    private const uint IconSurgingKnockback = 173u;
    private const uint IconSplashingSpread = 194u;

    private const uint StatusSurgingWaters = 1850u;
    private const uint StatusSwirlingWaters = 1852u;

    private static readonly uint[] ShellActionIds =
    [
        AidTidalRoarHit,
        AidDrenchingPulseShell,
        AidCrashingPulseShell,
        AidUnderseaQuakeShell,
        AidTidalWaveShell,
        AidMaelstromShell,
        AidTidalWaveCompanion,
        AidSpinningDiveVisual
    ];

    public E03leviathanEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f, 0f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Arena bounds verified against planmap.lgb (3 contiguous strips X=80..120, Z=80..120) and FFLogs envelopes.
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f, 0f));
        b.Oid(OidLeviathan, 10, isBoss: true);

        // No-Omen sensor blind spots with explicit Lumina cast durations and geometry.
        b.SimpleAoe(AidSpinningDive, HazardShape.Rect, 46f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5f);
        b.SimpleAoe(AidMaelstromPuddle, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 0.3f);

        // Long diagonal and split-arena line AoEs with explicit Lumina 6s fallback durations.
        b.SimpleAoe(AidTemporaryCurrentA, HazardShape.Rect, 58f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6f);
        b.SimpleAoe(AidTemporaryCurrentB, HazardShape.Rect, 58f, 15f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6f);
        b.SimpleAoe(AidUnderseaQuakeCenter, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6f);
        b.SimpleAoe(AidUnderseaQuakeSides, HazardShape.Rect, 40f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6f);

        // Raidwide hints covering both boss and helper casts.
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidTidalRoarCast, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidTsunamiBossCast, statusId: 0u, severity: 3, hintCode: "tsunami_raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidTsunamiHelperCast, statusId: 0u, severity: 4, hintCode: "tsunami_raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new LeviathanShellOwnershipComponent(this, ShellActionIds));
        ActivatePersistentComponent(new RipCurrentTankBusterComponent(
            this, OidLeviathan, AidRipCurrentCast, AidRipCurrentResolve, IconRipCurrentTb));
        ActivatePersistentComponent(new SharedStackIcon62Component(
            this, IconSharedStack, AidKillerWaveStack, AidSmotheringTsunami, radiusYalms: 6f, durationSec: 6f));
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this, IconFreakWaveSpread, 5f, durationSec: 6f, clearActionId: AidFreakWaveSpread));
        ActivatePersistentComponent(new SpreadFromIconComponent(
            this, IconSplashingSpread, 6f, durationSec: 6f, clearActionId: AidSplashingTsunami));
        ActivatePersistentComponent(new KnockbackComponent(
            this, AidTidalWaveKnockback, 18f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new TsunamiDebuffComponent(
            this,
            StatusSurgingWaters, IconSurgingKnockback, AidSurgingTsunami,
            StatusSwirlingWaters, IconSwirlingDonut, AidSwirlingTsunami));
    }

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    /// <summary>
    /// Registers non-hazard cast wrappers, visual markers, and instant resolve actions so the host
    /// tracks explicit coverage without emitting spurious AutoHazardSensor shapes.
    /// </summary>
    private sealed class LeviathanShellOwnershipComponent : EncounterComponent
    {
        private readonly uint[] _actionIds;

        public LeviathanShellOwnershipComponent(EncounterModule module, uint[] actionIds)
            : base(module)
        {
            _actionIds = actionIds;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
                sink.RegisterOwnedActionId(_actionIds[i]);
        }
    }

    /// <summary>
    /// Handles Rip Current (16326 cast, 16327 anonymous-helper resolve, Icon 23) as a directional linear
    /// tankbuster. Does not clear prematurely on 16326 CastFinished because 16327 fires ~1.1s later.
    /// </summary>
    private sealed class RipCurrentTankBusterComponent : EncounterComponent
    {
        private const int MaxEntries = 4;
        private const float DefaultDurationSec = 6.2f;
        private const float SnapshotWindowSec = 0.35f;
        private const float SimultaneousClearWindowSec = 0.6f;

        private struct Entry
        {
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly uint _bossDataId;
        private readonly uint _castActionId;
        private readonly uint _resolveActionId;
        private readonly uint _iconId;
        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;

        public RipCurrentTankBusterComponent(
            EncounterModule module,
            uint bossDataId,
            uint castActionId,
            uint resolveActionId,
            uint iconId)
            : base(module)
        {
            _bossDataId = bossDataId;
            _castActionId = castActionId;
            _resolveActionId = resolveActionId;
            _iconId = iconId;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(_castActionId);
            sink.RegisterOwnedActionId(_resolveActionId);
            sink.RegisterOwnedHeadmarkerId(_iconId);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != _iconId || targetEntityId == 0UL)
                return;
            Upsert(targetEntityId, nowSec, nowSec + DefaultDurationSec);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != _castActionId)
                return;
            var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            if (targetId == 0UL || targetId == caster.EntityId)
                return;
            var endSec = cast.EndSec > nowSec ? cast.EndSec + 1.1f : nowSec + DefaultDurationSec;
            Upsert(targetId, nowSec, endSec);
        }

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == _castActionId)
                Reset();
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != _resolveActionId)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                var targetMatches = cast.TargetEntityId == 0UL
                    || _entries[i].TargetId == cast.TargetEntityId
                    || _entries[i].EndSec <= nowSec + SimultaneousClearWindowSec;
                if (targetMatches)
                    RemoveAt(i);
            }
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].TargetId == actor.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var hasBoss = false;
            Vector2 bossPos = default;
            ulong bossId = 0UL;
            foreach (ref readonly var a in world.Actors)
            {
                if (a.DataId == _bossDataId && a.IsAlive)
                {
                    hasBoss = true;
                    bossPos = a.PosXZ;
                    bossId = a.EntityId;
                    break;
                }
            }
            if (!hasBoss && world.HasPrimaryBoss && world.PrimaryBoss.IsAlive)
            {
                hasBoss = true;
                bossPos = world.PrimaryBoss.PosXZ;
                bossId = world.PrimaryBoss.EntityId;
            }

            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var tbMask = world.TryFindPartySlot(e.TargetId, out var slot)
                    ? PartyBitMask.FromSlot(slot)
                    : PartyBitMask.Empty;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = bossId,
                    TargetEntityId = e.TargetId,
                    TargetPartyMask = tbMask,
                    ActionOrStatusId = _castActionId,
                    TriggerAtSec = MathF.Max(world.NowSec, e.EndSec),
                    Severity = 4,
                    HintCode = "rip_current_tb"
                });

                if (e.TargetId == selfId || !hasBoss)
                    continue;
                if (!world.TryFindActor(e.TargetId, out var target) || target.IsDead)
                    continue;

                var delta = target.PosXZ - bossPos;
                if (delta.LengthSquared() <= 1e-6f)
                    continue;

                var facing = MechanicsMath.FacingFromDirection(delta);
                var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                var hazardId = _resolveActionId ^ unchecked((uint)e.TargetId);
                sink.SubmitHazard(HazardSpec.Rect(
                    bossPos, facing, 50f, 3f, startSec, e.EndSec,
                    certainty: HazardCertainty.AllyOwnedDynamic,
                    ownerEntityId: e.TargetId,
                    id: hazardId,
                    actionId: _resolveActionId));
            }
        }

        private void Upsert(ulong targetId, float startSec, float endSec)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].TargetId == targetId)
                {
                    if (endSec > _entries[i].EndSec)
                        _entries[i].EndSec = endSec;
                    return;
                }
            }
            if (_count >= MaxEntries)
                return;
            _entries[_count++] = new Entry
            {
                TargetId = targetId,
                StartSec = startSec,
                EndSec = endSec
            };
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }

    /// <summary>
    /// Handles shared stack headmarker 62 (0x003E), which resolves via Killer Wave (16332) or
    /// Smothering Tsunami (16343) in E3N (both 6y circle stacks, ~5.6-5.8s after marker).
    /// </summary>
    private sealed class SharedStackIcon62Component : EncounterComponent
    {
        private const int MaxEntries = 4;
        private const float SimultaneousClearWindowSec = 0.6f;

        private struct Entry
        {
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly uint _iconId;
        private readonly uint _resolveActionA;
        private readonly uint _resolveActionB;
        private readonly float _radiusYalms;
        private readonly float _durationSec;
        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;

        public SharedStackIcon62Component(
            EncounterModule module,
            uint iconId,
            uint resolveActionA,
            uint resolveActionB,
            float radiusYalms,
            float durationSec)
            : base(module)
        {
            _iconId = iconId;
            _resolveActionA = resolveActionA;
            _resolveActionB = resolveActionB;
            _radiusYalms = radiusYalms;
            _durationSec = durationSec;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(_iconId);
            sink.RegisterOwnedActionId(_resolveActionA);
            sink.RegisterOwnedActionId(_resolveActionB);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != _iconId || targetEntityId == 0UL)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].TargetId == targetEntityId)
                {
                    _entries[i].StartSec = nowSec;
                    _entries[i].EndSec = nowSec + _durationSec;
                    return;
                }
            }
            if (_count >= MaxEntries)
                return;
            _entries[_count++] = new Entry
            {
                TargetId = targetEntityId,
                StartSec = nowSec,
                EndSec = nowSec + _durationSec
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != _resolveActionA && cast.ActionId != _resolveActionB)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                var targetMatches = cast.TargetEntityId == 0UL
                    || _entries[i].TargetId == cast.TargetEntityId
                    || _entries[i].EndSec <= nowSec + SimultaneousClearWindowSec;
                if (targetMatches)
                    RemoveAt(i);
            }
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].TargetId == actor.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 1.0f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var selfId = world.Player.EntityId;
            var goalRadius = MathF.Max(1f, _radiusYalms * 0.8f);
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var isSelf = e.TargetId == selfId;
                Vector2 pos;
                if (isSelf)
                {
                    if (world.Player.IsDead)
                        continue;
                    pos = world.Player.PosXZ;
                }
                else if (world.TryFindActor(e.TargetId, out var target) && !target.IsDead)
                {
                    pos = target.PosXZ;
                }
                else
                {
                    continue;
                }

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.PersonalDamage,
                    TargetEntityId = e.TargetId,
                    TargetPartyMask = PartyBitMask.All8,
                    ActionOrStatusId = _resolveActionA,
                    TriggerAtSec = MathF.Max(world.NowSec, e.EndSec),
                    Severity = 3,
                    HintCode = "stack_soak"
                });

                if (_count == 1)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = pos,
                        RadiusYalms = goalRadius,
                        TargetEntityId = e.TargetId,
                        IsPartyStack = e.EndSec > world.NowSec && world.TryFindPartySlot(e.TargetId, out _),
                        TargetPartyMask = PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = e.StartSec,
                        EndSec = e.EndSec,
                        IsMandatory = true
                    });
                }
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }

    /// <summary>
    /// Handles E3N Tsunami debuff headmarkers not covered by standard Spread/Stack components:
    /// Surging Waters (1850 / Icon 173 -> 16401 radial 17.5y knockback) and
    /// Swirling Waters (1852 / Icon 153 -> 16341 donut, conservative inner=5y outer=30y).
    /// </summary>
    private sealed class TsunamiDebuffComponent : EncounterComponent
    {
        private const int MaxEntries = 4;
        private const float MarkerDurationSec = 6.0f;
        private const float SnapshotWindowSec = 0.35f;
        private const float SurgingKnockbackDistanceYalms = 17.5f;
        private const float SwirlingInnerRadiusYalms = 5f;
        private const float SwirlingOuterRadiusYalms = 30f;
        private const float SimultaneousClearWindowSec = 0.6f;

        private enum DebuffKind : byte
        {
            SurgingKnockback = 1,
            SwirlingDonut = 2
        }

        private struct Entry
        {
            public DebuffKind Kind;
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly uint _surgingStatusId;
        private readonly uint _surgingIconId;
        private readonly uint _surgingResolveId;
        private readonly uint _swirlingStatusId;
        private readonly uint _swirlingIconId;
        private readonly uint _swirlingResolveId;
        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;

        public TsunamiDebuffComponent(
            EncounterModule module,
            uint surgingStatusId,
            uint surgingIconId,
            uint surgingResolveId,
            uint swirlingStatusId,
            uint swirlingIconId,
            uint swirlingResolveId)
            : base(module)
        {
            _surgingStatusId = surgingStatusId;
            _surgingIconId = surgingIconId;
            _surgingResolveId = surgingResolveId;
            _swirlingStatusId = swirlingStatusId;
            _swirlingIconId = swirlingIconId;
            _swirlingResolveId = swirlingResolveId;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(_surgingIconId);
            sink.RegisterOwnedActionId(_surgingResolveId);
            sink.RegisterOwnedHeadmarkerId(_swirlingIconId);
            sink.RegisterOwnedActionId(_swirlingResolveId);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (targetEntityId == 0UL)
                return;
            if (iconId == _surgingIconId)
                Upsert(DebuffKind.SurgingKnockback, targetEntityId, nowSec, nowSec + MarkerDurationSec);
            else if (iconId == _swirlingIconId)
                Upsert(DebuffKind.SwirlingDonut, targetEntityId, nowSec, nowSec + MarkerDurationSec);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            DebuffKind kind;
            if (cast.ActionId == _surgingResolveId)
                kind = DebuffKind.SurgingKnockback;
            else if (cast.ActionId == _swirlingResolveId)
                kind = DebuffKind.SwirlingDonut;
            else
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].Kind != kind)
                    continue;
                var targetMatches = cast.TargetEntityId == 0UL
                    || _entries[i].TargetId == cast.TargetEntityId
                    || _entries[i].EndSec <= nowSec + SimultaneousClearWindowSec;
                if (targetMatches)
                    RemoveAt(i);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            DebuffKind kind;
            if (status.StatusId == _surgingStatusId)
                kind = DebuffKind.SurgingKnockback;
            else if (status.StatusId == _swirlingStatusId)
                kind = DebuffKind.SwirlingDonut;
            else
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].Kind == kind && _entries[i].TargetId == actor.EntityId)
                    RemoveAt(i);
            }
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].TargetId == actor.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var isSelf = e.TargetId == selfId;
                Vector2 pos;
                if (isSelf)
                {
                    if (world.Player.IsDead)
                        continue;
                    pos = world.Player.PosXZ;
                }
                else if (world.TryFindActor(e.TargetId, out var target) && !target.IsDead)
                {
                    pos = target.PosXZ;
                }
                else
                {
                    continue;
                }

                if (e.Kind == DebuffKind.SurgingKnockback)
                {
                    sink.SubmitKinematicsOverride(new KinematicsSpec
                    {
                        Kind = KinematicsKind.Knockback,
                        ActionId = _surgingResolveId,
                        SourceEntityId = e.TargetId,
                        OriginXZ = pos,
                        DistanceYalms = SurgingKnockbackDistanceYalms,
                        StartSec = e.StartSec,
                        EndSec = e.EndSec,
                        IsRadial = true,
                        ImmuneCanNegate = true,
                        TargetPartyMask = PartyBitMask.All8
                    });
                }
                else
                {
                    if (isSelf)
                    {
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.PersonalDamage,
                            TargetEntityId = e.TargetId,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty,
                            ActionOrStatusId = _swirlingResolveId,
                            TriggerAtSec = MathF.Max(world.NowSec, e.EndSec),
                            Severity = 3,
                            HintCode = "swirling_donut"
                        });
                        continue;
                    }

                    var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                    var hazardId = _swirlingResolveId ^ unchecked((uint)e.TargetId);
                    sink.SubmitHazard(HazardSpec.Donut(
                        pos, SwirlingInnerRadiusYalms, SwirlingOuterRadiusYalms,
                        startSec, e.EndSec,
                        certainty: HazardCertainty.DeterministicStatic,
                        ownerEntityId: e.TargetId,
                        id: hazardId,
                        dangerWeight: 2f,
                        actionId: _swirlingResolveId));
                }
            }
        }

        private void Upsert(DebuffKind kind, ulong targetId, float startSec, float endSec)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].Kind == kind && _entries[i].TargetId == targetId)
                {
                    _entries[i].StartSec = startSec;
                    _entries[i].EndSec = endSec;
                    return;
                }
            }
            if (_count >= MaxEntries)
                return;
            _entries[_count++] = new Entry
            {
                Kind = kind,
                TargetId = targetId,
                StartSec = startSec,
                EndSec = endSec
            };
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }
}
