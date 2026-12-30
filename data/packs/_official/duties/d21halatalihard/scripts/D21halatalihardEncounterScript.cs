using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D21halatalihard;

/// <summary>
/// Encounter script for 'd21halatalihard' (Halatali Hard, Territory 360, CFC 21).
/// Strictly isolated from 7.1 reworked normal Halatali (d_w1d2_1245, T1245/C7).
/// </summary>
public sealed class D21halatalihardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d21halatalihard";
    public const uint MapTerritoryId = 360u;

    // Boss & mechanic DataIds (BMR D21HalataliHard).
    public const uint OidPyracmon = 0xAC5u;
    public const uint OidMammetAdmirer = 0xAC8u;
    public const uint OidCatoblepas = 0xAC9u;
    public const uint OidMumuepo = 0xAA4u;
    public const uint OidNarasimha = 0xACCu;

    // Boss 1 (Pyracmon) IDs.
    public const uint AidMicrowall = 2074u;
    public const uint AidThousandTonzeSwing = 2075u;
    public const uint AidPredatorialInstinct = 2076u;
    public const uint AidPiercingGlower = 2077u;
    public const uint AidHundredTonzeSwipe = 2079u;
    public const uint AidHundredTonzeSwing = 2080u;
    public const uint AidEyeOfTheBeholder = 2081u;
    public const uint AidIronBall = 2141u;
    public const uint SidManawall = 169u;

    // Boss 2 (Catoblepas) IDs.
    public const uint AidDemonEye = 2099u;
    public const uint AidBullCharge = 2101u;
    public const uint AidColdStare = 2102u;
    public const uint AidJettaturaVisual = 2103u;
    public const uint AidJettatura = 2104u;
    public const uint AidBestialRoar = 2105u;

    // Boss 3 (Mumuepo the Beholden) IDs.
    public const uint AidStandstill = 2127u;
    public const uint AidThalsFury = 2128u;
    public const uint AidFireball = 2130u;
    public const uint AidHeatBreath = 2131u;
    public const uint AidTailSmash = 2132u;
    public const uint AidDeadlyHold = 2133u;
    public const uint AidWildCharge = 2134u;
    public const uint AidFireII = 2175u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D21halatalihardEncounterScript()
    {
        RegisterBoss(new D211PyracmonModule(), [OidPyracmon]);
        RegisterBoss(new D212CatoblepasModule(), [OidCatoblepas]);
        RegisterBoss(new D213MumuepoTheBeholdenModule(), [OidMumuepo]);
    }

    private sealed class D211PyracmonModule : EncounterModule
    {
        public D211PyracmonModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-68f, -103f), 21f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D21HalataliHard/D211Pyracmon.cs cross-checked with CN Lumina.
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidIronBall, HazardShape.Circle, 2f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 0.7f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidEyeOfTheBeholder, HazardShape.DonutSector, 19f, 8f, 2.356f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 1.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidHundredTonzeSwing, HazardShape.Circle, 12f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidHundredTonzeSwipe, HazardShape.Cone, 10f, 1.047f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidPiercingGlower, HazardShape.Rect, 21f, 3.5f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2.3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidPredatorialInstinct, StatusId = 0u, Severity = 3, HintCode = "raidwide" }
            ]));
            ActivatePersistentComponent(new ThousandTonzeSwingComponent(this));
        }

        /// <summary>
        /// Tracks Thousand Tonze Swing (2075, 16.0s cast, r=24f) and Mammet Admirer Microwall (2074, r=6f)
        /// safe bubble: guides unprotected players into the bubble or outside 24f if no bubble is active.
        /// </summary>
        private sealed class ThousandTonzeSwingComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _swingActive;
            private ulong _swingCasterId;
            private Vector2 _swingPos;
            private float _swingEndSec;

            private bool _bubbleActive;
            private ulong _bubbleCasterId;
            private Vector2 _bubblePos;

            public override void Reset()
            {
                _swingActive = false;
                _swingCasterId = 0UL;
                _swingPos = Vector2.Zero;
                _swingEndSec = 0f;
                _bubbleActive = false;
                _bubbleCasterId = 0UL;
                _bubblePos = Vector2.Zero;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidThousandTonzeSwing);
                sink.RegisterOwnedActionId(AidMicrowall);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidThousandTonzeSwing)
                {
                    _swingActive = true;
                    _swingCasterId = caster.EntityId;
                    _swingPos = caster.PosXZ;
                    _swingEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 16.0f;
                }
                else if (cast.ActionId == AidMicrowall)
                {
                    _bubbleActive = true;
                    _bubbleCasterId = caster.EntityId;
                    _bubblePos = caster.PosXZ;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidThousandTonzeSwing)
                    _swingActive = false;
                else if (cast.ActionId == AidMicrowall && caster.EntityId == _bubbleCasterId)
                    _bubbleActive = false;
            }

            public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidThousandTonzeSwing)
                    _swingActive = false;
                else if (cast.ActionId == AidMicrowall && caster.EntityId == _bubbleCasterId)
                    _bubbleActive = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_swingActive && world.NowSec > _swingEndSec + 0.5f)
                    _swingActive = false;
                if (_swingActive && world.TryFindActor(_swingCasterId, out var swingCaster))
                    _swingPos = swingCaster.PosXZ;
                if (_bubbleActive && world.TryFindActor(_bubbleCasterId, out var bubbleCaster))
                    _bubblePos = bubbleCaster.PosXZ;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_swingActive || world.HasStatus(world.Player.EntityId, SidManawall))
                    return;

                var startSec = MathF.Max(world.NowSec, _swingEndSec - 0.35f);
                if (_bubbleActive)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = _bubblePos,
                        RadiusYalms = 5.5f,
                        DeadbandYalms = 1.0f,
                        Weight = 10f,
                        StartSec = world.NowSec,
                        EndSec = _swingEndSec,
                        IsMandatory = true
                    });
                }
                else
                {
                    sink.SubmitHazard(HazardSpec.Circle(
                        _swingPos,
                        24f,
                        startSec,
                        _swingEndSec,
                        ownerEntityId: _swingCasterId,
                        id: AidThousandTonzeSwing,
                        dangerWeight: 4.0f,
                        actionId: AidThousandTonzeSwing));
                }
            }
        }
    }

    private sealed class D212CatoblepasModule : EncounterModule
    {
        public D212CatoblepasModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(149f, 225f), 24f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D21HalataliHard/D212Catoblepas.cs cross-checked with CN Lumina.
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidJettatura, HazardShape.Circle, 8f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidColdStare, HazardShape.Cone, 44.6f, 1.047f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidBestialRoar, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidDemonEye, StatusId = 0u, Severity = 3, HintCode = "raidwide" }
            ]));
            ActivatePersistentComponent(new CatoblepasVisualOwnershipComponent(this));
        }

        /// <summary>Registers visual/non-cast Catoblepas actions.</summary>
        private sealed class CatoblepasVisualOwnershipComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBullCharge);
                sink.RegisterOwnedActionId(AidJettaturaVisual);
            }
        }
    }

    private sealed class D213MumuepoTheBeholdenModule : EncounterModule
    {
        public D213MumuepoTheBeholdenModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-257f, 15f), 25f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D21HalataliHard/D213MumuepoTheBeholden.cs cross-checked with CN Lumina.
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidFireII, HazardShape.Circle, 5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidTailSmash, HazardShape.Cone, 15f, 1.047f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidHeatBreath, HazardShape.Cone, 63f, 1.047f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 2.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidFireball, HazardShape.Circle, 6f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidThalsFury, HazardShape.Circle, 18f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 12.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidDeadlyHold, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Mitigation, ActionId = AidStandstill, StatusId = 0u, Severity = 3, HintCode = "mitigation" }
            ]));
            ActivatePersistentComponent(new MumuepoVisualOwnershipComponent(this));
        }

        /// <summary>Manually registers Mitigation action Standstill (2127) and Wild Charge (2134).</summary>
        private sealed class MumuepoVisualOwnershipComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidStandstill);
                sink.RegisterOwnedActionId(AidWildCharge);
            }
        }
    }
}
