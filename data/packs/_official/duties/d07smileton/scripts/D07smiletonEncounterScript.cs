using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D07smileton;

/// <summary>
/// Encounter script for Smileton (d07smileton, Territory 976, CFC 794).
/// Covers Boss 1 (Face) curse-alternating line beams, tankbuster marker 218, knockback 27742,
/// Boss 2 (Frameworker) leap clones, multi-cone onslaught, tankbuster 26436, tether 23 ownership,
/// and Boss 3 (The Big Cheese) bomb cast grace, violent discharge raidwide, electric arc 8y/HM62 stack,
/// leveling missile HM139 spread, piercing missile HM218 tankbuster, and excavation bomb mine 27698.
/// </summary>
public sealed class D07smiletonEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d07smileton";
    public const uint MapTerritoryId = 976u;

    // Boss & NPC DataIds (verified against FFLogs YyCPATHMNW4frqdK#1 & agh2QMYrWxtT9B6J#1).
    public const uint OidFace = 0x34CFu;
    public const uint OidLittleFace = 0x34D0u;
    public const uint OidFrameworker = 0x34D1u;
    public const uint OidAssistMachine = 0x34D2u;
    public const uint OidPrintedWorker = 0x34E9u;
    public const uint OidBigCheese = 0x34D3u;
    public const uint OidBomb = 0x3585u;
    public const uint OidExcavationBomb = 0x38CFu;

    // ActionIds (verified against Lumina dump-actions & FFLogs).
    public const uint AidLinesOfFire = 26421u;
    public const uint AidFrownyFace = 26422u;
    public const uint AidSmileyFace = 26423u;
    public const uint AidMixedFeel = 26424u;
    public const uint AidUpsideDown = 26425u;
    public const uint AidUpsideDownSeq1 = 26426u;
    public const uint AidUpsideDownSeq2 = 26427u;
    public const uint AidUpsideDownSeq3 = 26428u;
    public const uint AidUpsideDownSeq4 = 26429u;
    public const uint AidOffMyLawnCast = 26430u;
    public const uint AidTemperTemper = 26432u;
    public const uint AidHeartOnFireIV = 26434u;
    public const uint AidTempersFlare = 26435u;
    public const uint AidOffMyLawnKnockback = 27742u;

    public const uint AidSteelBeam = 26436u;
    public const uint AidCircularSaw = 26437u;
    public const uint AidLeapForwardBoss = 26438u;
    public const uint AidLeapForwardClone = 26439u;
    public const uint AidOmnidimensionalVisual = 26440u;
    public const uint AidOmnidimensionalCone = 26441u;
    public const uint AidPrintWorkersHelper = 26443u;
    public const uint AidPrintWorkersBoss = 28092u;

    public const uint AidIronKiss = 26445u;
    public const uint AidExplosivesDistribution = 26446u;
    public const uint AidRightDisassembler = 26447u;
    public const uint AidLeftDisassembler = 26448u;
    public const uint AidPiercingMissile = 26449u;
    public const uint AidViolentDischarge = 26450u;
    public const uint AidElectricArc = 26451u;
    public const uint AidLevelingMissileCast = 26452u;
    public const uint AidLevelingMissileSpread = 26453u;
    public const uint AidDispenseExplosives = 27696u;
    public const uint AidExplosivePower = 27697u;
    public const uint AidExcavated = 27698u;
    public const uint AidMineArm = 27700u;

    // StatusIds (verified against Lumina dump-statuses & FFLogs).
    public const uint SidSmileyFace = 2763u;
    public const uint SidFrownyFace = 2764u;

    // HeadmarkerIds (verified against FFLogs).
    public const uint IconElectricArc = 62u;
    public const uint IconOffMyLawnArrow = 96u;
    public const uint IconCheckPass = 136u;
    public const uint IconDownForCount = 137u;
    public const uint IconLevelingMissile = 139u;
    public const uint IconTankBuster = 218u;

    // TetherIds (verified against FFLogs).
    public const uint TetherPrintWorkers = 23u;
    public const uint TetherLinesOfFire = 169u;

    private const float SnapshotWindowSec = 0.35f;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D07smiletonEncounterScript()
    {
        RegisterBoss(new D071FaceModule(), [OidFace]);
        RegisterBoss(new D072FrameworkerModule(), [OidFrameworker]);
        RegisterBoss(new D073BigCheeseModule(), [OidBigCheese]);
    }

    private sealed class D071FaceModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D071FaceModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-45f, -20f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Dungeon/D07Smileton/D071Face.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-45f, -20f), 20f, 20f));
            b.Oid(OidFace, 10, isBoss: true);
            b.CombatHint(CombatHintKind.TankBuster, actionId: AidHeartOnFireIV, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidTempersFlare, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new FaceCurseLinesComponent(this));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, AidTemperTemper, 5f));
            ActivatePersistentComponent(new KnockbackComponent(this, AidOffMyLawnKnockback, 8f, isRadial: false, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: AidHeartOnFireIV, iconId: IconTankBuster, tetherId: 0u, isTankBuster: true));
        }
    }

    /// <summary>
    /// Tracks Boss 1 (Face) alternating Smiley (26423 -> Sid 2763) and Frowny (26422 -> Sid 2764)
    /// line beams and the narrow center high-damage line (26424). Avoids re-taking the same curse
    /// debuff while allowing the opposite curse beam to remain walkable.
    /// </summary>
    private sealed class FaceCurseLinesComponent : EncounterComponent
    {
        private const int MaxActiveLines = 16;
        private const float StaleGraceSec = 0.35f;

        private struct LineCast
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float LengthYalms;
            public float HalfWidthYalms;
            public float EndSec;
        }

        private readonly LineCast[] _casts = new LineCast[MaxActiveLines];
        private int _count;

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FaceCurseLinesComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void Reset()
        {
            Array.Clear(_casts, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidLinesOfFire);
            sink.RegisterOwnedActionId(AidFrownyFace);
            sink.RegisterOwnedActionId(AidSmileyFace);
            sink.RegisterOwnedActionId(AidMixedFeel);
            sink.RegisterOwnedActionId(AidUpsideDown);
            sink.RegisterOwnedActionId(AidUpsideDownSeq1);
            sink.RegisterOwnedActionId(AidUpsideDownSeq2);
            sink.RegisterOwnedActionId(AidUpsideDownSeq3);
            sink.RegisterOwnedActionId(AidUpsideDownSeq4);
            sink.RegisterOwnedActionId(AidOffMyLawnCast);
            sink.RegisterOwnedHeadmarkerId(IconCheckPass);
            sink.RegisterOwnedHeadmarkerId(IconOffMyLawnArrow);
            sink.RegisterOwnedHeadmarkerId(IconDownForCount);
            sink.RegisterOwnedTetherId(TetherLinesOfFire);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            float lengthYalms;
            float halfWidthYalms;
            switch (cast.ActionId)
            {
                case AidFrownyFace:
                case AidSmileyFace:
                    // Lumina: CastType=12, EffectRange=45, XAxisModifier=6 -> halfWidth 3.0y, Omen=0.
                    lengthYalms = 45f;
                    halfWidthYalms = 3f;
                    break;
                case AidMixedFeel:
                    // Lumina: CastType=12, EffectRange=60, XAxisModifier=2 -> halfWidth 1.0y, Omen=182.
                    lengthYalms = 60f;
                    halfWidthYalms = 1f;
                    break;
                default:
                    return;
            }

            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.7f;

            for (var i = 0; i < _count; i++)
            {
                if (_casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                {
                    _casts[i].OriginXZ = origin;
                    _casts[i].FacingRad = cast.RotationRad;
                    _casts[i].LengthYalms = lengthYalms;
                    _casts[i].HalfWidthYalms = halfWidthYalms;
                    _casts[i].EndSec = endSec;
                    return;
                }
            }

            if (_count >= MaxActiveLines)
                return;

            _casts[_count++] = new LineCast
            {
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                OriginXZ = origin,
                FacingRad = cast.RotationRad,
                LengthYalms = lengthYalms,
                HalfWidthYalms = halfWidthYalms,
                EndSec = endSec
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            RemoveByCasterAndAction(caster.EntityId, cast.ActionId);

        public override void OnCastCancelled(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            RemoveByCasterAndAction(caster.EntityId, cast.ActionId);

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec) =>
            RemoveByCasterAndAction(caster.EntityId, cast.ActionId);

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == actor.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _casts[i].EndSec + StaleGraceSec)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var hasSmiley = false;
            var hasFrowny = false;
            var localId = world.Player.EntityId;
            for (var i = 0; i < world.Statuses.Length; i++)
            {
                var st = world.Statuses[i];
                if (st.TargetEntityId != localId)
                    continue;
                if (st.StatusId == SidSmileyFace)
                    hasSmiley = true;
                else if (st.StatusId == SidFrownyFace)
                    hasFrowny = true;
            }

            for (var i = 0; i < _count; i++)
            {
                var c = _casts[i];
                float weight;
                if (c.ActionId == AidMixedFeel)
                {
                    weight = 10f;
                }
                else if (c.ActionId == AidFrownyFace)
                {
                    if (hasFrowny)
                        weight = 8f;
                    else if (hasSmiley)
                        continue; // Opposite curse safely alternates away Smiley Face.
                    else
                        weight = 1.5f;
                }
                else
                {
                    if (hasSmiley)
                        weight = 8f;
                    else if (hasFrowny)
                        continue; // Opposite curse safely alternates away Frowny Face.
                    else
                        weight = 1.5f;
                }

                var startSec = MathF.Max(world.NowSec, c.EndSec - SnapshotWindowSec);
                var hazardId = 0x0763_0000u + (uint)i;
                sink.SubmitHazard(HazardSpec.Rect(
                    originXZ: c.OriginXZ,
                    facingRad: c.FacingRad,
                    lengthYalms: c.LengthYalms,
                    halfWidthYalms: c.HalfWidthYalms,
                    startSec: startSec,
                    endSec: c.EndSec,
                    ownerEntityId: c.CasterId,
                    id: hazardId,
                    dangerWeight: weight,
                    actionId: c.ActionId));
            }
        }

        private void RemoveByCasterAndAction(ulong casterId, uint actionId)
        {
            if (actionId != AidFrownyFace && actionId != AidSmileyFace && actionId != AidMixedFeel)
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == casterId && _casts[i].ActionId == actionId)
                    RemoveAt(i);
            }
        }

        private void RemoveAt(int idx)
        {
            var last = _count - 1;
            if (idx < last)
                _casts[idx] = _casts[last];
            _casts[last] = default;
            _count = last;
        }
    }

    private sealed class D072FrameworkerModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D072FrameworkerModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(64f, -112f), 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Dungeon/D07Smileton/D072Frameworker.cs
            b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(64f, -112f), 20f));
            b.Oid(OidFrameworker, 10, isBoss: true);
            b.SimpleAoe(AidOmnidimensionalCone, HazardShape.Cone, 40f, 0.393f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(AidLeapForwardClone, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(AidLeapForwardBoss, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidCircularSaw, statusId: 0u, severity: 3, hintCode: "raidwide");
            b.CombatHint(CombatHintKind.TankBuster, actionId: AidSteelBeam, statusId: 0u, severity: 4, hintCode: "tankbuster");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new FrameworkerOwnershipComponent(this));
        }
    }

    /// <summary>Registers Boss 2 visual/spawn ActionIds and Print Workers NPC-to-Boss tether 23.</summary>
    private sealed class FrameworkerOwnershipComponent : EncounterComponent
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public FrameworkerOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidOmnidimensionalVisual);
            sink.RegisterOwnedActionId(AidPrintWorkersBoss);
            sink.RegisterOwnedActionId(AidPrintWorkersHelper);
            sink.RegisterOwnedTetherId(TetherPrintWorkers);
        }
    }

    private sealed class D073BigCheeseModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public D073BigCheeseModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(-22f, -44f), 14.5f, 10f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Dungeon/D07Smileton/D073BigCheese.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(-22f, -44f), 14.5f, 10f, 0f));
            b.Oid(OidBigCheese, 10, isBoss: true);
            b.SimpleAoe(AidRightDisassembler, HazardShape.Rect, 30f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(AidLeftDisassembler, HazardShape.Rect, 30f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.CombatHint(CombatHintKind.TankBuster, actionId: AidPiercingMissile, statusId: 0u, severity: 4, hintCode: "tankbuster");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidViolentDischarge, statusId: 0u, severity: 3, hintCode: "raidwide");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Iron Kiss (26445) is a 1.2s short cast; add +0.35s default grace duration.
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidIronKiss,
                HazardShape.Circle,
                16f,
                originSource: AoeOriginSource.CastLocation,
                defaultDurationSec: 1.55f));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: OidExcavationBomb, dropActionId: AidExcavated));
            // Electric Arc (26451) Lumina EffectRange is 8y (was 6y) with headmarker 62 (0x003E).
            ActivatePersistentComponent(new StackWithCastComponent(
                this,
                AidElectricArc,
                8f,
                isDonutStack: false,
                donutInnerRadiusYalms: 0f,
                suppressHeadmarkerId: IconElectricArc));
            ActivatePersistentComponent(new SpreadFromCastComponent(
                this,
                AidLevelingMissileSpread,
                6f,
                suppressHeadmarkerId: IconLevelingMissile));
            ActivatePersistentComponent(new SpreadFromIconComponent(
                this,
                IconLevelingMissile,
                6f,
                durationSec: 5f,
                clearActionId: AidLevelingMissileSpread));
            ActivatePersistentComponent(new BaitAwayComponent(
                this,
                HazardShape.Circle,
                5f,
                0f,
                actionId: AidPiercingMissile,
                iconId: IconTankBuster,
                tetherId: 0u,
                isTankBuster: true));
            ActivatePersistentComponent(new BigCheeseOwnershipComponent(this));
        }
    }

    /// <summary>Registers Boss 3 orchestration/visual ActionIds verified from FFLogs and Lumina.</summary>
    private sealed class BigCheeseOwnershipComponent : EncounterComponent
    {
        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public BigCheeseOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidExplosivesDistribution);
            sink.RegisterOwnedActionId(AidLevelingMissileCast);
            sink.RegisterOwnedActionId(AidDispenseExplosives);
            sink.RegisterOwnedActionId(AidExplosivePower);
            sink.RegisterOwnedActionId(AidMineArm);
        }
    }
}
