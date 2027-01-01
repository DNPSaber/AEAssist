using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P11nthemis;

/// <summary>
/// Encounter script for Anabaseios: The Eleventh Circle Normal (p11nthemis, CFC 940, Territory 1151).
/// Covers Dike double tankbuster (33252/33253 + headmarker 218), Blinding Light spread (33249 + 466),
/// Styx 4-hit party stack (33243/33244 + 305), Upheld Ruling dark shared tankbuster (33210 + 463 + tether 192)
/// and light party stack (33209 + 318 + tether 193), Light and Dark / Sigils of Discord opposite-puddle
/// safe zones (33219/33220/33221/33222/34704/34705 + statuses 3553/3554/3555/3556), Dark Perimeter / Lightburst
/// exact donut/circle timings (33213/33214/34547/34548), Dismissal Ruling knockbacks (33274/33275),
/// and raidwide hints (33223/33250).
/// Clean standard-Omen rect/circle AoEs (33205-33208, 33239-33242, 34598) remain with AutoHazardSensor.
/// </summary>
public sealed class P11nthemisEncounterScript : EcsEncounterModule
{
    public const string Key = "p11nthemis";
    public const uint MapTerritoryId = 1151u;

    public static readonly Vector2 ArenaCenterXZ = new(100f, 100f);
    public const float ArenaRadius = 20f;

    internal const uint OidBoss = 0x3EECu; // 16108 Themis (Normal)

    // Verified from FFLogs 8HBt2gqrGfzFwnJM#1 + 4PYWxXTz7maGFc8n#2 + Lumina CN.
    internal const uint AidDivisiveShellA = 33203u;
    internal const uint AidDivisiveShellB = 33204u;
    internal const uint AidUpheldLight = 33209u;
    internal const uint AidUpheldDark = 33210u;
    internal const uint AidLightburst = 33213u;
    internal const uint AidDarkPerimeter = 33214u;
    internal const uint AidLightAndDark = 33219u;
    internal const uint AidArcaneRevelation = 33220u;
    internal const uint AidUnfavorableRulingA = 33221u;
    internal const uint AidUnfavorableRulingB = 33222u;
    internal const uint AidEmissarysWill = 33223u;
    internal const uint AidDissonance = 33236u;
    internal const uint AidDivisiveLateShellA = 33237u;
    internal const uint AidDivisiveLateShellB = 33238u;
    internal const uint AidStyxCast = 33243u;
    internal const uint AidStyxHit = 33244u;
    internal const uint AidBlindingLightShell = 33248u;
    internal const uint AidBlindingLight = 33249u;
    internal const uint AidEunomia = 33250u;
    internal const uint AidDikeShell = 33251u;
    internal const uint AidDikeA = 33252u;
    internal const uint AidDikeB = 33253u;
    internal const uint AidDismissalShellA = 33272u;
    internal const uint AidDismissalShellB = 33273u;
    internal const uint AidDismissalKbA = 33274u;
    internal const uint AidDismissalKbB = 33275u;
    internal const uint AidLightburstDelayed = 34547u;
    internal const uint AidDarkPerimeterDelayed = 34548u;
    internal const uint AidEruptionShell = 34597u;
    internal const uint AidUnfavorableRulingC = 34704u;
    internal const uint AidUnfavorableRulingD = 34705u;
    internal const uint AidUpheldLightShell = 34766u;
    internal const uint AidUpheldDarkShell = 34767u;

    internal const uint IconDike = 218u;         // 0x00DA double tankbuster on 33252/33253
    internal const uint IconStyx = 305u;         // 0x0131 4-hit party stack on 33243/33244
    internal const uint IconUpheldLight = 318u;  // 0x013E light party stack on 33209
    internal const uint IconUpheldDark = 463u;   // 0x01CF dark shared tankbuster AoE on 33210
    internal const uint IconBlindingLight = 466u; // 0x01D2 8p spread on 33249

    internal const uint TetherUpheldDark = 192u;  // 0x00C0 Boss->MT tether for 33210
    internal const uint TetherUpheldLight = 193u; // 0x00C1 Boss->Ally tether for 33209

    internal const uint SidLightBalanced = 3553u;
    internal const uint SidDarkBalanced = 3554u;
    internal const uint SidLightDiscord = 3555u;
    internal const uint SidDarkDiscord = 3556u;

    internal static readonly Vector2 WestDarkPuddleXZ = new(88f, 100f);
    internal static readonly Vector2 EastLightPuddleXZ = new(112f, 100f);
    internal const float PuddleRadiusYalms = 8.0f;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P11nthemisEncounterScript()
        : base(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadius))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(ArenaBoundsSpec.Circle(ArenaCenterXZ, ArenaRadius));
        b.Oid(OidBoss, 10, isBoss: true);

        // No-Omen ER=50 raidwides.
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEunomia, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidEmissarysWill, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit SimpleAoeComponent so durations match Lumina casts and Dark Perimeter uses exact 7y inner radius (m0830_donut50_7_dark_01k1).
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidLightburst, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 5.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidDarkPerimeter, HazardShape.Donut, 50f, 7f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 6.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidLightburstDelayed, HazardShape.Circle, 13f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 9.5f));
        ActivatePersistentComponent(new SimpleAoeComponent(this, AidDarkPerimeterDelayed, HazardShape.Donut, 50f, 7f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 9.5f));

        ActivatePersistentComponent(new SpreadFromCastComponent(this, AidBlindingLight, 6f, suppressHeadmarkerId: IconBlindingLight, defaultDurationSec: 5.2f));
        ActivatePersistentComponent(new StackWithIconComponent(this, IconStyx, AidStyxHit, 6f, durationSec: 10.0f, repeatCount: 4));
        ActivatePersistentComponent(new KnockbackComponent(this, AidDismissalKbA, 11f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
        ActivatePersistentComponent(new KnockbackComponent(this, AidDismissalKbB, 11f, isRadial: true, ignoreImmunity: false, isDrawIn: false));

        ActivatePersistentComponent(new DikeTankbusterComponent(this));
        ActivatePersistentComponent(new UpheldRulingComponent(this));
        ActivatePersistentComponent(new LightAndDarkPuddleComponent(this));
        ActivatePersistentComponent(new RulingShellOwnershipComponent(this));
    }

    /// <summary>
    /// Tracks double tankbuster Dike (headmarker 218 resolving as 33252 and 33253 on both tanks).
    /// Claims marker 218 so AutoHazardSensor does not emit fake 5y dodge circles on tanks.
    /// </summary>
    private sealed class DikeTankbusterComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const int MaxEntries = 2;
        private const float DefaultDurationSec = 5.4f;

        private struct Entry
        {
            public bool Active;
            public uint ActionId;
            public ulong SourceId;
            public ulong TargetId;
            public float EndSec;
        }

        private readonly Entry[] _entries = new Entry[MaxEntries];

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            Array.Clear(_entries, 0, MaxEntries);
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDikeShell);
            sink.RegisterOwnedActionId(AidDikeA);
            sink.RegisterOwnedActionId(AidDikeB);
            sink.RegisterOwnedHeadmarkerId(IconDike);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconDike || targetEntityId == 0UL)
                return;

            var idx = FindOrAllocate(targetEntityId);
            if (idx < 0)
                return;

            _entries[idx].Active = true;
            _entries[idx].TargetId = targetEntityId;
            _entries[idx].SourceId = actor.EntityId == targetEntityId || !actor.IsHostile ? 0UL : actor.EntityId;
            _entries[idx].EndSec = nowSec + DefaultDurationSec;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidDikeA && cast.ActionId != AidDikeB)
                return;

            var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            var idx = FindOrAllocate(targetId);
            if (idx < 0)
                return;

            _entries[idx].Active = true;
            _entries[idx].ActionId = cast.ActionId;
            _entries[idx].SourceId = caster.EntityId;
            _entries[idx].TargetId = targetId;
            _entries[idx].EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + DefaultDurationSec;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => ClearByAction(cast.ActionId);
        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => ClearByAction(cast.ActionId);
        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) => ClearByAction(cast.ActionId);

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                    continue;
                if (world.NowSec > _entries[i].EndSec + 0.15f)
                {
                    _entries[i] = default;
                    continue;
                }
                if (_entries[i].SourceId == 0UL && world.HasPrimaryBoss && world.PrimaryBoss.IsAlive)
                    _entries[i].SourceId = world.PrimaryBoss.EntityId;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < MaxEntries; i++)
            {
                ref readonly var e = ref _entries[i];
                if (!e.Active)
                    continue;

                var mask = e.TargetId != 0UL && world.TryFindPartySlot(e.TargetId, out var slot)
                    ? PartyBitMask.FromSlot(slot)
                    : PartyBitMask.Empty;

                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = e.SourceId,
                    TargetEntityId = e.TargetId,
                    TargetPartyMask = mask,
                    ActionOrStatusId = e.ActionId != 0u ? e.ActionId : AidDikeB,
                    TriggerAtSec = e.EndSec,
                    Severity = 4,
                    HintCode = "dike_tankbuster"
                });
            }
        }

        private int FindOrAllocate(ulong targetId)
        {
            if (targetId != 0UL)
            {
                for (var i = 0; i < MaxEntries; i++)
                {
                    if (_entries[i].Active && _entries[i].TargetId == targetId)
                        return i;
                }
            }
            for (var i = 0; i < MaxEntries; i++)
            {
                if (!_entries[i].Active)
                    return i;
            }
            return -1;
        }

        private void ClearByAction(uint actionId)
        {
            if (actionId != AidDikeA && actionId != AidDikeB)
                return;

            for (var i = 0; i < MaxEntries; i++)
            {
                if (_entries[i].Active && _entries[i].ActionId == actionId)
                    _entries[i] = default;
            }
        }
    }

    /// <summary>
    /// Tracks Upheld Ruling Dark (Icon 463 + Tether 192 -> 33210, 13y shared tankbuster AoE)
    /// and Upheld Ruling Light (Icon 318 + Tether 193 -> 33209, 6y party stack).
    /// Clears on EventCast regardless of helper vs boss caster identity.
    /// </summary>
    private sealed class UpheldRulingComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const float DarkRadiusYalms = 13f;
        private const float LightRadiusYalms = 6f;
        private const float DarkDurationSec = 6.6f;
        private const float LightDurationSec = 6.5f;
        private const float SnapshotWindowSec = 0.35f;

        private bool _darkActive;
        private ulong _darkTargetId;
        private float _darkStartSec;
        private float _darkEndSec;

        private bool _lightActive;
        private ulong _lightTargetId;
        private float _lightStartSec;
        private float _lightEndSec;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _darkActive = false;
            _darkTargetId = 0UL;
            _darkStartSec = 0f;
            _darkEndSec = 0f;
            _lightActive = false;
            _lightTargetId = 0UL;
            _lightStartSec = 0f;
            _lightEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidUpheldDarkShell);
            sink.RegisterOwnedActionId(AidUpheldDark);
            sink.RegisterOwnedActionId(AidUpheldLightShell);
            sink.RegisterOwnedActionId(AidUpheldLight);
            sink.RegisterOwnedHeadmarkerId(IconUpheldDark);
            sink.RegisterOwnedHeadmarkerId(IconUpheldLight);
            sink.RegisterOwnedTetherId(TetherUpheldDark);
            sink.RegisterOwnedTetherId(TetherUpheldLight);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (targetEntityId == 0UL)
                return;

            if (iconId == IconUpheldDark)
                ActivateDark(targetEntityId, nowSec);
            else if (iconId == IconUpheldLight)
                ActivateLight(targetEntityId, nowSec);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TargetEntityId == 0UL)
                return;

            if (tether.TetherId == TetherUpheldDark)
                ActivateDark(tether.TargetEntityId, nowSec);
            else if (tether.TetherId == TetherUpheldLight)
                ActivateLight(tether.TargetEntityId, nowSec);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidUpheldDark)
                _darkActive = false;
            else if (cast.ActionId == AidUpheldLight)
                _lightActive = false;
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            if (_darkActive && actor.EntityId == _darkTargetId)
                _darkActive = false;
            if (_lightActive && actor.EntityId == _lightTargetId)
                _lightActive = false;
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (_darkActive && actor.EntityId == _darkTargetId)
                _darkActive = false;
            if (_lightActive && actor.EntityId == _lightTargetId)
                _lightActive = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_darkActive && world.NowSec > _darkEndSec + 0.15f)
                _darkActive = false;
            if (_lightActive && world.NowSec > _lightEndSec + 0.15f)
                _lightActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_darkActive && _darkTargetId != 0UL && world.TryFindActor(_darkTargetId, out var darkTarget) && !darkTarget.IsDead)
            {
                var mask = world.TryFindPartySlot(_darkTargetId, out var slot) ? PartyBitMask.FromSlot(slot) : PartyBitMask.Empty;
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = world.HasPrimaryBoss ? world.PrimaryBoss.EntityId : 0UL,
                    TargetEntityId = _darkTargetId,
                    TargetPartyMask = mask,
                    ActionOrStatusId = AidUpheldDark,
                    TriggerAtSec = _darkEndSec,
                    Severity = 5,
                    HintCode = "upheld_ruling_dark_tb"
                });

                if (world.Player.Role == JobRole.Tank)
                {
                    if (world.Player.EntityId != _darkTargetId)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = darkTarget.PosXZ,
                            RadiusYalms = MathF.Max(1f, DarkRadiusYalms * 0.8f),
                            TargetEntityId = _darkTargetId,
                            TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                            Weight = 6f,
                            StartSec = _darkStartSec,
                            EndSec = _darkEndSec,
                            IsMandatory = true
                        });
                    }
                }
                else
                {
                    var startSec = MathF.Max(world.NowSec, _darkEndSec - SnapshotWindowSec);
                    sink.SubmitHazard(HazardSpec.Circle(
                        darkTarget.PosXZ,
                        DarkRadiusYalms,
                        startSec,
                        _darkEndSec,
                        HazardCertainty.DeterministicStatic,
                        _darkTargetId,
                        AidUpheldDark,
                        dangerWeight: 4f,
                        actionId: AidUpheldDark));
                }
            }

            if (_lightActive && _lightTargetId != 0UL && world.TryFindActor(_lightTargetId, out var lightTarget) && !lightTarget.IsDead)
            {
                if (world.Player.EntityId != _lightTargetId)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = lightTarget.PosXZ,
                        RadiusYalms = MathF.Max(1f, LightRadiusYalms * 0.8f),
                        TargetEntityId = _lightTargetId,
                        TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                        Weight = 5f,
                        StartSec = _lightStartSec,
                        EndSec = _lightEndSec,
                        IsMandatory = false,
                        IsPartyStack = true
                    });
                }
            }
        }

        private void ActivateDark(ulong targetId, float nowSec)
        {
            if (!_darkActive || _darkTargetId != targetId)
            {
                _darkActive = true;
                _darkTargetId = targetId;
                _darkStartSec = nowSec;
                _darkEndSec = nowSec + DarkDurationSec;
            }
        }

        private void ActivateLight(ulong targetId, float nowSec)
        {
            if (!_lightActive || _lightTargetId != targetId)
            {
                _lightActive = true;
                _lightTargetId = targetId;
                _lightStartSec = nowSec;
                _lightEndSec = nowSec + LightDurationSec;
            }
        }
    }

    /// <summary>
    /// Tracks Light and Dark / Sigils of Discord (statuses 3553/3555 Light, 3554/3556 Dark).
    /// Light players must stand in the west dark puddle (88, 100, r=8); Dark players must stand in the east light puddle (112, 100, r=8).
    /// Uses an inverted continuous-avoidance circle so the solver intersects cleanly with Donuts and Knockback pre-images without false Unavoidable/sprint.
    /// </summary>
    private sealed class LightAndDarkPuddleComponent(EncounterModule module) : EncounterComponent(module)
    {
        private const byte BitLightBalanced = 0x01;
        private const byte BitLightDiscord = 0x02;
        private const byte BitDarkBalanced = 0x04;
        private const byte BitDarkDiscord = 0x08;
        private const byte LightMask = BitLightBalanced | BitLightDiscord;
        private const byte DarkMask = BitDarkBalanced | BitDarkDiscord;

        private const uint HazardIdWestDarkPuddle = 0x5011_0001u;
        private const uint HazardIdEastLightPuddle = 0x5011_0002u;
        private const uint MapEffectCloseState = 0x00080004u;

        private byte _localStatusMask;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _localStatusMask = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLightAndDark);
            sink.RegisterOwnedActionId(AidArcaneRevelation);
            sink.RegisterOwnedActionId(AidUnfavorableRulingA);
            sink.RegisterOwnedActionId(AidUnfavorableRulingB);
            sink.RegisterOwnedActionId(AidUnfavorableRulingC);
            sink.RegisterOwnedActionId(AidUnfavorableRulingD);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsLocalPlayer)
                return;

            var bit = StatusBit(status.StatusId);
            if (bit != 0)
                _localStatusMask |= bit;
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsLocalPlayer)
                return;

            var bit = StatusBit(status.StatusId);
            if (bit != 0)
                _localStatusMask &= (byte)~bit;
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index is 1 or 2 && mapEffect.State == MapEffectCloseState)
                _localStatusMask = 0;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidEmissarysWill)
                _localStatusMask = 0;
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            if (actor.IsLocalPlayer)
                _localStatusMask = 0;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (world.Player.IsDead)
            {
                _localStatusMask = 0;
                return;
            }

            var selfId = world.Player.EntityId;
            byte liveMask = 0;
            if (world.HasStatus(selfId, SidLightBalanced)) liveMask |= BitLightBalanced;
            if (world.HasStatus(selfId, SidLightDiscord)) liveMask |= BitLightDiscord;
            if (world.HasStatus(selfId, SidDarkBalanced)) liveMask |= BitDarkBalanced;
            if (world.HasStatus(selfId, SidDarkDiscord)) liveMask |= BitDarkDiscord;
            if (liveMask != 0)
                _localStatusMask = liveMask;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (world.Player.IsDead || _localStatusMask == 0)
                return;

            var isLight = (_localStatusMask & LightMask) != 0;
            var isDark = (_localStatusMask & DarkMask) != 0;
            if (isLight == isDark)
                return;

            var center = isLight ? WestDarkPuddleXZ : EastLightPuddleXZ;
            var actionId = isLight ? AidUnfavorableRulingA : AidUnfavorableRulingB;
            var hazardId = isLight ? HazardIdWestDarkPuddle : HazardIdEastLightPuddle;
            var sourceId = world.HasPrimaryBoss ? world.PrimaryBoss.EntityId : 0UL;

            var spec = HazardSpec.Circle(
                center,
                PuddleRadiusYalms,
                world.NowSec,
                world.NowSec + 3600f,
                HazardCertainty.DeterministicStatic,
                sourceId,
                hazardId,
                dangerWeight: 5.0f,
                actionId: actionId) with
            {
                IsInvertedSafeZone = true,
                IsContinuousAvoidance = true
            };
            sink.SubmitHazard(spec);
        }

        private static byte StatusBit(uint statusId) => statusId switch
        {
            SidLightBalanced => BitLightBalanced,
            SidLightDiscord => BitLightDiscord,
            SidDarkBalanced => BitDarkBalanced,
            SidDarkDiscord => BitDarkDiscord,
            _ => 0
        };
    }

    /// <summary>
    /// Claims FFLogs-verified non-geometric boss shell casts so ownership accounting is complete.
    /// </summary>
    private sealed class RulingShellOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset() { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidDivisiveShellA);
            sink.RegisterOwnedActionId(AidDivisiveShellB);
            sink.RegisterOwnedActionId(AidDissonance);
            sink.RegisterOwnedActionId(AidDivisiveLateShellA);
            sink.RegisterOwnedActionId(AidDivisiveLateShellB);
            sink.RegisterOwnedActionId(AidStyxCast);
            sink.RegisterOwnedActionId(AidBlindingLightShell);
            sink.RegisterOwnedActionId(AidDismissalShellA);
            sink.RegisterOwnedActionId(AidDismissalShellB);
            sink.RegisterOwnedActionId(AidEruptionShell);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink) { }
    }
}
