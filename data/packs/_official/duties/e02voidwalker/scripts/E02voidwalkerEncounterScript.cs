using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.E02voidwalker;

/// <summary>
/// Encounter script for Eden's Gate: Descent (e02voidwalker, Territory 850, CFC 684).
/// Verified against CN FFLogs v2 clears (Zone 29 / Enc 66 / diff=100) and Lumina action/status tables.
/// </summary>
public sealed class E02voidwalkerEncounterScript : EcsEncounterModule
{
    public const string Key = "e02voidwalker";
    public const uint MapTerritoryId = 850u;

    // Actor OIDs (FFLogs verified for boss/hand; Nyx retained from BMR CFC 684).
    public const uint OidBoss = 0x290Cu;          // 10508 Voidwalker
    public const uint OidNyx = 0x290Du;           // 10509 Nyx (moving voidzone)
    public const uint OidHandOfErebos = 0x290Eu;  // 10510 The Hand of Erebos

    // Action IDs (strictly E2N; E2S 15951-15980, 15983-15988, 16563-16565 excluded).
    public const uint AidDoomvoidGuillotine = 15931u;     // cast 4.0s, CT=12, ER=50, XA=10, Omen=33
    public const uint AidDoomvoidSlicer = 15932u;         // cast 4.0s, CT=10, ER=30, XA=0, Omen=244
    public const uint AidSpellInWaiting = 15934u;         // cast 3.0s, CT=1, boss buff 1808
    public const uint AidUnholyDarknessCast = 15935u;     // cast 5.0s, CT=1, stack shell
    public const uint AidUnholyDarknessResolve = 15936u;  // instant, CT=2, ER=6 party stack
    public const uint AidUnholyDarknessDelayed = 15937u;  // instant, CT=1, applies status 1809 + 2057
    public const uint AidDarkFireCast = 15938u;           // cast 5.0s, CT=1, spread shell
    public const uint AidDarkFireResolve = 15939u;        // instant, CT=2, ER=8 spread
    public const uint AidDarkFireDelayed = 15940u;        // instant, CT=1, applies status 1810 + 2058
    public const uint AidEmptyHateKnockback = 15942u;     // cast 6.0s, CT=12, ER=50, XA=40, Omen=229 (actual knockback hit)
    public const uint AidShadowflameA = 15949u;           // cast 4.0s, Lumina E2N tankbuster
    public const uint AidShadowflameB = 15950u;           // cast 4.0s, Lumina E2N tankbuster
    public const uint AidEntropyResolve = 15982u;         // cast 6.5s, CT=2, ER=50 raidwide
    public const uint AidShadoweyeCast = 16566u;          // cast 5.0s, CT=1, gaze shell
    public const uint AidShadoweyeResolve = 16567u;       // instant, CT=6, ER=100 petrify gaze
    public const uint AidShadoweyeDelayed = 16568u;       // instant, CT=1, applies status 1812 + 2060

    // Headmarker IDs (all 7 verified from 3 FFLogs v2 clears).
    public const uint IconUnholyDarkness = 62u;           // 0x003E immediate 6y stack (~5.86s before 15936)
    public const uint IconDarkFire = 76u;                 // 0x004C immediate 8y spread (~5.87s before 15939)
    public const uint IconShadoweye = 179u;               // 0x00B3 immediate gaze (~5.86s before 16567)
    public const uint IconDelayedUnholyDarkness = 180u;   // 0x00B4 queued delayed stack telegraph
    public const uint IconDelayedDarkFire = 181u;         // 0x00B5 queued delayed spread telegraph
    public const uint IconDelayedShadoweye = 183u;        // 0x00B7 queued delayed gaze telegraph
    public const uint IconDelayedResolveCountdown = 184u; // 0x00B8 5.5s resolve-imminent countdown ring

    // Tether IDs (verified from 3 FFLogs v2 clears).
    public const uint TetherHandOfErebos = 92u;           // 0x005C Voidwalker -> Hand of Erebos visual link

    // Delayed Spell-in-Waiting Status IDs (Lumina + FFLogs verified).
    public const uint SidDelayedUnholyDarkness = 1809u;
    public const uint SidDelayedDarkFire = 1810u;
    public const uint SidDelayedShadoweye = 1812u;

    // Arena verified via planmap.lgb LVD_maprange_01 (15.5x20.5) and FFLogs player bounds X=[86.44,113.97] Z=[82.12,117.93].
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 15f, 20f, 0f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public E02voidwalkerEncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseBounds);
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidHandOfErebos, 20, isBoss: false);
        b.SimpleAoe(AidDoomvoidGuillotine, HazardShape.Rect, 50f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.SimpleAoe(AidDoomvoidSlicer, HazardShape.Donut, 30f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidShadowflameA, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidShadowflameB, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEmptyHateKnockback, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEntropyResolve, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: OidNyx, dropActionId: 0u));
        // Immediate stack/spread durations raised from 5.0s to 6.0s to cover observed 5.86s-5.87s marker-to-hit windows.
        ActivatePersistentComponent(new StackWithIconComponent(this, IconUnholyDarkness, AidUnholyDarknessResolve, 6f, durationSec: 6.0f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconDarkFire, 8f, durationSec: 6.0f, clearActionId: AidDarkFireResolve));
        // Bound to 15942 (6.0s actual knockback hit) instead of 15941 (5.5s shell ending 0.5s early).
        ActivatePersistentComponent(new KnockbackComponent(this, AidEmptyHateKnockback, 25f, isRadial: false, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new ShadoweyeGazeComponent(this));
        ActivatePersistentComponent(new SpellInWaitingComponent(this));
    }

    /// <summary>
    /// Tracks immediate Shadoweye (icon 179 -> 16567) and delayed Spell-in-Waiting Shadoweye (status 1812 -> 16567)
    /// as player-centered gaze constraints, activating delayed gazes only inside the final countdown window.
    /// </summary>
    private sealed class ShadoweyeGazeComponent : EncounterComponent
    {
        private const int MaxEntries = 4;
        private const float ImmediateDurationSec = 6.0f;
        private const float CountdownWindowSec = 5.5f;
        private const float CountdownLeadSec = 0.5f;
        private const float PostCastGraceSec = 0.25f;

        private struct Entry
        {
            public ulong TargetId;
            public float StartSec;
            public float ActiveFromSec;
            public float EndSec;
            public bool IsDelayed;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;

        public ShadoweyeGazeComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidShadoweyeCast);
            sink.RegisterOwnedActionId(AidShadoweyeResolve);
            sink.RegisterOwnedActionId(AidShadoweyeDelayed);
            sink.RegisterOwnedHeadmarkerId(IconShadoweye);
            sink.RegisterOwnedHeadmarkerId(IconDelayedShadoweye);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconShadoweye || targetEntityId == 0UL)
                return;
            Upsert(targetEntityId, nowSec, nowSec, nowSec + ImmediateDurationSec, isDelayed: false);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidDelayedShadoweye || actor.EntityId == 0UL)
                return;
            var remaining = MathF.Max(0.5f, status.RemainingSec);
            var endSec = nowSec + remaining;
            var activeFrom = MathF.Max(nowSec, endSec - CountdownWindowSec - CountdownLeadSec);
            Upsert(actor.EntityId, activeFrom, activeFrom, endSec, isDelayed: true);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidDelayedShadoweye || actor.EntityId == 0UL)
                return;
            // Keep brief grace because 16567 fires ~0.09s after status 1812 expires.
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].IsDelayed && _entries[i].TargetId == actor.EntityId)
                    _entries[i].EndSec = MathF.Min(_entries[i].EndSec, nowSec + PostCastGraceSec);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidShadoweyeResolve)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (nowSec >= _entries[i].ActiveFromSec)
                    _entries[i].EndSec = MathF.Min(_entries[i].EndSec, nowSec);
            }
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByTarget(actor.EntityId);

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByTarget(actor.EntityId);

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + PostCastGraceSec)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (world.NowSec < e.ActiveFromSec || e.TargetId == 0UL || e.TargetId == selfId)
                    continue;
                if (!world.TryFindActor(e.TargetId, out var target) || target.IsDead)
                    continue;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Gaze,
                    OriginXZ = target.PosXZ,
                    DirectionRad = 0f,
                    DistanceYalms = 0f,
                    StartSec = e.StartSec,
                    EndSec = e.EndSec,
                    ActionId = AidShadoweyeResolve,
                    SourceEntityId = e.TargetId,
                    ExtraParam = 0,
                    TargetPartyMask = PartyBitMask.All8
                });
            }
        }

        private void Upsert(ulong targetId, float startSec, float activeFromSec, float endSec, bool isDelayed)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].TargetId == targetId && _entries[i].IsDelayed == isDelayed)
                {
                    _entries[i].StartSec = startSec;
                    _entries[i].ActiveFromSec = activeFromSec;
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
                ActiveFromSec = activeFromSec,
                EndSec = endSec,
                IsDelayed = isDelayed
            };
        }

        private void RemoveByTarget(ulong targetId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].TargetId == targetId)
                    RemoveAt(i);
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
    /// Tracks delayed Spell-in-Waiting Unholy Darkness (status 1809 -> 15936 6y stack) and Dark Fire III
    /// (status 1810 -> 15939 8y spread), suppresses telegraph headmarkers 180/181/184 and visual tether 92,
    /// and activates each mechanic only inside its final countdown window before resolution.
    /// </summary>
    private sealed class SpellInWaitingComponent : EncounterComponent
    {
        private const int MaxEntries = 12;
        private const float StackRadiusYalms = 6.0f;
        private const float SpreadRadiusYalms = 8.0f;
        private const float CountdownWindowSec = 5.5f;
        private const float CountdownLeadSec = 0.5f;
        private const float SnapshotWindowSec = 0.35f;
        private const float PostStatusGraceSec = 0.25f;
        private const float ExpiryGraceSec = 0.50f;

        private struct Entry
        {
            public ulong TargetId;
            public bool IsStack;
            public float ActiveFromSec;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];
        private int _count;

        public SpellInWaitingComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSpellInWaiting);
            sink.RegisterOwnedActionId(AidUnholyDarknessCast);
            sink.RegisterOwnedActionId(AidUnholyDarknessDelayed);
            sink.RegisterOwnedActionId(AidDarkFireCast);
            sink.RegisterOwnedActionId(AidDarkFireDelayed);
            sink.RegisterOwnedHeadmarkerId(IconDelayedUnholyDarkness);
            sink.RegisterOwnedHeadmarkerId(IconDelayedDarkFire);
            sink.RegisterOwnedHeadmarkerId(IconDelayedResolveCountdown);
            sink.RegisterOwnedTetherId(TetherHandOfErebos);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.EntityId == 0UL)
                return;
            if (status.StatusId == SidDelayedUnholyDarkness)
                Upsert(actor.EntityId, isStack: true, nowSec, MathF.Max(0.5f, status.RemainingSec));
            else if (status.StatusId == SidDelayedDarkFire)
                Upsert(actor.EntityId, isStack: false, nowSec, MathF.Max(0.5f, status.RemainingSec));
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.EntityId == 0UL)
                return;
            var isStack = status.StatusId == SidDelayedUnholyDarkness;
            if (!isStack && status.StatusId != SidDelayedDarkFire)
                return;
            // Status expires ~0.09s before the resolve ActionEffect fires; retain a brief grace window.
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].IsStack == isStack && _entries[i].TargetId == actor.EntityId)
                    _entries[i].EndSec = MathF.Min(_entries[i].EndSec, nowSec + PostStatusGraceSec);
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidUnholyDarknessResolve)
                ClearResolved(isStack: true, cast.TargetEntityId, nowSec);
            else if (cast.ActionId == AidDarkFireResolve)
                ClearResolved(isStack: false, cast.TargetEntityId, nowSec);
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByTarget(actor.EntityId);

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByTarget(actor.EntityId);

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _entries[i].EndSec + ExpiryGraceSec)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var selfId = world.Player.EntityId;
            var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.Empty;
            var hasSelfStack = false;
            var activeStackCount = 0;
            var firstStackIdx = -1;
            Vector2 firstStackPos = default;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (world.NowSec < e.ActiveFromSec || e.TargetId == 0UL)
                    continue;

                if (e.IsStack)
                {
                    if (!TryResolveAlivePos(in world, e.TargetId, out var pos))
                        continue;
                    if (e.TargetId == selfId)
                        hasSelfStack = true;
                    if (firstStackIdx < 0)
                    {
                        firstStackIdx = i;
                        firstStackPos = pos;
                    }
                    activeStackCount++;
                }
                else
                {
                    if (e.TargetId == selfId)
                    {
                        sink.SubmitCombatHint(new CombatHintSpec
                        {
                            Kind = CombatHintKind.PersonalDamage,
                            TargetEntityId = selfId,
                            TargetPartyMask = selfMask,
                            ActionOrStatusId = AidDarkFireResolve,
                            TriggerAtSec = MathF.Max(world.NowSec, e.EndSec),
                            Severity = 3,
                            HintCode = "siw_spread_self"
                        });
                        continue;
                    }

                    if (!world.TryFindActor(e.TargetId, out var ally) || ally.IsDead)
                        continue;

                    var startSec = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                    var hazardId = AidDarkFireResolve ^ unchecked((uint)e.TargetId) ^ unchecked((uint)(e.TargetId >> 32));
                    sink.SubmitHazard(HazardSpec.Circle(
                        ally.PosXZ,
                        SpreadRadiusYalms,
                        startSec,
                        e.EndSec,
                        HazardCertainty.DeterministicStatic,
                        e.TargetId,
                        hazardId,
                        dangerWeight: 2f,
                        actionId: AidDarkFireResolve) with
                    {
                        SuppressSpatialPreemptionJitter = true
                    });
                }
            }

            if (activeStackCount == 0 || firstStackIdx < 0)
                return;

            var goalRadius = MathF.Max(1f, StackRadiusYalms * 0.8f);
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                if (!e.IsStack || world.NowSec < e.ActiveFromSec || e.TargetId == 0UL)
                    continue;
                if (!TryResolveAlivePos(in world, e.TargetId, out var pos))
                    continue;

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.PersonalDamage,
                    TargetEntityId = e.TargetId,
                    TargetPartyMask = PartyBitMask.All8,
                    ActionOrStatusId = AidUnholyDarknessResolve,
                    TriggerAtSec = MathF.Max(world.NowSec, e.EndSec),
                    Severity = 3,
                    HintCode = e.TargetId == selfId ? "siw_stack_self" : "siw_stack_soak"
                });

                if (hasSelfStack && e.TargetId != selfId)
                {
                    var hazStart = MathF.Max(world.NowSec, e.EndSec - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Circle(
                        pos,
                        StackRadiusYalms,
                        hazStart,
                        e.EndSec,
                        HazardCertainty.DeterministicStatic,
                        e.TargetId,
                        AidUnholyDarknessResolve ^ unchecked((uint)e.TargetId),
                        dangerWeight: 2f,
                        actionId: AidUnholyDarknessResolve));
                }
            }

            if (hasSelfStack)
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StackOnAlly,
                    TargetXZ = world.Player.PosXZ,
                    RadiusYalms = goalRadius,
                    TargetEntityId = selfId,
                    IsPartyStack = activeStackCount == 1,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 5f,
                    StartSec = _entries[firstStackIdx].ActiveFromSec,
                    EndSec = _entries[firstStackIdx].EndSec,
                    IsMandatory = true
                });
                return;
            }

            ref readonly var stack = ref _entries[firstStackIdx];
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = firstStackPos,
                RadiusYalms = goalRadius,
                TargetEntityId = stack.TargetId,
                IsPartyStack = activeStackCount == 1 && world.TryFindPartySlot(stack.TargetId, out _),
                TargetPartyMask = PartyBitMask.All8,
                Weight = 5f,
                StartSec = stack.ActiveFromSec,
                EndSec = stack.EndSec,
                IsMandatory = true
            });
        }

        private static bool TryResolveAlivePos(in EncounterWorldView world, ulong entityId, out Vector2 posXZ)
        {
            if (entityId == world.Player.EntityId)
            {
                if (world.Player.IsDead)
                {
                    posXZ = default;
                    return false;
                }
                posXZ = world.Player.PosXZ;
                return true;
            }
            if (world.TryFindActor(entityId, out var actor) && !actor.IsDead)
            {
                posXZ = actor.PosXZ;
                return true;
            }
            posXZ = default;
            return false;
        }

        private void Upsert(ulong targetId, bool isStack, float nowSec, float remainingSec)
        {
            var endSec = nowSec + remainingSec;
            var activeFrom = MathF.Max(nowSec, endSec - CountdownWindowSec - CountdownLeadSec);
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].TargetId == targetId && _entries[i].IsStack == isStack)
                {
                    _entries[i].ActiveFromSec = activeFrom;
                    _entries[i].EndSec = endSec;
                    return;
                }
            }
            if (_count >= MaxEntries)
                return;
            _entries[_count++] = new Entry
            {
                TargetId = targetId,
                IsStack = isStack,
                ActiveFromSec = activeFrom,
                EndSec = endSec
            };
        }

        private void ClearResolved(bool isStack, ulong targetEntityId, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].IsStack != isStack || nowSec < _entries[i].ActiveFromSec)
                    continue;
                if (targetEntityId != 0UL && _entries[i].TargetId == targetEntityId && _entries[i].EndSec <= nowSec + 2.0f)
                    RemoveAt(i);
                else if (_entries[i].EndSec <= nowSec + 1.0f)
                    RemoveAt(i);
            }
        }

        private void RemoveByTarget(ulong targetId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_entries[i].TargetId == targetId)
                    RemoveAt(i);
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
}
