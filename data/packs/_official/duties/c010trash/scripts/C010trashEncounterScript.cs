using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.C010trash;

/// <summary>
/// Full BossModReborn custom-logic parity for Another Sil'dihn Subterrane (Savage)
/// CFC 879 / duty 'c010trash' (Territory 1076): C010STrash1, C011SSilkie,
/// C010STrash2, C012SGladiator, and C013SShadowcaster.
/// </summary>
public sealed class C010trashEncounterScript : MultiBossEncounterScript
{
    public const string Key = "c010trash";
    public const uint MapTerritoryId = 1076u;

    private const float DegToRad = MathF.PI / 180f;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public C010trashEncounterScript()
    {
        RegisterBoss(new C010STrash1Module(), [0x3ADCu]);
        RegisterBoss(new C011SSilkieModule(), [0x39F5u]);
        RegisterBoss(new C010STrash2Module(), [0x3AE0u]);
        RegisterBoss(new C012SGladiatorModule(), [0x3A10u]);
        RegisterBoss(new C013SShadowcasterModule(), [0x39E1u]);
    }

    // -------------------------------------------------------------------------
    // Module 1: C010STrash1 (SUdumbara, SSapria, SBelladonna, SDryad, SOdqan, SKaluk)
    // Source: Endwalker/Criterion/C01ASS/C010Trash/C010Trash1.cs
    // -------------------------------------------------------------------------

    private sealed class C010STrash1Module : EcsEncounterModule
    {
        // Belladonna (0x3ADE)
        private const uint AidSAtropineSpore = 31096u;
        private const uint AidSFrondAffront = 31097u;
        private const uint AidSDeracinator = 31098u;

        // Dryad (0x3ADA) and Odqan (0x3ADB)
        private const uint AidSArborealStorm = 31087u;
        private const uint AidSAcornBomb = 31088u;
        private const uint AidSGelidGale = 31089u;
        private const uint AidSUproot = 31090u;

        // Kaluk (0x3ADF)
        private const uint AidSRightSweep = 31099u;
        private const uint AidSLeftSweep = 31100u;
        private const uint AidSCreepingIvy = 31101u;

        // Udumbara (0x3ADC) and Sapria (0x3ADD)
        private const uint AidSHoneyedLeft = 31091u;
        private const uint AidSHoneyedRight = 31092u;
        private const uint AidSHoneyedFront = 31093u;
        private const uint AidSBloodyCaress = 31095u;

        public C010STrash1Module()
            : base(BuildArenaBounds())
        {
            RegisterComponents();
        }

        private static ArenaBoundsSpec BuildArenaBounds()
        {
            // Approximate BMR's multi-vertex exterior polygon with its bounding box
            // and both central pillar hole bounding boxes (ArenaBoundsSpec allows 8 convex verts / 16 cutouts).
            Span<ArenaCutout> cutouts = stackalloc ArenaCutout[2];
            cutouts[0] = ArenaCutout.Rect(new Vector2(-298.975f, -85.515f), 5.075f, 6.305f);
            cutouts[1] = ArenaCutout.Rect(new Vector2(-372.88f, -87.46f), 6.37f, 5.56f);
            return ArenaBoundsSpec.CustomMultiDiff(
                new Vector2(-335.24f, -87.275f),
                70.42f,
                27.655f,
                cutouts);
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(BuildArenaBounds());
            b.SimpleAoe(AidSAtropineSpore, HazardShape.Donut, 40f, 10f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(AidSArborealStorm, HazardShape.Circle, 12f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 5f);
            b.SimpleAoe(AidSAcornBomb, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 3f);
            b.SimpleAoe(AidSGelidGale, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 3f);
            b.SimpleAoe(AidSUproot, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 3f);
            b.SimpleAoe(AidSRightSweep, HazardShape.Cone, 30f, 105f * DegToRad, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(AidSLeftSweep, HazardShape.Cone, 30f, 105f * DegToRad, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(AidSCreepingIvy, HazardShape.Cone, 10f, 45f * DegToRad, origin: AoeOriginSource.CastLocation, defaultDurationSec: 3f);
            b.SimpleAoe(AidSHoneyedLeft, HazardShape.Cone, 30f, 90f * DegToRad, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(AidSHoneyedRight, HazardShape.Cone, 30f, 90f * DegToRad, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(AidSHoneyedFront, HazardShape.Cone, 30f, 60f * DegToRad, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(AidSBloodyCaress, HazardShape.Cone, 12f, 60f * DegToRad, origin: AoeOriginSource.CastLocation, defaultDurationSec: 3f);
            b.CombatHint(CombatHintKind.TankBuster, actionId: AidSDeracinator, severity: 4, hintCode: "deracinator");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            // Belladonna
            ActivatePersistentComponent(new Gaze(this, AidSFrondAffront));

            // Dryad / Odqan

            // Kaluk

            // Udumbara / Sapria
        }
    }

    // -------------------------------------------------------------------------
    // Module 2: C011SSilkie (SBoss 0x39F5)
    // Source: Endwalker/Criterion/C01ASS/C011Silkie/*.cs
    // -------------------------------------------------------------------------

    private sealed class C011SSilkieModule : EcsEncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-335f, -155f);

        private const uint OidSBoss = 0x39F5u;
        private const uint OidSSilkenPuff = 0x39F6u;

        private const uint AidSCarpetBeater = 30578u;
        private const uint AidSTotalWash = 30579u;
        private const uint AidSDustBluster = 30607u;
        private const uint AidSFizzlingSuds = 30588u;
        private const uint AidSFizzlingDusterAoe = 30592u;
        private const uint AidSSqueakyCleanAoe3E = 30584u;
        private const uint AidSSqueakyCleanAoe3W = 30585u;
        private const uint AidSlipperySoapTargetSelection = 31227u;
        private const uint AidSSlipperySoap = 30593u;
        private const uint AidSSlipperySoapAoeBlue = 30595u;
        private const uint AidSSlipperySoapAoeGreen = 30596u;
        private const uint AidSSlipperySoapAoeYellow = 30597u;
        private const uint AidSSoapsudStatic = 30702u;
        private const uint AidSChillingDusterBoss = 30598u;
        private const uint AidSBracingDusterBoss = 30599u;
        private const uint AidSFizzlingDusterBoss = 30600u;
        private const uint AidSChillingDusterPuff = 30603u;
        private const uint AidSBracingDusterPuff = 30604u;
        private const uint AidSFizzlingDusterPuff = 30605u;
        private const uint AidSPuffAndTumbleAoe = 30612u;
        private const uint AidSBrimOver = 30609u;
        private const uint AidSRinse = 30610u;
        private const uint AidEnrage = 31200u;

        private const uint SidBracingSudsBoss = 3297u;
        private const uint SidChillingSudsBoss = 3298u;
        private const uint SidFizzlingSudsBoss = 3299u;
        private const uint SidBracingSudsPuff = 3305u;
        private const uint SidChillingSudsPuff = 3306u;
        private const uint SidFizzlingSudsPuff = 3307u;
        private const ushort ModIdArenaShrink = 10;
        private const short ModPrioArenaShrink = 20;

        public C011SSilkieModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 29.5f, 29.5f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenter, 29.5f, 29.5f));
            b.SimpleAoe(AidSFizzlingDusterAoe, HazardShape.Cone, 60f, 22.5f * DegToRad, origin: AoeOriginSource.CastLocation, defaultDurationSec: 5f);
            b.SimpleAoe(AidSFizzlingDusterPuff, HazardShape.Cone, 60f, 22.5f * DegToRad, origin: AoeOriginSource.CastLocation, defaultDurationSec: 5f);
            b.SimpleAoe(AidSSqueakyCleanAoe3E, HazardShape.Cone, 60f, 112.5f * DegToRad, origin: AoeOriginSource.CastLocation, defaultDurationSec: 9.2f);
            b.SimpleAoe(AidSSqueakyCleanAoe3W, HazardShape.Cone, 60f, 112.5f * DegToRad, origin: AoeOriginSource.CastLocation, defaultDurationSec: 9.2f);
            b.SimpleAoe(AidSChillingDusterPuff, HazardShape.Cross, 60f, 5f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 5f);
            b.SimpleAoe(AidSBracingDusterPuff, HazardShape.Donut, 60f, 5f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 5f);
            b.SimpleAoe(AidSPuffAndTumbleAoe, HazardShape.Circle, 4f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 1.6f);
            b.CombatHint(CombatHintKind.TankBuster, actionId: AidSCarpetBeater, severity: 4, hintCode: "carpet_beater");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidSTotalWash, severity: 4, hintCode: "total_wash");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidEnrage, severity: 5, hintCode: "enrage");
        }

        internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearArenaModifierSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SilkieArenaChangeComponent(this));
            ActivatePersistentComponent(new SilkiePuffTrackerAndTethersComponent(this));
            ActivatePersistentComponent(new SilkieSlipperySoapComponent(this));
            ActivatePersistentComponent(new SilkieEasternEwersComponent(this));

            ActivatePersistentComponent(new KnockbackComponent(this, AidSDustBluster, 16f, isRadial: true));
        }

        private static byte ColorForBossStatus(uint sid) => sid switch
        {
            SidBracingSudsBoss => 1,  // Green
            SidChillingSudsBoss => 2, // Blue
            SidFizzlingSudsBoss => 3, // Yellow
            _ => 0
        };

        private static byte ColorForPuffStatus(uint sid) => sid switch
        {
            SidBracingSudsPuff => 1,  // Green
            SidChillingSudsPuff => 2, // Blue
            SidFizzlingSudsPuff => 3, // Yellow
            _ => 0
        };

        private sealed class SilkieArenaChangeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _warningActive;
            private float _warnStartSec;
            private float _warnEndSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _warningActive = false;
                _warnStartSec = 0f;
                _warnEndSec = 0f;
                if (Module is C011SSilkieModule ecs)
                    ecs.ClearArenaModifierSynced(ModIdArenaShrink);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSFizzlingSuds && Module.CurrentBounds.HalfWidthOrRadius > 20f)
                {
                    _warningActive = true;
                    _warnStartSec = nowSec;
                    _warnEndSec = nowSec + 3.8f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x01 && mapEffect.State == 0x00020001u)
                {
                    if (Module is C011SSilkieModule ecs)
                    {
                        var shrunk = ArenaBoundsSpec.Rect(ArenaCenter, 20f, 20f);
                        ecs.SetArenaModifierSynced(ModIdArenaShrink, ModPrioArenaShrink, ArenaModifierOp.ReplaceOuter, in shrunk);
                    }
                    _warningActive = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_warningActive && world.NowSec > _warnEndSec + 0.5f)
                    _warningActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_warningActive)
                    return;

                // Four border strips representing square(29.5) minus square(20).
                EmitSquareRing(sink, ArenaCenter, 29.5f, 20f, _warnStartSec, _warnEndSec, 3058800u);
            }
        }

        private sealed class SilkiePuffTrackerAndTethersComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxPuffs = 16;

            private struct PuffEntry
            {
                public ulong EntityId;
                public ulong TetherTargetId;
                public byte Color; // 1=Green, 2=Blue, 3=Yellow
            }

            private readonly PuffEntry[] _puffs = new PuffEntry[MaxPuffs];
            private int _puffCount;
            private byte _bossColor;
            private bool _sawEasternEwers;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_puffs, 0, _puffCount);
                _puffCount = 0;
                _bossColor = 0;
                _sawEasternEwers = false;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSBrimOver)
                    _sawEasternEwers = true;
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var bossColor = ColorForBossStatus(status.StatusId);
                if (bossColor != 0 && actor.DataId == OidSBoss)
                    _bossColor = bossColor;

                var puffColor = ColorForPuffStatus(status.StatusId);
                if (puffColor != 0)
                    SetPuffColor(actor.EntityId, puffColor);
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var puffColor = ColorForPuffStatus(status.StatusId);
                if (puffColor == 0)
                    return;

                var idx = FindPuffIndex(actor.EntityId);
                if (idx >= 0 && _puffs[idx].Color == puffColor)
                {
                    _puffs[idx].Color = 0;
                    if (_puffs[idx].TetherTargetId == 0UL)
                        RemovePuffAt(idx);
                }
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (source.DataId != OidSSilkenPuff && FindPuffIndex(source.EntityId) < 0)
                    return;

                var idx = GetOrAddPuff(source.EntityId);
                if (idx >= 0)
                    _puffs[idx].TetherTargetId = tether.TargetEntityId;
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                var idx = FindPuffIndex(source.EntityId);
                if (idx >= 0)
                {
                    _puffs[idx].TetherTargetId = 0UL;
                    if (_puffs[idx].Color == 0)
                        RemovePuffAt(idx);
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                var idx = FindPuffIndex(actor.EntityId);
                if (idx >= 0)
                    RemovePuffAt(idx);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var selfId = world.Player.EntityId;
                var endSec = world.NowSec + 5f;
                var hasTetheredPuff = false;

                for (var i = 0; i < _puffCount; i++)
                {
                    ref readonly var p = ref _puffs[i];
                    if (p.Color == 0 || !world.TryFindActor(p.EntityId, out var puffActor))
                        continue;

                    if (p.TetherTargetId == 0UL)
                        continue;

                    if (!world.TryFindActor(p.TetherTargetId, out var targetActor))
                        continue;

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 330500u + (uint)i,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = puffActor.PosXZ,
                        SecondaryXZ = targetActor.PosXZ,
                        Label = p.Color == 3 ? "YEL" : p.Color == 2 ? "BLU" : "GRN"
                    });

                    // Emit predicted tether AOEs for the local player's tethered blue/yellow puff.
                    if (p.TetherTargetId != selfId || (p.Color != 2 && p.Color != 3))
                        continue;

                    var moveDir = MechanicsMath.NormalizeOrDefault(targetActor.PosXZ - puffActor.PosXZ, new Vector2(0f, 1f));
                    var movePos = puffActor.PosXZ + (moveDir * 10f);
                    var moveAngle = MechanicsMath.FacingFromDirection(moveDir);
                    hasTetheredPuff = true;

                    if (p.Color == 3)
                    {
                        var halfCone = 22.5f * DegToRad;
                        for (var c = 0; c < 4; c++)
                        {
                            var coneAngle = moveAngle + ((45f + (c * 90f)) * DegToRad);
                            sink.SubmitHazard(HazardSpec.Cone(
                                movePos, coneAngle, 60f, halfCone, world.NowSec, endSec,
                                HazardCertainty.DeterministicStatic, p.EntityId, HazardSpec.InstanceId(330600u + (uint)c, p.EntityId), dangerWeight: 0.7f));
                        }
                    }
                    else
                    {
                        sink.SubmitHazard(HazardSpec.Cross(
                            movePos, moveAngle, 60f, 5f, world.NowSec, endSec,
                            HazardCertainty.DeterministicStatic, p.EntityId, HazardSpec.InstanceId(330604u, p.EntityId), dangerWeight: 0.7f));
                    }
                }

                if (!hasTetheredPuff)
                    return;
                // BMR PuffTethers1 uses Arena.Center, PuffTethers2 (after EasternEwers) uses PrimaryActor.Position.
                var bossOrigin = _sawEasternEwers && world.HasPrimaryBoss ? world.PrimaryBoss.PosXZ : ArenaCenter;
                if (_bossColor == 1)
                {
                    sink.SubmitHazard(HazardSpec.Donut(
                        bossOrigin, 5f, 60f, world.NowSec, endSec,
                        id: 330700u, dangerWeight: 0.7f));
                }
                else if (_bossColor == 2)
                {
                    sink.SubmitHazard(HazardSpec.Cross(
                        bossOrigin, 0f, 60f, 5f, world.NowSec, endSec,
                        id: 330701u, dangerWeight: 0.7f));
                }
            }

            private void SetPuffColor(ulong entityId, byte color)
            {
                var idx = GetOrAddPuff(entityId);
                if (idx >= 0)
                    _puffs[idx].Color = color;
            }

            private int GetOrAddPuff(ulong entityId)
            {
                var idx = FindPuffIndex(entityId);
                if (idx >= 0)
                    return idx;
                if (_puffCount >= MaxPuffs)
                    return -1;
                _puffs[_puffCount] = new PuffEntry { EntityId = entityId };
                return _puffCount++;
            }

            private int FindPuffIndex(ulong entityId)
            {
                for (var i = 0; i < _puffCount; i++)
                {
                    if (_puffs[i].EntityId == entityId)
                        return i;
                }
                return -1;
            }

            private void RemovePuffAt(int index)
            {
                var remaining = _puffCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_puffs, index + 1, _puffs, index, remaining);
                _puffs[--_puffCount] = default;
            }
        }

        private sealed class SilkieSlipperySoapComponent(EncounterModule module) : EncounterComponent(module)
        {
            private byte _bossColor; // 1=Green, 2=Blue, 3=Yellow
            private ulong _chargeTargetId;
            private float _chargeStartSec;
            private float _chargeResolveSec;
            private bool _postAoeActive;
            private float _postAoeStartSec;
            private float _postAoeEndSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _bossColor = 0;
                _chargeTargetId = 0UL;
                _chargeStartSec = 0f;
                _chargeResolveSec = 0f;
                _postAoeActive = false;
                _postAoeStartSec = 0f;
                _postAoeEndSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSSlipperySoap);
                sink.RegisterOwnedActionId(AidSlipperySoapTargetSelection);
                sink.RegisterOwnedActionId(AidSSlipperySoapAoeBlue);
                sink.RegisterOwnedActionId(AidSSlipperySoapAoeGreen);
                sink.RegisterOwnedActionId(AidSSlipperySoapAoeYellow);
                sink.RegisterOwnedActionId(AidSChillingDusterBoss);
                sink.RegisterOwnedActionId(AidSBracingDusterBoss);
                sink.RegisterOwnedActionId(AidSFizzlingDusterBoss);
                sink.RegisterOwnedActionId(AidSSoapsudStatic);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var color = ColorForBossStatus(status.StatusId);
                if (color != 0 && actor.DataId == OidSBoss)
                    _bossColor = color;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidSlipperySoapTargetSelection:
                        _chargeTargetId = cast.TargetEntityId;
                        _chargeStartSec = nowSec;
                        _chargeResolveSec = nowSec + 5.5f;
                        _postAoeActive = false;
                        break;
                    case AidSSlipperySoapAoeBlue:
                    case AidSSlipperySoapAoeGreen:
                    case AidSSlipperySoapAoeYellow:
                        _chargeTargetId = 0UL;
                        if (_bossColor != 0)
                        {
                            _postAoeActive = true;
                            _postAoeStartSec = nowSec;
                            _postAoeEndSec = nowSec + 3.6f;
                        }
                        break;
                    case AidSChillingDusterBoss:
                    case AidSBracingDusterBoss:
                    case AidSFizzlingDusterBoss:
                        _bossColor = 0;
                        _postAoeActive = false;
                        break;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_chargeTargetId != 0UL && world.NowSec > _chargeResolveSec + 1.5f)
                    _chargeTargetId = 0UL;
                if (_postAoeActive && world.NowSec > _postAoeEndSec + 1.0f)
                {
                    _postAoeActive = false;
                    _bossColor = 0;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!world.HasPrimaryBoss)
                    return;

                var bossPos = world.PrimaryBoss.PosXZ;
                var bossFacing = world.PrimaryBoss.FacingRad;

                if (_chargeTargetId != 0UL && world.TryFindActor(_chargeTargetId, out var target))
                {
                    var toTarget = target.PosXZ - bossPos;
                    var dist = toTarget.Length();
                    var dir = MechanicsMath.NormalizeOrDefault(toTarget, new Vector2(0f, 1f));
                    var facing = MechanicsMath.FacingFromDirection(dir);

                    if (world.Player.EntityId != _chargeTargetId)
                    {
                        var stackPos = bossPos + (dir * MathF.Max(2f, dist * 0.55f));
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = stackPos,
                            RadiusYalms = 3.5f,
                            Weight = 6f,
                            StartSec = _chargeStartSec,
                            EndSec = _chargeResolveSec,
                            DeadbandYalms = 1.0f,
                            IsMandatory = true
                        });
                    }

                    if (_bossColor == 1)
                    {
                        sink.SubmitKinematicsOverride(new KinematicsSpec
                        {
                            Kind = KinematicsKind.Knockback,
                            OriginXZ = bossPos,
                            DirectionRad = facing,
                            DistanceYalms = 15f,
                            StartSec = _chargeStartSec,
                            EndSec = _chargeResolveSec,
                            IsRadial = false,
                            ImmuneCanNegate = true,
                            TargetPartyMask = PartyBitMask.All8
                        });
                    }
                    return;
                }

                if (!_postAoeActive)
                    return;

                switch (_bossColor)
                {
                    case 1:
                        sink.SubmitHazard(HazardSpec.Donut(
                            bossPos, 5f, 60f, _postAoeStartSec, _postAoeEndSec,
                            ownerEntityId: world.PrimaryBoss.EntityId, id: AidSBracingDusterBoss, actionId: AidSBracingDusterBoss, dangerWeight: 2f));
                        break;
                    case 2:
                        sink.SubmitHazard(HazardSpec.Cross(
                            bossPos, bossFacing, 60f, 5f, _postAoeStartSec, _postAoeEndSec,
                            ownerEntityId: world.PrimaryBoss.EntityId, id: AidSChillingDusterBoss, actionId: AidSChillingDusterBoss, dangerWeight: 2f));
                        break;
                    case 3:
                    {
                        var halfCone = 22.5f * DegToRad;
                        for (var i = 0; i < 4; i++)
                        {
                            var coneFacing = bossFacing + ((45f + (i * 90f)) * DegToRad);
                            sink.SubmitHazard(HazardSpec.Cone(
                                bossPos, coneFacing, 60f, halfCone, _postAoeStartSec, _postAoeEndSec,
                                ownerEntityId: world.PrimaryBoss.EntityId, id: AidSFizzlingDusterBoss + (uint)i, dangerWeight: 2f, actionId: AidSFizzlingDusterBoss));
                        }

                        // SoapsudStatic: 5y spread on every living player.
                        var selfId = world.Player.EntityId;
                        for (var i = 0; i < world.Party.Length; i++)
                        {
                            ref readonly var m = ref world.Party[i];
                            if (m.IsDead || m.EntityId == selfId)
                                continue;
                            var id = AidSSoapsudStatic ^ unchecked((uint)m.EntityId) ^ unchecked((uint)(m.EntityId >> 32));
                            sink.SubmitHazard(HazardSpec.Circle(
                                m.PosXZ, 5f, _postAoeStartSec, _postAoeEndSec,
                                HazardCertainty.AllyOwnedDynamic, m.EntityId, id, dangerWeight: 2f, actionId: AidSSoapsudStatic));
                        }
                        break;
                    }
                }
            }
        }

        private sealed class SilkieEasternEwersComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxLines = 16;
            private const float RadiusYalms = 4f;
            private const float StepDistanceYalms = 5.1f;
            private const float IntervalSec = 0.8f;
            private const int TotalExplosions = 11;

            private struct ExaLine
            {
                public uint WaveId;
                public Vector2 NextPosXZ;
                public float NextHitSec;
                public int ExplosionsLeft;
            }

            private readonly ExaLine[] _lines = new ExaLine[MaxLines];
            private int _count;
            private uint _nextSeq = 1u;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_lines, 0, _count);
                _count = 0;
                _nextSeq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSBrimOver);
                sink.RegisterOwnedActionId(AidSRinse);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSBrimOver || _count >= MaxLines)
                    return;

                var hitAt = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
                _lines[_count++] = new ExaLine
                {
                    WaveId = AidSBrimOver ^ (_nextSeq++ * 2654435761u),
                    NextPosXZ = caster.PosXZ,
                    NextHitSec = hitAt,
                    ExplosionsLeft = TotalExplosions
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSBrimOver && cast.ActionId != AidSRinse)
                    return;

                var posX = caster.PosXZ.X;
                for (var i = 0; i < _count; i++)
                {
                    if (MathF.Abs(_lines[i].NextPosXZ.X - posX) >= 1f)
                        continue;

                    _lines[i].ExplosionsLeft--;
                    if (_lines[i].ExplosionsLeft <= 0)
                    {
                        RemoveAt(i);
                    }
                    else
                    {
                        _lines[i].NextPosXZ = caster.PosXZ + new Vector2(0f, StepDistanceYalms);
                        _lines[i].NextHitSec = nowSec + IntervalSec;
                    }
                    return;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _lines[i].NextHitSec + (IntervalSec * 3f))
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var southDir = new Vector2(0f, 1f);
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var line = ref _lines[i];
                    sink.SubmitTrailingWave(new TrailingWaveSpec
                    {
                        WaveId = line.WaveId,
                        OriginXZ = line.NextPosXZ,
                        DirectionXZ = southDir,
                        RadiusYalms = RadiusYalms,
                        StepDistanceYalms = StepDistanceYalms,
                        IntervalSec = IntervalSec,
                        FirstHitAtSec = line.NextHitSec,
                        RemainingSteps = line.ExplosionsLeft
                    });
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_lines, index + 1, _lines, index, remaining);
                _lines[--_count] = default;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Module 3: C010STrash2 (SDullahan 0x3AE0, SArmor 0x3AE1)
    // Source: Endwalker/Criterion/C01ASS/C010Trash/C010Trash2.cs
    // -------------------------------------------------------------------------

    private sealed class C010STrash2Module : EcsEncounterModule
    {
        // Armor (0x3AE1)
        private const uint AidSDominionSlash = 31106u;
        private const uint AidSInfernalWeight = 31107u;
        private const uint AidSHellsNebula = 31108u;

        // Dullahan (0x3AE0)
        private const uint AidSBlightedGloom = 31102u;
        private const uint AidSKingsWill = 31104u;
        private const uint AidSInfernalPain = 31105u;

        public C010STrash2Module()
            : base(BuildArenaBounds())
        {
            RegisterComponents();
        }

        private static ArenaBoundsSpec BuildArenaBounds()
        {
            // BMR defines 17 holes; ArenaBoundsSpec supports up to 16 cutouts.
            // Keep all 4 main interior pillars and 12 perimeter squares/rects (omitting one 0.975y north entrance side notch).
            Span<ArenaCutout> cutouts = stackalloc ArenaCutout[16];
            cutouts[0] = ArenaCutout.Rect(new Vector2(-35.5f, -207f), 3f, 4.19f);
            cutouts[1] = ArenaCutout.Rect(new Vector2(-35.5f, -189.9f), 3f, 4.19f);
            cutouts[2] = ArenaCutout.Rect(new Vector2(-17.51f, -198.5f), 4.98f, 13f);
            cutouts[3] = ArenaCutout.Rect(new Vector2(-52.5f, -198.5f), 4.98f, 13f);
            cutouts[4] = ArenaCutout.Rect(new Vector2(-69.3f, -185.3f), 1.5f, 1.5f);
            cutouts[5] = ArenaCutout.Rect(new Vector2(-69.3f, -211.801f), 1.5f, 1.5f);
            cutouts[6] = ArenaCutout.Rect(new Vector2(-52.5f, -220.201f), 1.5f, 1.5f);
            cutouts[7] = ArenaCutout.Rect(new Vector2(-17.4f, -220.201f), 1.5f, 1.5f);
            cutouts[8] = ArenaCutout.Rect(new Vector2(-0.8f, -211.777f), 1.5f, 1.5f);
            cutouts[9] = ArenaCutout.Rect(new Vector2(-0.791f, -185.378f), 1.5f, 1.5f);
            cutouts[10] = ArenaCutout.Rect(new Vector2(-17.5f, -176.801f), 1.5f, 1.5f);
            cutouts[11] = ArenaCutout.Rect(new Vector2(-35f, -176.801f), 1.5f, 1.5f);
            cutouts[12] = ArenaCutout.Rect(new Vector2(-52.4f, -176.801f), 1.5f, 1.5f);
            cutouts[13] = ArenaCutout.Rect(new Vector2(-43.2f, -220.2f), 1.942f, 1.942f);
            cutouts[14] = ArenaCutout.Rect(new Vector2(-27.1f, -220.2f), 1.942f, 1.942f);
            cutouts[15] = ArenaCutout.Rect(new Vector2(-39.981f, -221.1f), 1.526f, 2.172f);
            return ArenaBoundsSpec.CustomMultiDiff(
                new Vector2(-34.937f, -198.475f),
                33.89f,
                21.428f,
                cutouts);
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(BuildArenaBounds());
            b.SimpleAoe(AidSDominionSlash, HazardShape.Cone, 12f, 45f * DegToRad, origin: AoeOriginSource.CastLocation, defaultDurationSec: 3.5f);
            b.SimpleAoe(AidSBlightedGloom, HazardShape.Circle, 10f, origin: AoeOriginSource.CastLocation);
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidSInfernalWeight, severity: 4, hintCode: "infernal_weight_slow");
            b.CombatHint(CombatHintKind.HealCheck, actionId: AidSHellsNebula, severity: 5, hintCode: "hells_nebula_hp1");
            b.CombatHint(CombatHintKind.Mitigation, actionId: AidSKingsWill, severity: 3, hintCode: "kings_will_dmg_up");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidSInfernalPain, severity: 4, hintCode: "infernal_pain");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
        }
    }

    // -------------------------------------------------------------------------
    // Module 4: C012SGladiator (SBoss 0x3A10)
    // Source: Endwalker/Criterion/C01ASS/C012Gladiator/*.cs
    // -------------------------------------------------------------------------

    private sealed class C012SGladiatorModule : EcsEncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(-35f, -271f);

        private const uint AidSFlashOfSteel = 30643u;
        private const uint AidSMightySmite = 30644u;
        private const uint AidSRushOfMightFront = 30621u;
        private const uint AidSRushOfMightBack = 30622u;
        private const uint AidSculptorsPassionTargetSelection = 26708u;
        private const uint AidSSculptorsPassion = 30638u;
        private const uint AidSSculptorsPassionAoe = 31220u;
        private const uint AidSRingOfMight1Out = 30623u;
        private const uint AidSRingOfMight2Out = 30624u;
        private const uint AidSRingOfMight3Out = 30625u;
        private const uint AidSRingOfMight1In = 30626u;
        private const uint AidSRingOfMight2In = 30627u;
        private const uint AidSRingOfMight3In = 30628u;
        private const uint AidSEchoOfTheFallen = 30647u;
        private const uint AidSThunderousEcho = 30648u;
        private const uint AidSLingeringEcho = 30649u;
        private const uint AidSRackAndRuin = 30630u;
        private const uint AidSGoldenFlame = 30641u;
        private const uint AidSSilverFlame = 30642u;
        private const uint AidSNothingBesideRemainsAoe = 30653u;
        private const uint AidSCurseOfTheMonument = 30632u;
        private const uint AidSSunderedRemains = 30634u;
        private const uint AidSExplosion = 30636u;
        private const uint AidEnrage = 30329u;

        private const uint SidEchoOfTheFallen = 3290u;
        private const uint SidThunderousEcho = 3293u;
        private const uint SidLingeringEchoes = 3292u;
        private const uint SidGildedFate = 3295u;
        private const uint SidSilveredFate = 3296u;
        private const uint SidFirstInLine = 3004u;
        private const uint SidSecondInLine = 3005u;
        // ChainsOfResentment (SID 3294): BMR has no tether component or verified TetherID for this mechanic.

        public C012SGladiatorModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 19.5f, 19.5f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenter, 19.5f, 19.5f));
            b.SimpleAoe(AidSRushOfMightFront, HazardShape.Cone, 60f, 90f * DegToRad, origin: AoeOriginSource.CastLocation, defaultDurationSec: 10.5f);
            b.SimpleAoe(AidSRushOfMightBack, HazardShape.Cone, 60f, 90f * DegToRad, origin: AoeOriginSource.CastLocation, defaultDurationSec: 12.5f);
            b.SimpleAoe(AidSRingOfMight1Out, HazardShape.Circle, 8f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 10f);
            b.SimpleAoe(AidSRingOfMight2Out, HazardShape.Circle, 13f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 10f);
            b.SimpleAoe(AidSRingOfMight3Out, HazardShape.Circle, 18f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 10f);
            b.SimpleAoe(AidSRingOfMight1In, HazardShape.Donut, 30f, 8f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 12f);
            b.SimpleAoe(AidSRingOfMight2In, HazardShape.Donut, 30f, 13f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 12f);
            b.SimpleAoe(AidSRingOfMight3In, HazardShape.Donut, 30f, 18f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 12f);
            b.SimpleAoe(AidSRackAndRuin, HazardShape.Rect, 40f, 2.5f, origin: AoeOriginSource.CastLocation);
            b.SimpleAoe(AidSSunderedRemains, HazardShape.Circle, 10f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 6f);
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidSFlashOfSteel, severity: 4, hintCode: "flash_of_steel");
            b.CombatHint(CombatHintKind.TankBuster, actionId: AidSMightySmite, severity: 4, hintCode: "mighty_smite");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidEnrage, severity: 5, hintCode: "enrage");
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new SpreadFromCastComponent(this, AidSNothingBesideRemainsAoe, 8f));
            ActivatePersistentComponent(new GladiatorSculptorsPassionComponent(this));
            ActivatePersistentComponent(new GladiatorCurseOfTheFallenComponent(this));
            ActivatePersistentComponent(new GladiatorGoldenSilverFlameComponent(this));
            ActivatePersistentComponent(new GladiatorScreamOfTheFallenComponent(this));
        }

        private sealed class GladiatorSculptorsPassionComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _active;
            private ulong _targetId;
            private float _startSec;
            private float _endSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _active = false;
                _targetId = 0UL;
                _startSec = 0f;
                _endSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSculptorsPassionTargetSelection);
                sink.RegisterOwnedActionId(AidSSculptorsPassion);
                sink.RegisterOwnedActionId(AidSSculptorsPassionAoe);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSculptorsPassionTargetSelection)
                {
                    _active = true;
                    _targetId = cast.TargetEntityId;
                    _startSec = nowSec;
                    _endSec = nowSec + 5.3f;
                }
                else if (cast.ActionId == AidSSculptorsPassionAoe)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 1.0f)
                {
                    _active = false;
                    _targetId = 0UL;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active || _targetId == 0UL || !world.HasPrimaryBoss || !world.TryFindActor(_targetId, out var target))
                    return;

                var bossPos = world.PrimaryBoss.PosXZ;
                var dir = MechanicsMath.NormalizeOrDefault(target.PosXZ - bossPos, new Vector2(0f, 1f));
                var dist = Vector2.Distance(bossPos, target.PosXZ);

                if (world.Player.EntityId == _targetId)
                    return;

                var goalPos = world.Player.Role == JobRole.Tank
                    ? bossPos + (dir * MathF.Max(2f, dist * 0.4f))
                    : bossPos + (dir * MathF.Max(4f, dist * 0.75f));

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = goalPos,
                    RadiusYalms = 2.8f,
                    Weight = 6f,
                    StartSec = _startSec,
                    EndSec = _endSec,
                    DeadbandYalms = 1.0f,
                    IsMandatory = true
                });
            }
        }

        private sealed class GladiatorCurseOfTheFallenComponent(EncounterModule module) : EncounterComponent(module)
        {
            private readonly ulong[] _fallenIds = new ulong[8];
            private int _fallenCount;
            private ulong _thunderousId;
            private PartyBitMask _lingeringMask;
            private float _spreadResolveSec;
            private float _stackResolveSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_fallenIds, 0, _fallenCount);
                _fallenCount = 0;
                _thunderousId = 0UL;
                _lingeringMask = PartyBitMask.Empty;
                _spreadResolveSec = 0f;
                _stackResolveSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSEchoOfTheFallen);
                sink.RegisterOwnedActionId(AidSThunderousEcho);
                sink.RegisterOwnedActionId(AidSLingeringEcho);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                switch (status.StatusId)
                {
                    case SidEchoOfTheFallen:
                        if (!ContainsFallen(actor.EntityId) && _fallenCount < _fallenIds.Length)
                            _fallenIds[_fallenCount++] = actor.EntityId;
                        _spreadResolveSec = nowSec + MathF.Max(0.1f, status.RemainingSec);
                        break;
                    case SidThunderousEcho:
                        _thunderousId = actor.EntityId;
                        _stackResolveSec = nowSec + MathF.Max(0.1f, status.RemainingSec);
                        break;
                    case SidLingeringEchoes:
                        if (actor.PartySlot >= 0 && actor.PartySlot < 8)
                            _lingeringMask = _lingeringMask.With(actor.PartySlot);
                        break;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                switch (cast.ActionId)
                {
                    case AidSEchoOfTheFallen:
                        RemoveFallen(cast.TargetEntityId);
                        break;
                    case AidSThunderousEcho:
                        _thunderousId = 0UL;
                        break;
                    case AidSLingeringEcho:
                        _lingeringMask = PartyBitMask.Empty;
                        break;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var hasSpread = _fallenCount > 0;
                var hasStack = _thunderousId != 0UL;
                if (!hasSpread && !hasStack)
                    return;

                var selfId = world.Player.EntityId;

                if (hasSpread && (!hasStack || _spreadResolveSec < _stackResolveSec))
                {
                    for (var i = 0; i < _fallenCount; i++)
                    {
                        var tid = _fallenIds[i];
                        if (tid == selfId || !world.TryFindActor(tid, out var target) || target.IsDead)
                            continue;
                        var id = AidSEchoOfTheFallen ^ unchecked((uint)tid) ^ unchecked((uint)(tid >> 32));
                        sink.SubmitHazard(HazardSpec.Circle(
                            target.PosXZ, 6f, world.NowSec, MathF.Max(world.NowSec + 0.2f, _spreadResolveSec),
                            HazardCertainty.AllyOwnedDynamic, tid, id, dangerWeight: 2.5f, actionId: AidSEchoOfTheFallen));
                    }
                    return;
                }

                if (hasStack && world.TryFindActor(_thunderousId, out var stackTarget) && !stackTarget.IsDead)
                {
                    var endSec = MathF.Max(world.NowSec + 0.2f, _stackResolveSec);
                    var selfLingering = world.PlayerSlot >= 0 && _lingeringMask.Has(world.PlayerSlot);
                    if (selfLingering)
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            stackTarget.PosXZ, 5f, world.NowSec, endSec,
                            HazardCertainty.AllyOwnedDynamic, _thunderousId, AidSThunderousEcho, dangerWeight: 2.5f, actionId: AidSThunderousEcho));
                    }
                    else if (selfId != _thunderousId)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = stackTarget.PosXZ,
                            RadiusYalms = 5f,
                            TargetEntityId = _thunderousId,
                            Weight = 6f,
                            StartSec = world.NowSec,
                            EndSec = endSec,
                            DeadbandYalms = 1.5f,
                            IsMandatory = true
                        });
                    }
                }
            }

            private bool ContainsFallen(ulong id)
            {
                for (var i = 0; i < _fallenCount; i++)
                {
                    if (_fallenIds[i] == id)
                        return true;
                }
                return false;
            }

            private void RemoveFallen(ulong id)
            {
                for (var i = _fallenCount - 1; i >= 0; i--)
                {
                    if (_fallenIds[i] != id)
                        continue;
                    var remaining = _fallenCount - i - 1;
                    if (remaining > 0)
                        Array.Copy(_fallenIds, i + 1, _fallenIds, i, remaining);
                    _fallenIds[--_fallenCount] = 0UL;
                }
            }
        }

        private sealed class GladiatorGoldenSilverFlameComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxLines = 16;

            private struct FlameLine
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly FlameLine[] _golden = new FlameLine[MaxLines];
            private readonly FlameLine[] _silver = new FlameLine[MaxLines];
            private int _goldenCount;
            private int _silverCount;
            private readonly int[] _debuffs = new int[8]; // silver << 16 | gold

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_golden, 0, _goldenCount);
                Array.Clear(_silver, 0, _silverCount);
                Array.Clear(_debuffs, 0, _debuffs.Length);
                _goldenCount = 0;
                _silverCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSGoldenFlame);
                sink.RegisterOwnedActionId(AidSSilverFlame);
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                var bit = status.StatusId switch
                {
                    SidGildedFate => (int)status.ExtraParam,
                    SidSilveredFate => (int)status.ExtraParam << 16,
                    _ => 0
                };
                if (bit == 0)
                    return;

                var slot = actor.PartySlot;
                if (slot >= 0 && slot < _debuffs.Length)
                    _debuffs[slot] |= bit;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 10f;
                if (cast.ActionId == AidSGoldenFlame && _goldenCount < MaxLines)
                {
                    _golden[_goldenCount++] = new FlameLine
                    {
                        CasterId = caster.EntityId,
                        OriginXZ = caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        EndSec = endSec
                    };
                }
                else if (cast.ActionId == AidSSilverFlame && _silverCount < MaxLines)
                {
                    _silver[_silverCount++] = new FlameLine
                    {
                        CasterId = caster.EntityId,
                        OriginXZ = caster.PosXZ,
                        FacingRad = cast.RotationRad,
                        EndSec = endSec
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSGoldenFlame)
                    RemoveByCaster(_golden, ref _goldenCount, caster.EntityId);
                else if (cast.ActionId == AidSSilverFlame)
                    RemoveByCaster(_silver, ref _silverCount, caster.EntityId);

                if (_goldenCount == 0 && _silverCount == 0)
                    Array.Clear(_debuffs, 0, _debuffs.Length);
            }

            public override void Update(in EncounterWorldView world)
            {
                ExpireLines(_golden, ref _goldenCount, world.NowSec);
                ExpireLines(_silver, ref _silverCount, world.NowSec);
                if (_goldenCount == 0 && _silverCount == 0)
                    Array.Clear(_debuffs, 0, _debuffs.Length);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_goldenCount + _silverCount == 0)
                    return;

                var selfSlot = world.PlayerSlot;
                var requiredDebuff = selfSlot >= 0 && selfSlot < _debuffs.Length ? _debuffs[selfSlot] : 0;
                var endSec = ComputeMaxEndSec(world.NowSec);
                var playerPos = world.Player.PosXZ;

                var hasBestSafe = false;
                var bestSafeCenter = ArenaCenter;
                var bestDistSq = float.MaxValue;
                var playerInSafe = false;

                var cellIdx = 0u;
                for (var xi = 0; xi < 4; xi++)
                {
                    var x = ArenaCenter.X - 15f + (xi * 10f);
                    for (var zi = 0; zi < 4; zi++)
                    {
                        var z = ArenaCenter.Y - 15f + (zi * 10f);
                        var cell = new Vector2(x, z);
                        var cellDebuff = DebuffsAtPosition(cell);
                        if (cellDebuff != requiredDebuff)
                        {
                            sink.SubmitHazard(HazardSpec.Rect(
                                cell, 0f, 5f, 5f, backLengthYalms: 5f,
                                startSec: world.NowSec, endSec: endSec,
                                id: 3064100u + cellIdx, dangerWeight: 3f));
                        }
                        else
                        {
                            var dx = MathF.Abs(playerPos.X - x);
                            var dz = MathF.Abs(playerPos.Y - z);
                            if (dx <= 4.5f && dz <= 4.5f)
                                playerInSafe = true;

                            var dSq = Vector2.DistanceSquared(playerPos, cell);
                            if (dSq < bestDistSq)
                            {
                                bestDistSq = dSq;
                                bestSafeCenter = cell;
                                hasBestSafe = true;
                            }
                        }
                        cellIdx++;
                    }
                }

                if (hasBestSafe && !playerInSafe)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = bestSafeCenter,
                        RadiusYalms = 3.5f,
                        Weight = 7f,
                        StartSec = world.NowSec,
                        EndSec = endSec,
                        DeadbandYalms = 1.5f,
                        IsMandatory = true
                    });
                }
            }

            private int DebuffsAtPosition(Vector2 pos) =>
                CountHits(_silver, _silverCount, pos) | (CountHits(_golden, _goldenCount, pos) << 16);

            private static int CountHits(FlameLine[] lines, int count, Vector2 pos)
            {
                var hits = 0;
                for (var i = 0; i < count; i++)
                {
                    ref readonly var l = ref lines[i];
                    var fwd = MechanicsMath.DirectionFromFacing(l.FacingRad);
                    var right = new Vector2(-fwd.Y, fwd.X);
                    var rel = pos - l.OriginXZ;
                    var along = Vector2.Dot(rel, fwd);
                    var perp = MathF.Abs(Vector2.Dot(rel, right));
                    if (along >= 0f && along <= 60f && perp <= 5f)
                        hits++;
                }
                return hits;
            }

            private float ComputeMaxEndSec(float nowSec)
            {
                var max = nowSec + 0.5f;
                for (var i = 0; i < _goldenCount; i++)
                {
                    if (_golden[i].EndSec > max)
                        max = _golden[i].EndSec;
                }
                for (var i = 0; i < _silverCount; i++)
                {
                    if (_silver[i].EndSec > max)
                        max = _silver[i].EndSec;
                }
                return max;
            }

            private static void RemoveByCaster(FlameLine[] lines, ref int count, ulong casterId)
            {
                for (var i = count - 1; i >= 0; i--)
                {
                    if (lines[i].CasterId != casterId)
                        continue;
                    var remaining = count - i - 1;
                    if (remaining > 0)
                        Array.Copy(lines, i + 1, lines, i, remaining);
                    lines[--count] = default;
                }
            }

            private static void ExpireLines(FlameLine[] lines, ref int count, float nowSec)
            {
                for (var i = count - 1; i >= 0; i--)
                {
                    if (nowSec <= lines[i].EndSec + 0.5f)
                        continue;
                    var remaining = count - i - 1;
                    if (remaining > 0)
                        Array.Copy(lines, i + 1, lines, i, remaining);
                    lines[--count] = default;
                }
            }
        }

        private sealed class GladiatorScreamOfTheFallenComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxTowers = 8;
            private const float TowerRadius = 3f;
            private const float SpreadRadius = 15f;

            private struct TowerEntry
            {
                public Vector2 PosXZ;
                public float EndSec;
            }

            private readonly TowerEntry[] _towers = new TowerEntry[MaxTowers];
            private int _towerCount;
            private int _numCasts;
            private PartyBitMask _firstMask;
            private PartyBitMask _secondMask;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_towers, 0, _towerCount);
                _towerCount = 0;
                _numCasts = 0;
                _firstMask = PartyBitMask.Empty;
                _secondMask = PartyBitMask.Empty;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSExplosion);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSCurseOfTheMonument)
                {
                    Reset();
                    return;
                }

                if (cast.ActionId == AidSExplosion && _towerCount < MaxTowers)
                {
                    _towers[_towerCount++] = new TowerEntry
                    {
                        PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                        EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.5f
                    };
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSExplosion)
                    return;

                _numCasts++;
                if (_numCasts >= 4)
                    Reset();
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (actor.PartySlot < 0 || actor.PartySlot >= 8)
                    return;

                if (status.StatusId == SidFirstInLine)
                    _firstMask = _firstMask.With(actor.PartySlot);
                else if (status.StatusId == SidSecondInLine)
                    _secondMask = _secondMask.With(actor.PartySlot);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var wave2 = _numCasts >= 2;
                var spreadMask = wave2 ? _secondMask : _firstMask;
                if (spreadMask.IsEmpty && _towerCount == 0)
                    return;

                var selfId = world.Player.EntityId;
                var selfSlot = world.PlayerSlot;
                var selfIsSpread = selfSlot >= 0 && spreadMask.Has(selfSlot);

                // Emit active 15y spread circles for every other player in the current spread wave.
                var spreadEnd = world.NowSec + 6f;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                    if (m.IsDead || m.EntityId == selfId || !spreadMask.Has(slot))
                        continue;

                    var id = AidSExplosion ^ unchecked((uint)m.EntityId) ^ unchecked((uint)(m.EntityId >> 32));
                    sink.SubmitHazard(HazardSpec.Circle(
                        m.PosXZ, SpreadRadius, world.NowSec, spreadEnd,
                        HazardCertainty.AllyOwnedDynamic, m.EntityId, id, dangerWeight: 2.5f, actionId: AidSExplosion));
                }

                // Non-spread players soak the active pair of towers (wave1: indices [2..], wave2: indices [0..1]).
                if (selfIsSpread || _towerCount == 0)
                    return;

                var startIdx = wave2 ? 0 : 2;
                var endIdx = wave2 ? Math.Min(2, _towerCount) : _towerCount;
                if (startIdx >= endIdx)
                    return;

                var slots = default(SlotCandidateBuffer8);
                byte slotCount = 0;
                var earliest = float.MaxValue;
                for (var i = startIdx; i < endIdx && slotCount < 8; i++)
                {
                    ref readonly var t = ref _towers[i];
                    if (t.EndSec < earliest)
                        earliest = t.EndSec;

                    slots[slotCount] = new SlotCandidateSpec
                    {
                        SlotIndex = slotCount,
                        AnchorXZ = t.PosXZ,
                        CoreRadiusYalms = TowerRadius,
                        AllowedPositions = PartyPositionMask.All,
                        ForbiddenPartyMask = spreadMask,
                        IsVitalSlot = true
                    };
                    slotCount++;
                }

                if (slotCount == 1)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = slots[0].AnchorXZ,
                        RadiusYalms = TowerRadius,
                        Weight = 7f,
                        StartSec = world.NowSec,
                        EndSec = earliest,
                        IsMandatory = true
                    });
                }
                else if (slotCount > 1)
                {
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidSExplosion,
                        StageIndex = (byte)(wave2 ? 1 : 0),
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = slotCount,
                        Slots = slots,
                        ResolveAtSec = earliest,
                        AllowedPartyMask = PartyBitMask.All8 & ~spreadMask
                    });
                }
            }
        }
    }

    // -------------------------------------------------------------------------
    // Module 5: C013SShadowcaster (SBoss 0x39E1)
    // Source: Endwalker/Criterion/C01ASS/C013Shadowcaster/*.cs & V14ZelessGah.cs
    // -------------------------------------------------------------------------

    private sealed class C013SShadowcasterModule : EcsEncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(289f, -105f);

        private const uint OidSBeacon = 0x39E3u;
        private const uint OidSBallOfFire = 0x39E4u;
        private const uint OidSArcaneFont = 0x39E5u;
        private const uint OidPortal = 0x1EB761u;

        private const uint AidSShowOfStrength = 30405u;
        private const uint AidSFiresteelFracture = 30404u;
        private const uint AidCrypticPortal = 29844u;
        private const uint AidFiresteelStrike = 29872u;
        private const uint AidSFiresteelStrikeAoe1 = 30406u;
        private const uint AidSFiresteelStrikeAoe2 = 30407u;
        private const uint AidSBurn = 30395u;
        private const uint AidBlessedBeacon = 29875u;
        private const uint AidSBlessedBeaconAoe1 = 30408u;
        private const uint AidSBlessedBeaconAoe2 = 30409u;
        private const uint AidCrypticFlames = 29878u;
        private const uint AidSCrypticFlamesBreak = 30410u;
        private const uint AidSBlazingBenifice = 30401u;
        private const uint AidSCastShadowAoe1 = 30397u;
        private const uint AidSCastShadowAoe2 = 30398u;
        private const uint AidInfernWave = 29882u;
        private const uint AidSInfernWaveAoe = 30413u;
        private const uint AidBanishment = 29884u;
        private const uint AidInfernBrand = 29841u;
        private const uint AidSPureFireAoe = 30399u;
        private const uint AidEnrage = 29887u;

        private const uint SidFirstBrand = 3268u;
        private const uint SidSecondBrand = 3269u;
        private const uint SidThirdBrand = 3270u;
        private const uint SidFourthBrand = 3271u;
        private const uint SidFirstFlame = 3272u;
        private const uint SidSecondFlame = 3273u;
        private const uint SidThirdFlame = 3274u;
        private const uint SidFourthFlame = 3275u;
        private const uint SidCounter = 2397u;
        private const uint SidPlayerPortal = 2970u;
        private const ushort ModIdArenaShrink = 10;
        private const short ModPrioArenaShrink = 20;

        public C013SShadowcasterModule()
            : base(ArenaBoundsSpec.Rect(ArenaCenter, 24.5f, 29.5f))
        {
            RegisterComponents();
        }

        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            b.BaseArena(ArenaBoundsSpec.Rect(ArenaCenter, 24.5f, 29.5f));
            b.SimpleAoe(AidSPureFireAoe, HazardShape.Circle, 6f, origin: AoeOriginSource.CastLocation, defaultDurationSec: 3f);
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidSShowOfStrength, severity: 4, hintCode: "show_of_strength");
            b.CombatHint(CombatHintKind.Raidwide, actionId: AidEnrage, severity: 5, hintCode: "enrage");
        }

        internal void SetArenaModifierSynced(ushort modifierId, short priority, ArenaModifierOp op, in ArenaBoundsSpec bounds, float requiredPlayerYBelow = float.NaN)
        {
            SetArenaModifier(modifierId, priority, op, in bounds, requiredPlayerYBelow);
            TriggerRuleSystem.UpsertArenaModifier(MechWorld, modifierId, priority, op, in bounds, requiredPlayerYBelow);
            MechWorld.FlushDestroyQueue();
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        internal void ClearArenaModifierSynced(ushort modifierId)
        {
            ClearArenaModifier(modifierId);
            var idx = MechWorld.ArenaModifiers.FindByModifierId(modifierId);
            if (idx >= 0)
            {
                MechWorld.MarkDestroyBySlot(MechWorld.ArenaModifiers.DenseToSlot[idx]);
                MechWorld.FlushDestroyQueue();
            }
            ArenaCompositionSystem.Run(MechWorld, Blueprint);
            CurrentBounds = MechWorld.EffectiveArenaBounds;
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new ShadowcasterArenaChangeComponent(this));
            ActivatePersistentComponent(new ShadowcasterCastShadowComponent(this));
            ActivatePersistentComponent(new ShadowcasterBlazingBenificeComponent(this));
            ActivatePersistentComponent(new ShadowcasterPortalsComponent(this));
            ActivatePersistentComponent(new ShadowcasterFiresteelStrikeComponent(this));
            ActivatePersistentComponent(new ShadowcasterCrypticFlamesComponent(this));
            ActivatePersistentComponent(new ShadowcasterInfernWaveComponent(this));

            ActivatePersistentComponent(new CleaveComponent(
                this, AidSFiresteelFracture, HazardShape.Cone, 40f, 30f * DegToRad, activeOnlyDuringCast: true));
        }

        private static bool TryGetPortalDestination(in EncounterActor actor, uint state, out Vector2 destXZ)
        {
            if (actor.DataId != OidPortal)
            {
                destXZ = default;
                return false;
            }

            var rotDeg = state switch
            {
                0x00400080u => -90f, // CW arrows appear
                0x01000200u => 90f,  // CCW arrows appear
                _ => 0f
            };
            if (rotDeg == 0f)
            {
                destXZ = default;
                return false;
            }

            destXZ = actor.PosXZ + (10f * MechanicsMath.DirectionFromFacing(actor.FacingRad + (rotDeg * DegToRad)));
            return true;
        }

        private sealed class ShadowcasterArenaChangeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _warningActive;
            private float _warnStartSec;
            private float _warnEndSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _warningActive = false;
                _warnStartSec = 0f;
                _warnEndSec = 0f;
                if (Module is C013SShadowcasterModule ecs)
                    ecs.ClearArenaModifierSynced(ModIdArenaShrink);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSShowOfStrength && Module.CurrentBounds.HalfLength > 20f)
                {
                    _warningActive = true;
                    _warnStartSec = nowSec;
                    _warnEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f) + 0.8f;
                }
            }

            public override void OnMapEffect(in MapEffectEvent mapEffect)
            {
                if (mapEffect.Index == 0x02 && mapEffect.State == 0x00080004u)
                {
                    if (Module is C013SShadowcasterModule ecs)
                    {
                        var shrunk = ArenaBoundsSpec.Rect(ArenaCenter, 15f, 20f);
                        ecs.SetArenaModifierSynced(ModIdArenaShrink, ModPrioArenaShrink, ArenaModifierOp.ReplaceOuter, in shrunk);
                    }
                    _warningActive = false;
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_warningActive && world.NowSec > _warnEndSec + 0.5f)
                    _warningActive = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_warningActive)
                    return;

                // Four border strips representing rect(24.5, 29.5) minus rect(15, 20).
                EmitRectRing(sink, ArenaCenter, 24.5f, 29.5f, 15f, 20f, _warnStartSec, _warnEndSec, 3040500u);
            }
        }

        private sealed class ShadowcasterCastShadowComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxSlices = 12;

            private struct SliceEntry
            {
                public ulong CasterId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
                public uint ActionId;
            }

            private readonly SliceEntry[] _slices = new SliceEntry[MaxSlices];
            private int _count;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_slices, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSCastShadowAoe1);
                sink.RegisterOwnedActionId(AidSCastShadowAoe2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if ((cast.ActionId != AidSCastShadowAoe1 && cast.ActionId != AidSCastShadowAoe2) || _count >= MaxSlices)
                    return;

                var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.5f;
                var entry = new SliceEntry
                {
                    CasterId = caster.EntityId,
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    FacingRad = cast.RotationRad,
                    StartSec = nowSec,
                    EndSec = endSec,
                    ActionId = cast.ActionId
                };

                // Insert sorted by EndSec (zero-alloc insertion sort).
                var idx = _count++;
                while (idx > 0 && _slices[idx - 1].EndSec > endSec)
                {
                    _slices[idx] = _slices[idx - 1];
                    idx--;
                }
                _slices[idx] = entry;
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSCastShadowAoe1 && cast.ActionId != AidSCastShadowAoe2)
                    return;

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_slices[i].CasterId == caster.EntityId)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _slices[i].EndSec + 0.25f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var limit = Math.Min(_count, 6);
                var halfAngle = 15f * DegToRad;
                for (var i = 0; i < limit; i++)
                {
                    ref readonly var s = ref _slices[i];
                    var id = AidSCastShadowAoe1 ^ unchecked((uint)s.CasterId) ^ (uint)(i * 131);
                    sink.SubmitHazard(HazardSpec.Cone(
                        s.OriginXZ, s.FacingRad, 65f, halfAngle, s.StartSec, s.EndSec,
                        ownerEntityId: s.CasterId, id: id, dangerWeight: 2f, actionId: s.ActionId));
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_slices, index + 1, _slices, index, remaining);
                _slices[--_count] = default;
            }
        }

        private sealed class ShadowcasterBlazingBenificeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxMirrors = 16;

            private struct MirrorEntry
            {
                public Vector2 OriginXZ;
                public float FacingRad;
                public float EndSec;
            }

            private readonly MirrorEntry[] _mirrors = new MirrorEntry[MaxMirrors];
            private int _count;
            private float _suppressUntilSec;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_mirrors, 0, _count);
                _count = 0;
                _suppressUntilSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSBlazingBenifice);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidCrypticPortal)
                {
                    // InfernBrand4 portal mirrors are handled by ShadowcasterPortalsComponent at their destination.
                    _suppressUntilSec = nowSec + 25f;
                    Array.Clear(_mirrors, 0, _count);
                    _count = 0;
                }
                else if (cast.ActionId == AidCrypticFlames || cast.ActionId == AidInfernWave)
                {
                    _suppressUntilSec = 0f;
                }
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidSArcaneFont || nowSec < _suppressUntilSec || _count >= MaxMirrors)
                    return;

                _mirrors[_count++] = new MirrorEntry
                {
                    OriginXZ = actor.PosXZ,
                    FacingRad = actor.FacingRad,
                    EndSec = nowSec + 21.7f
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSBlazingBenifice && _count > 0)
                    RemoveAt(0);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _mirrors[i].EndSec + 1.0f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0)
                    return;

                var startTime = world.NowSec - 5f;
                var minEndSec = float.MaxValue;
                for (var i = 0; i < _count; i++)
                {
                    if (_mirrors[i].EndSec >= world.NowSec - 0.1f && _mirrors[i].EndSec < minEndSec)
                        minEndSec = _mirrors[i].EndSec;
                }
                if (minEndSec == float.MaxValue)
                    return;
                var deadline = minEndSec + 1f;
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var m = ref _mirrors[i];
                    if (m.EndSec < startTime || m.EndSec < world.NowSec - 0.1f || m.EndSec >= deadline)
                        continue;

                    sink.SubmitHazard(HazardSpec.Rect(
                        m.OriginXZ, m.FacingRad, 100f, 5f,
                        startSec: MathF.Max(world.NowSec, m.EndSec - 4f), endSec: m.EndSec,
                        id: AidSBlazingBenifice + (uint)i, dangerWeight: 2f, actionId: AidSBlazingBenifice));
                }
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_mirrors, index + 1, _mirrors, index, remaining);
                _mirrors[--_count] = default;
            }
        }

        private sealed class ShadowcasterPortalsComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxAoes = 16;
            private const int MaxPortalPairs = 8;

            private struct PortalAoe
            {
                public bool IsRect;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float StartSec;
                public float EndSec;
            }

            private struct PortalPair
            {
                public Vector2 NorthXZ;
                public Vector2 SouthXZ;
            }

            private readonly PortalAoe[] _aoes = new PortalAoe[MaxAoes];
            private int _aoeCount;
            private readonly PortalPair[] _pairs = new PortalPair[MaxPortalPairs];
            private int _pairCount;
            private readonly int[] _playerPortalDir = new int[8]; // -1=N, +1=S
            private bool _waveDone;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_aoes, 0, _aoeCount);
                Array.Clear(_pairs, 0, _pairCount);
                Array.Clear(_playerPortalDir, 0, _playerPortalDir.Length);
                _aoeCount = 0;
                _pairCount = 0;
                _waveDone = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidSBurn);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidBanishment)
                {
                    Array.Clear(_pairs, 0, _pairCount);
                    Array.Clear(_playerPortalDir, 0, _playerPortalDir.Length);
                    _pairCount = 0;
                    _waveDone = false;
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidPlayerPortal || actor.PartySlot < 0 || actor.PartySlot >= _playerPortalDir.Length)
                    return;

                _playerPortalDir[actor.PartySlot] = status.ExtraParam switch
                {
                    0x1CD or 0x1CE => -1,
                    0x1D2 or 0x1D3 => 1,
                    _ => 0
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidSBurn)
                {
                    RemoveAoesByType(isRect: false);
                }
                else if (cast.ActionId == AidSBlazingBenifice)
                {
                    RemoveAoesByType(isRect: true);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (world.NowSec > _aoes[i].EndSec + 0.5f)
                        RemoveAoeAt(i);
                }

                // Process queued portal animations using live actor positions.
                for (var i = _pendingCount - 1; i >= 0; i--)
                {
                    ref readonly var p = ref _pending[i];
                    if (TryMatchPortalActor(in world, p.PosXZ, OidSBallOfFire, out var burnActor))
                    {
                        if (_aoeCount < MaxAoes)
                        {
                            _aoes[_aoeCount++] = new PortalAoe
                            {
                                IsRect = false,
                                OriginXZ = p.DestXZ,
                                FacingRad = burnActor.FacingRad,
                                StartSec = p.ObservedAtSec,
                                EndSec = p.ObservedAtSec + 11.6f
                            };
                        }
                    }
                    else if (TryMatchPortalActor(in world, p.PosXZ, OidSArcaneFont, out var mirrorActor))
                    {
                        if (_aoeCount < MaxAoes)
                        {
                            _aoes[_aoeCount++] = new PortalAoe
                            {
                                IsRect = true,
                                OriginXZ = p.DestXZ,
                                FacingRad = mirrorActor.FacingRad,
                                StartSec = p.ObservedAtSec,
                                EndSec = p.ObservedAtSec + 11.7f
                            };
                        }
                    }
                    else if (world.Arena.ToArenaBounds().ContainsRawPoint(p.DestXZ) && _pairCount < MaxPortalPairs)
                    {
                        var n = p.PosXZ;
                        var s = p.DestXZ;
                        if (n.Y > s.Y)
                            (n, s) = (s, n);
                        _pairs[_pairCount++] = new PortalPair { NorthXZ = n, SouthXZ = s };
                    }
                    RemovePendingAt(i);
                }
            }

            private struct PendingPortalAnim
            {
                public Vector2 PosXZ;
                public Vector2 DestXZ;
                public float ObservedAtSec;
            }

            private readonly PendingPortalAnim[] _pending = new PendingPortalAnim[MaxAoes];
            private int _pendingCount;

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (actor.DataId == OidPortal && state == 0x00100020u)
                {
                    _waveDone = true;
                    _pairCount = 0;
                    Array.Clear(_playerPortalDir, 0, _playerPortalDir.Length);
                    return;
                }

                if (!TryGetPortalDestination(in actor, state, out var destXZ) || _pendingCount >= MaxAoes)
                    return;

                _pending[_pendingCount++] = new PendingPortalAnim
                {
                    PosXZ = actor.PosXZ,
                    DestXZ = destXZ,
                    ObservedAtSec = nowSec
                };
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _aoeCount; i++)
                {
                    ref readonly var a = ref _aoes[i];
                    if (a.IsRect)
                    {
                        sink.SubmitHazard(HazardSpec.Rect(
                            a.OriginXZ, a.FacingRad, 60f, 5f, backLengthYalms: 60f,
                            startSec: a.StartSec, endSec: a.EndSec,
                            id: 3040100u + (uint)i, dangerWeight: 2f, actionId: AidSBurn));
                    }
                    else
                    {
                        sink.SubmitHazard(HazardSpec.Circle(
                            a.OriginXZ, 12f, a.StartSec, a.EndSec,
                            id: AidSBurn + (uint)i, dangerWeight: 2f, actionId: AidSBurn));
                    }
                }

                if (_waveDone || _pairCount == 0)
                    return;

                var selfSlot = world.PlayerSlot;
                var dir = selfSlot >= 0 && selfSlot < _playerPortalDir.Length ? _playerPortalDir[selfSlot] : 0;
                if (dir == 0)
                    return;

                var bestDistSq = float.MaxValue;
                var bestPos = _pairs[0].NorthXZ;
                for (var i = 0; i < _pairCount; i++)
                {
                    var candidate = dir > 0 ? _pairs[i].SouthXZ : _pairs[i].NorthXZ;
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 297000u + (uint)i,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = candidate,
                        RadiusYalms = 1.5f,
                        Label = dir > 0 ? "PORTAL_S" : "PORTAL_N"
                    });

                    var dSq = Vector2.DistanceSquared(world.Player.PosXZ, candidate);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestPos = candidate;
                    }
                }

                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = bestPos,
                    RadiusYalms = 1.2f,
                    Weight = 7f,
                    StartSec = world.NowSec,
                    EndSec = world.NowSec + 5f,
                    DeadbandYalms = 0.8f,
                    IsMandatory = true
                });
            }

            private static bool TryMatchPortalActor(in EncounterWorldView world, Vector2 posXZ, uint dataId, out EncounterActor match)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == dataId && Vector2.DistanceSquared(a.PosXZ, posXZ) <= 1.0f)
                    {
                        match = a;
                        return true;
                    }
                }
                match = default;
                return false;
            }

            private void RemoveAoesByType(bool isRect)
            {
                for (var i = _aoeCount - 1; i >= 0; i--)
                {
                    if (_aoes[i].IsRect == isRect)
                        RemoveAoeAt(i);
                }
            }

            private void RemoveAoeAt(int index)
            {
                var remaining = _aoeCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_aoes, index + 1, _aoes, index, remaining);
                _aoes[--_aoeCount] = default;
            }

            private void RemovePendingAt(int index)
            {
                var remaining = _pendingCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_pending, index + 1, _pending, index, remaining);
                _pending[--_pendingCount] = default;
            }
        }

        private sealed class ShadowcasterFiresteelStrikeComponent(EncounterModule module) : EncounterComponent(module)
        {
            private bool _active;
            private bool _needsSnapshot;
            private int _numJumps;
            private int _numCleaves;
            private float _phaseEndSec;
            private readonly ulong[] _spreadIds = new ulong[8];
            private int _spreadCount;
            private readonly ulong[] _jumpTargets = new ulong[4];
            private int _jumpTargetCount;
            private readonly ulong[] _interceptors = new ulong[8];
            private int _interceptorCount;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                _active = false;
                _needsSnapshot = false;
                _numJumps = 0;
                _numCleaves = 0;
                _phaseEndSec = 0f;
                Array.Clear(_spreadIds, 0, _spreadCount);
                Array.Clear(_jumpTargets, 0, _jumpTargetCount);
                Array.Clear(_interceptors, 0, _interceptorCount);
                _spreadCount = 0;
                _jumpTargetCount = 0;
                _interceptorCount = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidFiresteelStrike);
                sink.RegisterOwnedActionId(AidSFiresteelStrikeAoe1);
                sink.RegisterOwnedActionId(AidSFiresteelStrikeAoe2);
                sink.RegisterOwnedActionId(AidBlessedBeacon);
                sink.RegisterOwnedActionId(AidSBlessedBeaconAoe1);
                sink.RegisterOwnedActionId(AidSBlessedBeaconAoe2);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidFiresteelStrike)
                {
                    Reset();
                    _active = true;
                    _needsSnapshot = true;
                    _phaseEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.9f) + 2f;
                }
                else if (cast.ActionId == AidBlessedBeacon && _active)
                {
                    _phaseEndSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.9f) + 3.5f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidSFiresteelStrikeAoe1 or AidSFiresteelStrikeAoe2)
                {
                    if (!_active)
                        return;

                    var targetId = cast.TargetEntityId;
                    if (targetId != 0UL && _jumpTargetCount < _jumpTargets.Length)
                    {
                        _jumpTargets[_jumpTargetCount++] = targetId;
                        RemoveId(_spreadIds, ref _spreadCount, targetId);
                    }

                    _numJumps++;
                    if (_numJumps == 2)
                    {
                        _interceptorCount = 0;
                        for (var i = 0; i < _spreadCount && _interceptorCount < _interceptors.Length; i++)
                            _interceptors[_interceptorCount++] = _spreadIds[i];
                        _spreadCount = 0;
                    }
                }
                else if (cast.ActionId is AidSBlessedBeaconAoe1 or AidSBlessedBeaconAoe2)
                {
                    if (!_active)
                        return;

                    RemoveId(_interceptors, ref _interceptorCount, cast.TargetEntityId);
                    _numCleaves++;
                    if (_numCleaves >= 2)
                        Reset();
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                if (!_active)
                    return;

                if (_needsSnapshot)
                {
                    _needsSnapshot = false;
                    _spreadCount = 0;
                    for (var i = 0; i < world.Party.Length && _spreadCount < _spreadIds.Length; i++)
                    {
                        ref readonly var m = ref world.Party[i];
                        if (!m.IsDead && m.EntityId != 0UL)
                            _spreadIds[_spreadCount++] = m.EntityId;
                    }
                }

                if (world.NowSec > _phaseEndSec + 3f)
                    Reset();
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (!_active)
                    return;

                var selfId = world.Player.EntityId;

                if (_numJumps < 2)
                {
                    for (var i = 0; i < _spreadCount; i++)
                    {
                        var tid = _spreadIds[i];
                        if (tid == selfId || !world.TryFindActor(tid, out var m) || m.IsDead)
                            continue;
                        var id = AidSFiresteelStrikeAoe1 ^ unchecked((uint)tid) ^ unchecked((uint)(tid >> 32));
                        sink.SubmitHazard(HazardSpec.Circle(
                            m.PosXZ, 10f, world.NowSec, _phaseEndSec,
                            HazardCertainty.AllyOwnedDynamic, tid, id, dangerWeight: 2.5f, actionId: AidSFiresteelStrikeAoe1));
                    }
                    return;
                }

                if (_numCleaves >= _jumpTargetCount || !world.HasPrimaryBoss)
                    return;

                var cleaveTargetId = _jumpTargets[_numCleaves];
                if (!world.TryFindActor(cleaveTargetId, out var target))
                    return;

                var bossPos = world.PrimaryBoss.PosXZ;
                var toTarget = target.PosXZ - bossPos;
                var dist = toTarget.Length();
                var dir = MechanicsMath.NormalizeOrDefault(toTarget, new Vector2(0f, 1f));
                var facing = MechanicsMath.FacingFromDirection(dir);

                if (selfId == cleaveTargetId)
                {
                    // Jump target stays further out along the cleave line behind interceptors.
                    if (_interceptorCount > 0 && world.TryFindActor(_interceptors[0], out var inter))
                    {
                        var hideDir = MechanicsMath.NormalizeOrDefault(inter.PosXZ - bossPos, dir);
                        var hidePos = inter.PosXZ + (hideDir * 3f);
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = hidePos,
                            RadiusYalms = 2f,
                            Weight = 6f,
                            StartSec = world.NowSec,
                            EndSec = _phaseEndSec,
                            DeadbandYalms = 1f,
                            IsMandatory = true
                        });
                    }
                }
                else if (ContainsId(_interceptors, _interceptorCount, selfId))
                {
                    var blockPos = bossPos + (dir * MathF.Max(2f, dist * 0.5f));
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.PointAnchor,
                        TargetXZ = blockPos,
                        RadiusYalms = 2.5f,
                        Weight = 6f,
                        StartSec = world.NowSec,
                        EndSec = _phaseEndSec,
                        DeadbandYalms = 1f,
                        IsMandatory = true
                    });
                }
                else
                {
                    sink.SubmitHazard(HazardSpec.Rect(
                        bossPos, facing, 65f, 4f, world.NowSec, _phaseEndSec,
                        ownerEntityId: world.PrimaryBoss.EntityId, id: AidSBlessedBeaconAoe1 + (uint)_numCleaves, dangerWeight: 2.5f, actionId: AidSBlessedBeaconAoe1));
                }
            }

            private static bool ContainsId(ulong[] arr, int count, ulong id)
            {
                for (var i = 0; i < count; i++)
                {
                    if (arr[i] == id)
                        return true;
                }
                return false;
            }

            private static void RemoveId(ulong[] arr, ref int count, ulong id)
            {
                for (var i = count - 1; i >= 0; i--)
                {
                    if (arr[i] != id)
                        continue;
                    var remaining = count - i - 1;
                    if (remaining > 0)
                        Array.Copy(arr, i + 1, arr, i, remaining);
                    arr[--count] = 0UL;
                }
            }
        }

        private sealed class ShadowcasterCrypticFlamesComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxLasers = 16;

            private struct LaserEntry
            {
                public ulong EntityId;
                public int Order; // -1=unbreakable, 1..4=break order
            }

            private readonly int[] _playerOrder = new int[8];
            private readonly LaserEntry[] _lasers = new LaserEntry[MaxLasers];
            private int _laserCount;
            private int _numBrokenLasers;
            private bool _readyToBreak;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_playerOrder, 0, _playerOrder.Length);
                Array.Clear(_lasers, 0, _laserCount);
                _laserCount = 0;
                _numBrokenLasers = 0;
                _readyToBreak = false;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidCrypticFlames);
                sink.RegisterOwnedActionId(AidSCrypticFlamesBreak);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidInfernBrand && _laserCount == 0)
                {
                    Array.Clear(_playerOrder, 0, _playerOrder.Length);
                    _numBrokenLasers = 0;
                    _readyToBreak = false;
                }
            }

            public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                switch (status.StatusId)
                {
                    case SidFirstBrand: SetPlayerOrder(actor.PartySlot, 1); break;
                    case SidSecondBrand: SetPlayerOrder(actor.PartySlot, 2); break;
                    case SidThirdBrand: SetPlayerOrder(actor.PartySlot, 3); break;
                    case SidFourthBrand: SetPlayerOrder(actor.PartySlot, 4); break;
                    case SidFirstFlame:
                    case SidSecondFlame:
                    case SidThirdFlame:
                    case SidFourthFlame:
                        _readyToBreak = true;
                        break;
                    case SidCounter:
                    {
                        var order = status.ExtraParam switch
                        {
                            0x1C1 => -1,
                            0x1C2 or 0x1C6 => 1,
                            0x1C3 or 0x1C7 => 2,
                            0x1C4 or 0x1C8 => 3,
                            0x1C5 or 0x1C9 => 4,
                            _ => 0
                        };
                        if (order != 0)
                            AddOrUpdateLaser(actor.EntityId, order);
                        break;
                    }
                }
            }

            public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
            {
                if (status.StatusId != SidCounter)
                    return;

                for (var i = _laserCount - 1; i >= 0; i--)
                {
                    if (_lasers[i].EntityId != actor.EntityId)
                        continue;
                    RemoveAt(i);
                    _numBrokenLasers++;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_laserCount == 0)
                    return;

                var selfSlot = world.PlayerSlot;
                var myOrder = selfSlot >= 0 && selfSlot < _playerOrder.Length ? _playerOrder[selfSlot] : 0;
                var currentOrder = _numBrokenLasers < 4 ? _numBrokenLasers + 1 : _numBrokenLasers < 8 ? _numBrokenLasers - 3 : 0;
                var endSec = world.NowSec + 1.5f;

                for (var i = 0; i < _laserCount; i++)
                {
                    ref readonly var l = ref _lasers[i];
                    if (!world.TryFindActor(l.EntityId, out var laserActor))
                        continue;

                    var dir = MechanicsMath.DirectionFromFacing(laserActor.FacingRad);
                    var extent = 2f * Vector2.Dot(dir, ArenaCenter - laserActor.PosXZ);
                    var endPos = laserActor.PosXZ + (dir * extent);

                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 239700u + (uint)i,
                        Kind = RadarMarkerKind.LineLink,
                        PosXZ = laserActor.PosXZ,
                        SecondaryXZ = endPos,
                        Label = l.Order == -1 ? "WALL" : "LASER"
                    });

                    var isMyActiveLaser = myOrder != 0 && l.Order == myOrder && myOrder == currentOrder && _readyToBreak;
                    if (isMyActiveLaser)
                    {
                        var midPos = laserActor.PosXZ + (dir * (extent * 0.5f));
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = midPos,
                            RadiusYalms = 1.5f,
                            Weight = 6f,
                            StartSec = world.NowSec,
                            EndSec = endSec,
                            DeadbandYalms = 0.8f,
                            IsMandatory = true
                        });
                    }
                    else
                    {
                        var segFacing = extent >= 0f ? laserActor.FacingRad : laserActor.FacingRad + MathF.PI;
                        var segLen = MathF.Abs(extent);
                        if (segLen > 0.25f)
                        {
                            sink.SubmitHazard(HazardSpec.Rect(
                                laserActor.PosXZ, segFacing, segLen, 0.8f, world.NowSec, endSec,
                                ownerEntityId: l.EntityId,
                                id: 239800u + (uint)i,
                                dangerWeight: l.Order == -1 ? 5f : 2f, actionId: AidSCrypticFlamesBreak));
                        }
                    }
                }
            }

            private void SetPlayerOrder(int slot, int order)
            {
                if (slot >= 0 && slot < _playerOrder.Length)
                    _playerOrder[slot] = order;
            }

            private void AddOrUpdateLaser(ulong entityId, int order)
            {
                for (var i = 0; i < _laserCount; i++)
                {
                    if (_lasers[i].EntityId == entityId)
                    {
                        _lasers[i].Order = order;
                        return;
                    }
                }
                if (_laserCount < MaxLasers)
                    _lasers[_laserCount++] = new LaserEntry { EntityId = entityId, Order = order };
            }

            private void RemoveAt(int index)
            {
                var remaining = _laserCount - index - 1;
                if (remaining > 0)
                    Array.Copy(_lasers, index + 1, _lasers, index, remaining);
                _lasers[--_laserCount] = default;
            }
        }

        private sealed class ShadowcasterInfernWaveComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxBeacons = 8;

            private struct BeaconEntry
            {
                public ulong EntityId;
                public Vector2 PosXZ;
                public float EndSec;
            }

            private readonly BeaconEntry[] _beacons = new BeaconEntry[MaxBeacons];
            private int _count;
            private int _maxActive = 1;
            private bool _showHints = true;

            public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

            public override void Reset()
            {
                Array.Clear(_beacons, 0, _count);
                _count = 0;
                _maxActive = 1;
                _showHints = true;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidInfernWave);
                sink.RegisterOwnedActionId(AidSInfernWaveAoe);
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidInfernWave)
                {
                    Array.Clear(_beacons, 0, _count);
                    _count = 0;
                    _maxActive = 1;
                    _showHints = true;
                }
                else if (cast.ActionId == AidBanishment)
                {
                    // InfernBrand3: 2 simultaneous beacons, hide hints until portals finish.
                    _maxActive = 2;
                    _showHints = false;
                }
            }

            public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
            {
                var state = ((uint)param1 << 16) | param2;
                if (actor.DataId == OidPortal && state == 0x00100020u)
                    _showHints = true;
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidSInfernWaveAoe)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (Vector2.DistanceSquared(_beacons[i].PosXZ, caster.PosXZ) <= 1.0f)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _beacons[i].EndSec + 2f)
                        RemoveAt(i);
                }

                for (var i = 0; i < world.Actors.Length && _count < MaxBeacons; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidSBeacon || a.AnimState1 != 1)
                        continue;

                    if (ContainsBeacon(a.EntityId))
                        continue;

                    _beacons[_count++] = new BeaconEntry
                    {
                        EntityId = a.EntityId,
                        PosXZ = a.PosXZ,
                        EndSec = world.NowSec + 17.1f
                    };
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var activeLimit = Math.Min(_count, _maxActive);
                if (activeLimit == 0)
                    return;

                var selfId = world.Player.EntityId;
                var halfAngle = 45f * DegToRad;

                for (var i = 0; i < activeLimit; i++)
                {
                    ref readonly var b = ref _beacons[i];
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 3041300u + (uint)i,
                        Kind = RadarMarkerKind.CircleRing,
                        PosXZ = b.PosXZ,
                        RadiusYalms = 2f,
                        Label = "BEACON"
                    });

                    if (!_showHints)
                        continue;

                    // Zero-alloc top-2 nearest living party members baited by each active beacon.
                    var best1Dist = float.MaxValue;
                    var best2Dist = float.MaxValue;
                    var best1Idx = -1;
                    var best2Idx = -1;

                    for (var p = 0; p < world.Party.Length; p++)
                    {
                        ref readonly var m = ref world.Party[p];
                        if (m.IsDead)
                            continue;
                        var dSq = Vector2.DistanceSquared(b.PosXZ, m.PosXZ);
                        if (dSq < best1Dist)
                        {
                            best2Dist = best1Dist;
                            best2Idx = best1Idx;
                            best1Dist = dSq;
                            best1Idx = p;
                        }
                        else if (dSq < best2Dist)
                        {
                            best2Dist = dSq;
                            best2Idx = p;
                        }
                    }

                    if (best1Idx >= 0)
                        EmitBeaconCone(in world, sink, in b, in world.Party[best1Idx], selfId, halfAngle, (uint)(i * 2));
                    if (best2Idx >= 0)
                        EmitBeaconCone(in world, sink, in b, in world.Party[best2Idx], selfId, halfAngle, (uint)(i * 2 + 1));
                }
            }

            private static void EmitBeaconCone(
                in EncounterWorldView world,
                IMechanicSink sink,
                in BeaconEntry beacon,
                in EncounterActor target,
                ulong selfId,
                float halfAngle,
                uint seq)
            {
                if (target.EntityId == selfId)
                    return;

                var facing = MechanicsMath.FacingBetween(beacon.PosXZ, target.PosXZ);
                sink.SubmitHazard(HazardSpec.Cone(
                    beacon.PosXZ, facing, 60f, halfAngle, world.NowSec, beacon.EndSec,
                    HazardCertainty.AllyOwnedDynamic, target.EntityId,
                    AidSInfernWaveAoe + seq, dangerWeight: 2f, actionId: AidSInfernWaveAoe));
            }

            private bool ContainsBeacon(ulong entityId)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_beacons[i].EntityId == entityId)
                        return true;
                }
                return false;
            }

            private void RemoveAt(int index)
            {
                var remaining = _count - index - 1;
                if (remaining > 0)
                    Array.Copy(_beacons, index + 1, _beacons, index, remaining);
                _beacons[--_count] = default;
            }
        }
    }

    // -------------------------------------------------------------------------
    // Shared zero-alloc geometry helpers
    // -------------------------------------------------------------------------

    private static void EmitSquareRing(
        IMechanicSink sink,
        Vector2 center,
        float outerHalf,
        float innerHalf,
        float startSec,
        float endSec,
        uint idBase) =>
        EmitRectRing(sink, center, outerHalf, outerHalf, innerHalf, innerHalf, startSec, endSec, idBase);

    private static void EmitRectRing(
        IMechanicSink sink,
        Vector2 center,
        float outerHalfW,
        float outerHalfL,
        float innerHalfW,
        float innerHalfL,
        float startSec,
        float endSec,
        uint idBase)
    {
        var tbHalf = (outerHalfL - innerHalfL) * 0.5f;
        var lrHalf = (outerHalfW - innerHalfW) * 0.5f;
        var tbOffset = innerHalfL + tbHalf;
        var lrOffset = innerHalfW + lrHalf;

        sink.SubmitHazard(HazardSpec.Rect(
            new Vector2(center.X, center.Y - tbOffset), 0f, tbHalf, outerHalfW, startSec, endSec,
            backLengthYalms: tbHalf, id: idBase, dangerWeight: 5f));
        sink.SubmitHazard(HazardSpec.Rect(
            new Vector2(center.X, center.Y + tbOffset), 0f, tbHalf, outerHalfW, startSec, endSec,
            backLengthYalms: tbHalf, id: idBase + 1u, dangerWeight: 5f));
        sink.SubmitHazard(HazardSpec.Rect(
            new Vector2(center.X - lrOffset, center.Y), 0f, innerHalfL, lrHalf, startSec, endSec,
            backLengthYalms: innerHalfL, id: idBase + 2u, dangerWeight: 5f));
        sink.SubmitHazard(HazardSpec.Rect(
            new Vector2(center.X + lrOffset, center.Y), 0f, innerHalfL, lrHalf, startSec, endSec,
            backLengthYalms: innerHalfL, id: idBase + 3u, dangerWeight: 5f));
    }
}
