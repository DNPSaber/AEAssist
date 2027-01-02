using System.Numerics;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Cll1brionac4thlegionhelldiver;

public sealed partial class Cll1brionac4thlegionhelldiverEncounterScript
{
    private sealed class CLL2AlbeleoTheMaleficentModule : EncounterModule
    {
        private const uint BossOid = 0x2F06u;
        private static readonly uint[] AddOids =
        [
            0x2F07u, // AlbeleosCanisDirus
            0x2EDFu, // FourthLegionArmoredWeapon
            0x2EDEu, // FourthLegionPredator
            0x2EE1u, // FourthLegionReaper
            0x2EE2u, // FourthLegionDuplicarius
            0x2F0Au, // AlbeleosHrodvitnir
            0x2EE3u, // FourthLegionColossus
            0x2F09u  // AlbeleosMonstrosity
        ];

        private bool _sawBoss;

        public CLL2AlbeleoTheMaleficentModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(80f, -376.5f), 29.6f, 33.5f))
        {
            RegisterComponents();
        }

        public override void ResetRun()
        {
            _sawBoss = false;
            base.ResetRun();
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = 0; i < world.Actors.Length; i++)
            {
                if (world.Actors[i].DataId == BossOid)
                {
                    _sawBoss = true;
                    break;
                }
            }
            base.Update(in world);
        }

        public override bool IsEncounterComplete(in EncounterWorldView world)
        {
            if (!_sawBoss)
                return false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == BossOid)
                    return a.IsDead || a.CurrentHp <= 1u;
            }
            return true;
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CastrumLacusLitore/CLL2AlbeleoTheMaleficient/CLL2AlbeleoTheMaleficient.cs
            ActivatePersistentComponent(new Cll2PriorityComponent(this, BossOid, AddOids));
            ActivatePersistentComponent(new Gaze(this, 21508u, invertLookAt: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21506u, HazardShape.Cone, 27f, 1.04719755f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21502u, HazardShape.Rect, 40f, 3f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21505u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 21503u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Interrupt, ActionId = 21510u, StatusId = 0u, Severity = 4, HintCode = "interrupt" },
            ]));
        }
    }

    private sealed class Cll2PriorityComponent : EncounterComponent
    {
        private readonly uint _bossOid;
        private readonly uint[] _addOids;

        public Cll2PriorityComponent(EncounterModule module, uint bossOid, uint[] addOids) : base(module)
        {
            _bossOid = bossOid;
            _addOids = addOids;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (!a.IsAlive || !a.IsTargetable || !a.IsHostile)
                    continue;
                if (a.DataId == _bossOid)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = a.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 5,
                        ReasonCode = "cll2_boss"
                    });
                    continue;
                }
                for (var j = 0; j < _addOids.Length; j++)
                {
                    if (_addOids[j] == a.DataId)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = a.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 10,
                            ReasonCode = "cll2_add"
                        });
                        break;
                    }
                }
            }
        }
    }

    private sealed class CLL1Brionac4thLegionHelldiverModule : EncounterModule
    {
        public const uint BrionacOid = 0x2ECCu;
        public const uint Helldiver1Oid = 0x2ED3u;
        public const uint Helldiver2Oid = 0x2ED4u;
        public const uint Helldiver3Oid = 0x2ED5u;
        public const uint TunnelArmorOid = 0x2ED7u;
        public const uint MagitekCoreOid = 0x2F9Au;
        public const uint LightsphereOid = 0x2ECDu;
        public const uint ShadowsphereOid = 0x2ECEu;
        public const uint SkyArmorOid = 0x2F4Eu;
        public const float LayerSplitY = 240f;

        private static readonly ArenaBoundsSpec BottomBounds = ArenaBoundsSpec.Rect(new Vector2(80f, -179.41f), 29.58f, 24.59f);
        private static readonly ArenaBoundsSpec TopBounds = ArenaBoundsSpec.Rect(new Vector2(80f, -222f), 29.5f, 14.5f);

        private bool _sawBoss;

        public CLL1Brionac4thLegionHelldiverModule()
            : base(BottomBounds)
        {
            RegisterComponents();
        }

        public static bool IsTopLayer(float y) => y >= LayerSplitY;

        public override void ResetRun()
        {
            _sawBoss = false;
            base.ResetRun();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 0, Bounds = BottomBounds, ElevationY = 230f, IsWalkableNow = true });
            sink.SubmitPlatformIsland(new PlatformIslandSpec { IslandId = 1, Bounds = TopBounds, ElevationY = 249.5f, IsWalkableNow = true });
            base.Emit(in world, sink);
        }

        public override void Update(in EncounterWorldView world)
        {
            SetArenaModifier(10, 20, ArenaModifierOp.ReplaceOuter, IsTopLayer(world.Player.PositionYalms.Y) ? TopBounds : BottomBounds);
            if (!_sawBoss)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    var oid = world.Actors[i].DataId;
                    if (oid == BrionacOid || oid == Helldiver1Oid)
                    {
                        _sawBoss = true;
                        break;
                    }
                }
            }
            base.Update(in world);
        }

        public override bool IsEncounterComplete(in EncounterWorldView world)
        {
            if (!_sawBoss)
                return false;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == SkyArmorOid && !a.IsDead)
                    return false;
                if (a.DataId == BrionacOid && !a.IsDead)
                    return false;
                if (a.DataId == Helldiver1Oid && !a.IsDead)
                    return false;
            }
            return true;
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CastrumLacusLitore/CLL1Brionac4thLegionHelldiver/CLL1Brionac4thLegionHelldiver.cs
            var orbs = new Cll1OrbsAoeComponent(this);
            ActivatePersistentComponent(new Cll1PriorityAndHealthComponent(this));
            ActivatePersistentComponent(orbs);
            ActivatePersistentComponent(new Cll1MagnetismComponent(this));
            ActivatePersistentComponent(new Cll1ChainCannonComponent(this));
            ActivatePersistentComponent(new Cll1WildChargesComponent(this));
            ActivatePersistentComponent(new Cll1InfraredBlastComponent(this));
            ActivatePersistentComponent(new Cll1LayerAoeComponent(this, 20984u, HazardShape.Circle, 6f, 0f, isTop: false, isChargeRect: false));
            ActivatePersistentComponent(new Cll1LayerAoeComponent(this, 20982u, HazardShape.Rect, 20f, 3f, isTop: false, isChargeRect: true));
            ActivatePersistentComponent(new Cll1LayerAoeComponent(this, 20943u, HazardShape.Cone, 47f, 1.134464f, isTop: true, isChargeRect: false));
            ActivatePersistentComponent(new Cll1LayerAoeComponent(this, 20942u, HazardShape.Cone, 47f, 1.134464f, isTop: true, isChargeRect: false));
            ActivatePersistentComponent(new Cll1LayerAoeComponent(this, 20955u, HazardShape.Rect, 40f, 5f, isTop: true, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20991u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20989u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 21445u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20957u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }
    }

    private sealed class Cll1PriorityAndHealthComponent : EncounterComponent
    {
        public Cll1PriorityAndHealthComponent(EncounterModule module) : base(module) { }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var isTop = CLL1Brionac4thLegionHelldiverModule.IsTopLayer(world.Player.PositionYalms.Y);
            var brionacHp = 1f;
            var helldiverHp = 1f;
            var tunnelHp = 1f;
            var hasBrionac = false;
            var hasHelldiver = false;
            var hasTunnel = false;

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.MaxHp == 0u)
                    continue;
                if (a.DataId == CLL1Brionac4thLegionHelldiverModule.BrionacOid)
                {
                    brionacHp = (float)a.CurrentHp / a.MaxHp;
                    hasBrionac = true;
                }
                else if (a.DataId == CLL1Brionac4thLegionHelldiverModule.Helldiver1Oid)
                {
                    helldiverHp = (float)a.CurrentHp / a.MaxHp;
                    hasHelldiver = true;
                }
                else if (a.DataId == CLL1Brionac4thLegionHelldiverModule.TunnelArmorOid)
                {
                    tunnelHp = (float)a.CurrentHp / a.MaxHp;
                    hasTunnel = true;
                }
            }

            // Expose top/bottom HP balance status via zero-alloc radar hints.
            if (hasBrionac && hasHelldiver)
            {
                if (brionacHp <= 0.2f && brionacHp - helldiverHp < -0.1f)
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0xC1110001u,
                        Kind = RadarMarkerKind.TextHint,
                        PosXZ = new Vector2(80f, -222f),
                        Label = "hold_top_hp"
                    });
                }
                if (helldiverHp <= 0.2f && helldiverHp - brionacHp < -0.1f && (!hasTunnel || tunnelHp > 0.1f))
                {
                    sink.SubmitRadarMarker(new RadarMarkerSpec
                    {
                        Id = 0xC1110002u,
                        Kind = RadarMarkerKind.TextHint,
                        PosXZ = new Vector2(80f, -179.4f),
                        Label = "hold_bottom_hp"
                    });
                }
            }

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (!a.IsAlive || !a.IsTargetable || !a.IsHostile)
                    continue;

                var oid = a.DataId;
                if (isTop)
                {
                    if (oid == CLL1Brionac4thLegionHelldiverModule.MagitekCoreOid)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = oid,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 10,
                            ReasonCode = "cll1_core"
                        });
                    }
                    else if (oid == CLL1Brionac4thLegionHelldiverModule.BrionacOid && hasHelldiver && brionacHp <= 0.2f && brionacHp - helldiverHp < -0.1f)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = oid,
                            Kind = PriorityTargetKind.Forbidden,
                            Priority = 100,
                            ReasonCode = "cll1_wait_bottom_hp"
                        });
                    }
                    else if (oid == CLL1Brionac4thLegionHelldiverModule.SkyArmorOid && CLL1Brionac4thLegionHelldiverModule.IsTopLayer(a.PositionYalms.Y))
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = oid,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 5,
                            ReasonCode = "cll1_skyarmor"
                        });
                    }
                    else if (oid != CLL1Brionac4thLegionHelldiverModule.BrionacOid)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = oid,
                            Kind = PriorityTargetKind.Forbidden,
                            Priority = 100,
                            ReasonCode = "cll1_other_layer"
                        });
                    }
                }
                else
                {
                    if (oid == CLL1Brionac4thLegionHelldiverModule.Helldiver3Oid)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = oid,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 10,
                            ReasonCode = "cll1_helldiver3"
                        });
                    }
                    else if (oid == CLL1Brionac4thLegionHelldiverModule.Helldiver1Oid && hasBrionac && helldiverHp <= 0.2f && helldiverHp - brionacHp < -0.1f && (!hasTunnel || tunnelHp > 0.1f))
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = oid,
                            Kind = PriorityTargetKind.Forbidden,
                            Priority = 100,
                            ReasonCode = "cll1_wait_top_hp"
                        });
                    }
                    else if (oid == CLL1Brionac4thLegionHelldiverModule.SkyArmorOid && !CLL1Brionac4thLegionHelldiverModule.IsTopLayer(a.PositionYalms.Y))
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = oid,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 5,
                            ReasonCode = "cll1_skyarmor"
                        });
                    }
                    else if (oid != CLL1Brionac4thLegionHelldiverModule.Helldiver1Oid)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = oid,
                            Kind = PriorityTargetKind.Forbidden,
                            Priority = 100,
                            ReasonCode = "cll1_other_layer"
                        });
                    }
                }
            }
        }
    }

    private sealed class Cll1LayerAoeComponent : EncounterComponent
    {
        private const int MaxCasts = 16;
        private struct ActiveCast
        {
            public ulong EntityId;
            public Vector2 OriginXZ;
            public Vector2 EndXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly uint _actionId;
        private readonly HazardShape _shape;
        private readonly float _param1;
        private readonly float _param2;
        private readonly bool _isTop;
        private readonly bool _isChargeRect;
        private readonly ActiveCast[] _casts = new ActiveCast[MaxCasts];
        private int _count;

        public Cll1LayerAoeComponent(EncounterModule module, uint actionId, HazardShape shape, float param1, float param2, bool isTop, bool isChargeRect)
            : base(module)
        {
            _actionId = actionId;
            _shape = shape;
            _param1 = param1;
            _param2 = param2;
            _isTop = isTop;
            _isChargeRect = isChargeRect;
        }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(_actionId);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != _actionId || _count >= MaxCasts)
                return;
            _casts[_count++] = new ActiveCast
            {
                EntityId = caster.EntityId,
                OriginXZ = _isChargeRect ? caster.PosXZ : (cast.HasLocation ? cast.LocationXZ : caster.PosXZ),
                EndXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != _actionId)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].EntityId == caster.EntityId)
                {
                    RemoveAt(i);
                    return;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (CLL1Brionac4thLegionHelldiverModule.IsTopLayer(world.Player.PositionYalms.Y) != _isTop)
                return;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var c = ref _casts[i];
                HazardSpec spec;
                if (_isChargeRect)
                {
                    var delta = c.EndXZ - c.OriginXZ;
                    var len = delta.Length();
                    if (len < 0.25f)
                        continue;
                    var facing = MathF.Atan2(delta.X, delta.Y);
                    spec = HazardSpec.Rect(c.OriginXZ, facing, len, _param2, c.StartSec, c.EndSec, id: _actionId, actionId: _actionId);
                }
                else
                {
                    spec = _shape switch
                    {
                        HazardShape.Circle => HazardSpec.Circle(c.OriginXZ, _param1, c.StartSec, c.EndSec, id: _actionId, actionId: _actionId),
                        HazardShape.Cone => HazardSpec.Cone(c.OriginXZ, c.FacingRad, _param1, _param2, c.StartSec, c.EndSec, id: _actionId, actionId: _actionId),
                        HazardShape.Rect => HazardSpec.Rect(c.OriginXZ, c.FacingRad, _param1, _param2, c.StartSec, c.EndSec, id: _actionId, actionId: _actionId),
                        _ => HazardSpec.Circle(c.OriginXZ, _param1, c.StartSec, c.EndSec, id: _actionId, actionId: _actionId)
                    };
                }
                sink.SubmitHazard(in spec);
            }
        }

        private void RemoveAt(int idx)
        {
            var rem = _count - idx - 1;
            if (rem > 0)
                Array.Copy(_casts, idx + 1, _casts, idx, rem);
            _casts[--_count] = default;
        }
    }

    private sealed class Cll1ChainCannonComponent : EncounterComponent
    {
        private const uint FirstActionId = 20985u;
        private const uint RepeatActionId = 20986u;
        private const int MaxLines = 8;

        private struct CannonLine
        {
            public uint HazardId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
            public int Casts;
        }

        private readonly CannonLine[] _lines = new CannonLine[MaxLines];
        private int _count;
        private uint _sequence;

        public Cll1ChainCannonComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _sequence = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(FirstActionId);
            sink.RegisterOwnedActionId(RepeatActionId);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != FirstActionId || _count >= MaxLines)
                return;
            _lines[_count++] = new CannonLine
            {
                HazardId = HazardSpec.InstanceId(FirstActionId, ++_sequence),
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 2.5f,
                Casts = 0
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != FirstActionId && cast.ActionId != RepeatActionId)
                return;
            var pos = caster.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_lines[i].OriginXZ, pos) <= 0.25f)
                {
                    _lines[i].Casts++;
                    _lines[i].EndSec = nowSec + 0.8f;
                    if (_lines[i].Casts >= 7)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0)
                            Array.Copy(_lines, i + 1, _lines, i, rem);
                        _lines[--_count] = default;
                    }
                    break;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (CLL1Brionac4thLegionHelldiverModule.IsTopLayer(world.Player.PositionYalms.Y))
                return;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var l = ref _lines[i];
                var spec = HazardSpec.Rect(l.OriginXZ, l.FacingRad, 60f, 2.5f, l.StartSec, l.EndSec, id: l.HazardId, actionId: FirstActionId);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class Cll1OrbsAoeComponent : EncounterComponent
    {
        private const uint EnergyGenerationAid = 20944u;
        private const uint MagitekMagnetismAid = 20949u;
        private const uint PolarMagnetismAid = 20953u;
        private const uint FalseThunder1Aid = 20943u;
        private const uint FalseThunder2Aid = 20942u;
        private const uint PoleShiftVisualAid = 20947u;
        private const uint LightburstAid = 20945u;
        private const uint ShadowBurstAid = 20946u;
        private const int MaxOrbs = 8;

        private struct OrbEntry
        {
            public uint Sequence;
            public Vector2 PosXZ;
            public bool IsDonut;
            public float ActivationSec;
        }

        private readonly OrbEntry[] _pending = new OrbEntry[MaxOrbs];
        private int _pendingCount;
        private readonly OrbEntry[] _active = new OrbEntry[MaxOrbs];
        private int _activeCount;
        private uint _sequence;
        private int _energyGenCount;

        public Cll1OrbsAoeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _pendingCount = 0;
            _activeCount = 0;
            _sequence = 0;
            _energyGenCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(LightburstAid);
            sink.RegisterOwnedActionId(ShadowBurstAid);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            bool isDonut;
            if (actor.DataId == CLL1Brionac4thLegionHelldiverModule.LightsphereOid)
                isDonut = true;
            else if (actor.DataId == CLL1Brionac4thLegionHelldiverModule.ShadowsphereOid)
                isDonut = false;
            else
                return;

            if (_energyGenCount > 2)
            {
                if (_pendingCount < MaxOrbs)
                    _pending[_pendingCount++] = new OrbEntry { PosXZ = actor.PosXZ, IsDonut = isDonut };
            }
            else if (_activeCount < MaxOrbs)
            {
                _active[_activeCount++] = new OrbEntry { Sequence = ++_sequence, PosXZ = actor.PosXZ, IsDonut = isDonut, ActivationSec = nowSec + 11f };
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == EnergyGenerationAid)
            {
                _energyGenCount++;
            }
            else if (cast.ActionId == MagitekMagnetismAid || cast.ActionId == PolarMagnetismAid || cast.ActionId == FalseThunder1Aid || cast.ActionId == FalseThunder2Aid)
            {
                FlushPending(nowSec + 11f, swap: false);
            }
            else if (cast.ActionId == PoleShiftVisualAid)
            {
                FlushPending(nowSec + 11.9f, swap: true);
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == LightburstAid || cast.ActionId == ShadowBurstAid)
            {
                _activeCount = 0;
                _pendingCount = 0;
            }
        }

        private void FlushPending(float activationSec, bool swap)
        {
            for (var i = 0; i < _pendingCount && _activeCount < MaxOrbs; i++)
            {
                var p = _pending[i];
                _active[_activeCount++] = new OrbEntry
                {
                    Sequence = ++_sequence,
                    PosXZ = p.PosXZ,
                    IsDonut = swap ? !p.IsDonut : p.IsDonut,
                    ActivationSec = activationSec
                };
            }
            _pendingCount = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!CLL1Brionac4thLegionHelldiverModule.IsTopLayer(world.Player.PositionYalms.Y))
                return;

            for (var i = 0; i < _activeCount; i++)
            {
                ref readonly var o = ref _active[i];
                var spec = o.IsDonut
                    ? HazardSpec.Donut(o.PosXZ, 5f, 20f, world.NowSec, o.ActivationSec, id: HazardSpec.InstanceId(LightburstAid, o.Sequence), actionId: LightburstAid)
                    : HazardSpec.Circle(o.PosXZ, 12f, world.NowSec, o.ActivationSec, id: HazardSpec.InstanceId(ShadowBurstAid, o.Sequence), actionId: ShadowBurstAid);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class Cll1MagnetismComponent : EncounterComponent
    {
        private const uint IconPlayerPlus = 231u;
        private const uint IconPlayerMinus = 232u;
        private const uint IconOrbPlus = 162u;
        private const uint IconOrbMinus = 163u;
        private const uint TetherPoleShift = 21u;
        private const uint TetherMagnetism = 124u;
        private const uint CastKnockback = 20952u;
        private const uint CastPull = 20950u;
        private const int MaxOrbs = 8;
        private const int MaxLinks = 16;

        private struct OrbData
        {
            public ulong EntityId;
            public Vector2 PosXZ;
            public byte Pole;
        }

        private struct LinkData
        {
            public ulong PlayerId;
            public ulong OrbId;
        }

        private readonly OrbData[] _orbs = new OrbData[MaxOrbs];
        private int _orbCount;
        private readonly LinkData[] _links = new LinkData[MaxLinks];
        private int _linkCount;
        private readonly ulong[] _playerIds = new ulong[8];
        private readonly byte[] _playerPoles = new byte[8];
        private int _playerCount;
        private float _activationSec;

        public Cll1MagnetismComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _orbCount = 0;
            _linkCount = 0;
            _playerCount = 0;
            _activationSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconPlayerPlus);
            sink.RegisterOwnedHeadmarkerId(IconPlayerMinus);
            sink.RegisterOwnedHeadmarkerId(IconOrbPlus);
            sink.RegisterOwnedHeadmarkerId(IconOrbMinus);
            sink.RegisterOwnedTetherId(TetherPoleShift);
            sink.RegisterOwnedTetherId(TetherMagnetism);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if ((actor.DataId == CLL1Brionac4thLegionHelldiverModule.LightsphereOid || actor.DataId == CLL1Brionac4thLegionHelldiverModule.ShadowsphereOid) && _orbCount < MaxOrbs)
                _orbs[_orbCount++] = new OrbData { EntityId = actor.EntityId, PosXZ = actor.PosXZ, Pole = 0 };
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId == IconOrbPlus || iconId == IconOrbMinus)
            {
                var pole = iconId == IconOrbPlus ? (byte)1 : (byte)2;
                for (var i = 0; i < _orbCount; i++)
                {
                    if (_orbs[i].EntityId == actor.EntityId)
                    {
                        _orbs[i].Pole = pole;
                        if (_activationSec <= 0f)
                            _activationSec = nowSec + 8.2f;
                        return;
                    }
                }
            }
            else if (iconId == IconPlayerPlus || iconId == IconPlayerMinus)
            {
                var pole = iconId == IconPlayerPlus ? (byte)1 : (byte)2;
                SetPlayerPole(targetEntityId != 0UL ? targetEntityId : actor.EntityId, pole);
                if (_activationSec <= 0f)
                    _activationSec = nowSec + 8.2f;
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId == TetherMagnetism && _linkCount < MaxLinks)
            {
                _links[_linkCount++] = new LinkData { PlayerId = source.EntityId, OrbId = tether.TargetEntityId };
                if (_activationSec <= 0f)
                    _activationSec = nowSec + 8.2f;
            }
            else if (tether.TetherId == TetherPoleShift)
            {
                var aIdx = FindOrbIndex(source.EntityId);
                var bIdx = FindOrbIndex(tether.TargetEntityId);
                if (aIdx >= 0 && bIdx >= 0)
                {
                    var tmp = _orbs[aIdx].PosXZ;
                    _orbs[aIdx].PosXZ = _orbs[bIdx].PosXZ;
                    _orbs[bIdx].PosXZ = tmp;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == CastKnockback || cast.ActionId == CastPull)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!CLL1Brionac4thLegionHelldiverModule.IsTopLayer(world.Player.PositionYalms.Y) || _linkCount == 0 || _activationSec <= 0f)
                return;

            var playerId = world.Player.EntityId;
            var playerPole = GetPlayerPole(playerId);
            if (playerPole == 0)
                return;

            for (var i = 0; i < _linkCount; i++)
            {
                if (_links[i].PlayerId != playerId)
                    continue;
                var oIdx = FindOrbIndex(_links[i].OrbId);
                if (oIdx < 0 || _orbs[oIdx].Pole == 0)
                    continue;

                var orbPos = _orbs[oIdx].PosXZ;
                var isKnockback = _orbs[oIdx].Pole == playerPole;
                var playerMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;

                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = orbPos,
                    DistanceYalms = isKnockback ? 30f : -30f,
                    StartSec = world.NowSec,
                    EndSec = _activationSec,
                    IsRadial = true,
                    ImmuneCanNegate = false,
                    TargetPartyMask = playerMask
                });

                // Position opposite side for knockback or close to orb for pull.
                var target = isKnockback
                    ? (orbPos.X > 90f ? new Vector2(63f, -222f) : new Vector2(97f, -222f))
                    : orbPos;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = target,
                    RadiusYalms = isKnockback ? 5f : 12f,
                    TargetPartyMask = playerMask,
                    Weight = 1.5f,
                    StartSec = world.NowSec,
                    EndSec = _activationSec,
                    IsMandatory = true
                });
                return;
            }
        }

        private int FindOrbIndex(ulong id)
        {
            for (var i = 0; i < _orbCount; i++)
            {
                if (_orbs[i].EntityId == id)
                    return i;
            }
            return -1;
        }

        private void SetPlayerPole(ulong id, byte pole)
        {
            for (var i = 0; i < _playerCount; i++)
            {
                if (_playerIds[i] == id)
                {
                    _playerPoles[i] = pole;
                    return;
                }
            }
            if (_playerCount < _playerIds.Length)
            {
                _playerIds[_playerCount] = id;
                _playerPoles[_playerCount] = pole;
                _playerCount++;
            }
        }

        private byte GetPlayerPole(ulong id)
        {
            for (var i = 0; i < _playerCount; i++)
            {
                if (_playerIds[i] == id)
                    return _playerPoles[i];
            }
            return 0;
        }
    }

    private sealed class Cll1WildChargesComponent : EncounterComponent
    {
        private const uint LinearDiveAid = 20971u;
        private const uint DiveFormationAid = 20977u;
        private const int MaxCharges = 6;

        private struct ChargeEntry
        {
            public ulong CasterId;
            public Vector2 StartXZ;
            public Vector2 EndXZ;
            public float HalfWidth;
            public float EndSec;
        }

        private readonly ChargeEntry[] _charges = new ChargeEntry[MaxCharges];
        private int _count;

        public Cll1WildChargesComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(LinearDiveAid);
            sink.RegisterOwnedActionId(DiveFormationAid);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            float halfWidth;
            if (cast.ActionId == LinearDiveAid)
                halfWidth = 3f;
            else if (cast.ActionId == DiveFormationAid)
                halfWidth = 5f;
            else
                return;

            if (_count < MaxCharges)
            {
                _charges[_count++] = new ChargeEntry
                {
                    CasterId = caster.EntityId,
                    StartXZ = caster.PosXZ,
                    EndXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    HalfWidth = halfWidth,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != LinearDiveAid && cast.ActionId != DiveFormationAid)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_charges[i].CasterId == caster.EntityId)
                {
                    var rem = _count - i - 1;
                    if (rem > 0)
                        Array.Copy(_charges, i + 1, _charges, i, rem);
                    _charges[--_count] = default;
                    return;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (CLL1Brionac4thLegionHelldiverModule.IsTopLayer(world.Player.PositionYalms.Y) || _count == 0)
                return;

            ref readonly var c = ref _charges[0];
            var mid = (c.StartXZ + c.EndXZ) * 0.5f;
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.SoakDisk,
                TargetXZ = mid,
                RadiusYalms = c.HalfWidth,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                Weight = 1.6f,
                StartSec = world.NowSec,
                EndSec = c.EndSec,
                IsMandatory = true
            });
        }
    }

    private sealed class Cll1InfraredBlastComponent : EncounterComponent
    {
        private const uint ActionId = 20974u;
        private const uint TetherId = 121u;
        private const uint FireResDownStatusId = 1255u;
        private const int MaxTethers = 4;

        private struct TetherEntry
        {
            public ulong SourceId;
            public ulong TargetId;
        }

        private readonly TetherEntry[] _tethers = new TetherEntry[MaxTethers];
        private int _count;
        private float _activationSec;

        public Cll1InfraredBlastComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _activationSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(ActionId);
            sink.RegisterOwnedTetherId(TetherId);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherId || _count >= MaxTethers)
                return;
            _tethers[_count++] = new TetherEntry { SourceId = source.EntityId, TargetId = tether.TargetEntityId };
            if (_activationSec <= 0f)
                _activationSec = nowSec + 3.7f;
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherId)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_tethers[i].SourceId == source.EntityId)
                {
                    var rem = _count - i - 1;
                    if (rem > 0)
                        Array.Copy(_tethers, i + 1, _tethers, i, rem);
                    _tethers[--_count] = default;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == ActionId)
                Reset();
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (CLL1Brionac4thLegionHelldiverModule.IsTopLayer(world.Player.PositionYalms.Y) || _count == 0)
                return;

            if (world.HasStatus(world.Player.EntityId, FireResDownStatusId))
                return;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var t = ref _tethers[i];
                if (!world.TryFindActor(t.SourceId, out var src) || !world.TryFindActor(t.TargetId, out var dst))
                    continue;
                // Only intercept tethers still attached to TunnelArmor or already on the player.
                if (dst.DataId != CLL1Brionac4thLegionHelldiverModule.TunnelArmorOid && dst.EntityId != world.Player.EntityId)
                    continue;

                var dir = src.PosXZ - dst.PosXZ;
                var len = dir.Length();
                if (len < 0.25f)
                    continue;
                dir /= len;
                var intercept = dst.PosXZ + dir * (dst.HitboxRadius + 2.5f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = intercept,
                    RadiusYalms = 1.5f,
                    TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8,
                    Weight = 1.4f,
                    StartSec = world.NowSec,
                    EndSec = _activationSec,
                    IsMandatory = false
                });
                return;
            }
        }
    }

    private sealed class CLL3AdrammelechModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(80f, -606f);
        private static readonly ArenaBoundsSpec InitialBounds = ArenaBoundsSpec.Circle(ArenaCenter, 29.5f);
        private static readonly ArenaBoundsSpec ShrunkBounds = ArenaBoundsSpec.Circle(ArenaCenter, 25f);

        public CLL3AdrammelechModule()
            : base(InitialBounds)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CastrumLacusLitore/CLL3Adrammelech/CLL3Adrammelech.cs
            ActivatePersistentComponent(new Cll3PriorityComponent(this));
            ActivatePersistentComponent(new Cll3ArenaChangeComponent(this, ArenaCenter, ShrunkBounds));
            ActivatePersistentComponent(new Cll3StoneIvComponent(this));
            ActivatePersistentComponent(new Cll3FireIvComponent(this));
            ActivatePersistentComponent(new Cll3BlizzardIvComponent(this));
            ActivatePersistentComponent(new Cll3WaterIvComponent(this, 20556u));
            ActivatePersistentComponent(new Cll3WaterIvComponent(this, 20356u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6.5f, entityDataId: 11785u, dropActionId: 0u));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20352u, HazardShape.Donut, 30f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20358u, HazardShape.Donut, 30f, 15f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20351u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20357u, HazardShape.Circle, 18f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20365u, HazardShape.Rect, 20f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20558u, HazardShape.Rect, 20f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20559u, HazardShape.Rect, 20f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20560u, HazardShape.Rect, 20f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20561u, HazardShape.Rect, 20f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20562u, HazardShape.Rect, 20f, 1.5f, 0f, AoeOriginSource.SourceActor, isChargeRect: true));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20366u, HazardShape.Circle, 35f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20363u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 20368u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20373u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20374u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class Cll3PriorityComponent : EncounterComponent
    {
        private const uint ArcaneSphereOid = 0x2E0Eu;
        public Cll3PriorityComponent(EncounterModule module) : base(module) { }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (!a.IsAlive || !a.IsTargetable || !a.IsHostile)
                    continue;
                if (a.DataId == ArcaneSphereOid)
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = a.EntityId,
                        DataId = a.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 10,
                        ReasonCode = "cll3_arcane_sphere"
                    });
                }
            }
        }
    }

    private sealed class Cll3ArenaChangeComponent : EncounterComponent
    {
        private const uint HolyIvAid = 20374u;
        private const uint DeathwallOid = 0x1EB037u;
        private readonly Vector2 _center;
        private readonly ArenaBoundsSpec _shrunk;
        private bool _warning;
        private bool _shrunkActive;
        private float _activationSec;

        public Cll3ArenaChangeComponent(EncounterModule module, Vector2 center, ArenaBoundsSpec shrunk) : base(module)
        {
            _center = center;
            _shrunk = shrunk;
        }

        public override void Reset()
        {
            _warning = false;
            _shrunkActive = false;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == HolyIvAid && !_shrunkActive)
            {
                _warning = true;
                _activationSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f) + 1.2f;
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == DeathwallOid)
            {
                _shrunkActive = true;
                _warning = false;
                Module.SetArenaModifier(11, 21, ArenaModifierOp.ReplaceOuter, _shrunk);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_warning && !_shrunkActive)
            {
                var spec = HazardSpec.Donut(_center, 25f, 30f, world.NowSec, _activationSec, id: HolyIvAid, actionId: HolyIvAid);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class Cll3StoneIvComponent : EncounterComponent
    {
        private const uint S1 = 20353u, S2 = 20354u, S3 = 20355u, S4 = 20359u, S5 = 20360u, S6 = 20361u;
        private const int MaxSeq = 4;
        private struct Seq { public uint Sequence; public Vector2 CenterXZ; public int Step; public float NextHitSec; }
        private readonly Seq[] _seqs = new Seq[MaxSeq];
        private int _count;
        private uint _sequence;

        public Cll3StoneIvComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _sequence = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(S1); sink.RegisterOwnedActionId(S2); sink.RegisterOwnedActionId(S3);
            sink.RegisterOwnedActionId(S4); sink.RegisterOwnedActionId(S5); sink.RegisterOwnedActionId(S6);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if ((cast.ActionId == S1 || cast.ActionId == S4) && _count < MaxSeq)
            {
                _seqs[_count++] = new Seq
                {
                    Sequence = ++_sequence,
                    CenterXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    Step = 0,
                    NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.5f
                };
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var order = cast.ActionId switch
            {
                S1 or S4 => 0,
                S2 or S5 => 1,
                S3 or S6 => 2,
                _ => -1
            };
            if (order < 0)
                return;

            var loc = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_seqs[i].Step == order && Vector2.DistanceSquared(_seqs[i].CenterXZ, loc) <= 1f)
                {
                    _seqs[i].Step++;
                    _seqs[i].NextHitSec = nowSec + 2f;
                    if (_seqs[i].Step >= 3)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0)
                            Array.Copy(_seqs, i + 1, _seqs, i, rem);
                        _seqs[--_count] = default;
                    }
                    return;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var s = ref _seqs[i];
                var spec = s.Step switch
                {
                    0 => HazardSpec.Circle(s.CenterXZ, 10f, world.NowSec, s.NextHitSec, id: HazardSpec.InstanceId(S1, s.Sequence), actionId: S1),
                    1 => HazardSpec.Donut(s.CenterXZ, 10f, 20f, world.NowSec, s.NextHitSec, id: HazardSpec.InstanceId(S2, s.Sequence), actionId: S2),
                    _ => HazardSpec.Donut(s.CenterXZ, 20f, 30f, world.NowSec, s.NextHitSec, id: HazardSpec.InstanceId(S3, s.Sequence), actionId: S3)
                };
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class Cll3FireIvComponent : EncounterComponent
    {
        private const uint FireIv1Aid = 21596u;
        private const uint FireIv3Aid = 20554u;
        private const uint PyreticStatusId = 960u;
        private bool _active;
        private float _startSec;
        private float _endSec;

        public Cll3FireIvComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(FireIv1Aid);
            sink.RegisterOwnedActionId(FireIv3Aid);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == FireIv1Aid || cast.ActionId == FireIv3Aid)
            {
                _active = true;
                _startSec = nowSec;
                _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.5f;
            }
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsLocalPlayer && status.StatusId == PyreticStatusId)
            {
                _active = true;
                _startSec = nowSec;
                _endSec = nowSec + MathF.Max(0.5f, status.RemainingSec);
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsLocalPlayer && status.StatusId == PyreticStatusId)
                _active = false;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec + 0.5f && !world.HasStatus(world.Player.EntityId, PyreticStatusId))
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Pyretic,
                OriginXZ = world.Player.PosXZ,
                StartSec = _startSec,
                EndSec = _endSec,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
        }
    }

    private sealed class Cll3BlizzardIvComponent : EncounterComponent
    {
        private const uint BlizzardIv1Aid = 21595u;
        private const uint BlizzardIv3Aid = 20555u;
        private bool _active;
        private float _startSec;
        private float _endSec;

        public Cll3BlizzardIvComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(BlizzardIv1Aid);
            sink.RegisterOwnedActionId(BlizzardIv3Aid);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == BlizzardIv1Aid || cast.ActionId == BlizzardIv3Aid)
            {
                _active = true;
                _startSec = nowSec;
                _endSec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.5f) + 2f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_active && world.NowSec > _endSec)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Freezing,
                OriginXZ = world.Player.PosXZ,
                StartSec = _startSec,
                EndSec = _endSec,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
        }
    }

    private sealed class Cll3WaterIvComponent : EncounterComponent
    {
        private readonly uint _actionId;
        private bool _active;
        private Vector2 _originXZ;
        private float _startSec;
        private float _endSec;

        public Cll3WaterIvComponent(EncounterModule module, uint actionId) : base(module) => _actionId = actionId;

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(_actionId);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != _actionId)
                return;
            _active = true;
            _originXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 6.5f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == _actionId)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active)
                return;
            var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Knockback,
                OriginXZ = _originXZ,
                DistanceYalms = 12f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsRadial = true,
                ImmuneCanNegate = true,
                TargetPartyMask = mask
            });
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = _originXZ,
                RadiusYalms = 13f,
                TargetPartyMask = mask,
                Weight = 1.4f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsMandatory = false
            });
        }
    }

    private sealed class CLL4DawonModule : EncounterModule
    {
        public const uint DawonOid = 0x2EBDu;
        public const uint LyonOid = 0x2EBBu;
        public const float LayerSplitY = 256.6f;

        private static readonly Vector2 BottomCenter = new(80f, -813f);
        private static readonly Vector2 TopCenter = new(80f, -874f);
        private static readonly ArenaBoundsSpec BottomInitial = ArenaBoundsSpec.Circle(BottomCenter, 34.5f);
        private static readonly ArenaBoundsSpec BottomShrunk = ArenaBoundsSpec.Circle(BottomCenter, 30f);
        private static readonly ArenaBoundsSpec TopInitial = ArenaBoundsSpec.Circle(TopCenter, 24.5f);
        private static readonly ArenaBoundsSpec TopShrunk = ArenaBoundsSpec.Circle(TopCenter, 20f);

        private Cll4ArenaChangesComponent? _arenaChanges;

        public CLL4DawonModule()
            : base(BottomInitial)
        {
            RegisterComponents();
        }

        public static bool IsTopLayer(float y) => y >= LayerSplitY;

        public override void Update(in EncounterWorldView world)
        {
            var isTop = IsTopLayer(world.Player.PositionYalms.Y);
            if (_arenaChanges is not null)
            {
                SetArenaModifier(12, 22, ArenaModifierOp.ReplaceOuter, isTop
                    ? (_arenaChanges.LyonShrunk ? TopShrunk : TopInitial)
                    : (_arenaChanges.DawonShrunk ? BottomShrunk : BottomInitial));
            }
            base.Update(in world);
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: Shadowbringers/Foray/CastrumLacusLitore/CLL4Dawon/CLL3Dawon.cs
            _arenaChanges = new Cll4ArenaChangesComponent(this, BottomCenter, TopCenter);
            ActivatePersistentComponent(new Cll4PriorityComponent(this));
            ActivatePersistentComponent(_arenaChanges);
            ActivatePersistentComponent(new Cll4WindsPeakComponent(this));
            ActivatePersistentComponent(new Cll4NaturesPulseComponent(this));
            ActivatePersistentComponent(new Cll4NaturesBloodComponent(this));
            ActivatePersistentComponent(new Cll4ObeyComponent(this));
            ActivatePersistentComponent(new Cll4VerdantScarletPlumeComponent(this));
            ActivatePersistentComponent(new Cll4LeftRightHammerComponent(this));
            ActivatePersistentComponent(new Cll4LayerGazeComponent(this, 20846u, isTop: true));
            ActivatePersistentComponent(new Cll4LayerAoeComponent(this, 20851u, HazardShape.Cone, 40f, 1.5707963f, isTop: true));
            ActivatePersistentComponent(new Cll4LayerAoeComponent(this, 20871u, HazardShape.Cone, 25f, 0.5235988f, isTop: false));
            ActivatePersistentComponent(new Cll4LayerAoeComponent(this, 20872u, HazardShape.Cone, 9f, 0.7853982f, isTop: false));
            ActivatePersistentComponent(new Cll4LayerAoeComponent(this, 20870u, HazardShape.Cone, 25f, 1.0471976f, isTop: false));
            ActivatePersistentComponent(new Cll4LayerAoeComponent(this, 20853u, HazardShape.Circle, 12f, 0f, isTop: false));
            ActivatePersistentComponent(new Cll4LayerAoeComponent(this, 20856u, HazardShape.Donut, 60f, 12f, isTop: false));
            ActivatePersistentComponent(new Cll4LayerAoeComponent(this, 20857u, HazardShape.Cross, 50f, 7f, isTop: false));
            ActivatePersistentComponent(new Cll4LayerAoeComponent(this, 20855u, HazardShape.Cone, 50f, 0.1745329f, isTop: false));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20830u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20852u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 20859u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 20858u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }
    }

    private sealed class Cll4PriorityComponent : EncounterComponent
    {
        public Cll4PriorityComponent(EncounterModule module) : base(module) { }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var isTop = CLL4DawonModule.IsTopLayer(world.Player.PositionYalms.Y);
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (!a.IsAlive || !a.IsTargetable || !a.IsHostile)
                    continue;
                var oid = a.DataId;
                if (isTop)
                {
                    if (oid != CLL4DawonModule.LyonOid)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = oid,
                            Kind = PriorityTargetKind.Forbidden,
                            Priority = 100,
                            ReasonCode = "cll4_other_layer"
                        });
                    }
                    else
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = oid,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 5,
                            ReasonCode = "cll4_lyon"
                        });
                    }
                }
                else
                {
                    if (oid != CLL4DawonModule.DawonOid && oid != CLL4DawonModule.LyonOid)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = oid,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 10,
                            ReasonCode = "cll4_add"
                        });
                    }
                    else if (oid == CLL4DawonModule.DawonOid)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = oid,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 5,
                            ReasonCode = "cll4_dawon"
                        });
                    }
                    else
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = oid,
                            Kind = PriorityTargetKind.Forbidden,
                            Priority = 100,
                            ReasonCode = "cll4_other_layer"
                        });
                    }
                }
            }
        }
    }

    private sealed class Cll4ArenaChangesComponent : EncounterComponent
    {
        private const uint MoltingPlumageAid = 20858u;
        private const uint RagingWindsVisual1Aid = 20836u;
        private const uint DeathwallDawonOid = 0x1EB03Cu;
        private const uint DeathwallLyonOid = 0x1EB02Fu;

        private readonly Vector2 _bottomCenter;
        private readonly Vector2 _topCenter;
        private bool _dawonWarning;
        private float _dawonAct;
        private bool _lyonWarning;
        private float _lyonAct;

        public bool DawonShrunk { get; private set; }
        public bool LyonShrunk { get; private set; }

        public Cll4ArenaChangesComponent(EncounterModule module, Vector2 bottomCenter, Vector2 topCenter) : base(module)
        {
            _bottomCenter = bottomCenter;
            _topCenter = topCenter;
        }

        public override void Reset()
        {
            _dawonWarning = false;
            _lyonWarning = false;
            DawonShrunk = false;
            LyonShrunk = false;
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == MoltingPlumageAid && !DawonShrunk)
            {
                _dawonWarning = true;
                _dawonAct = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f) + 0.2f;
            }
            else if (cast.ActionId == RagingWindsVisual1Aid && !LyonShrunk)
            {
                _lyonWarning = true;
                _lyonAct = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f) + 1.2f;
            }
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == DeathwallDawonOid)
            {
                DawonShrunk = true;
                _dawonWarning = false;
            }
            else if (actor.DataId == DeathwallLyonOid)
            {
                LyonShrunk = true;
                _lyonWarning = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var isTop = CLL4DawonModule.IsTopLayer(world.Player.PositionYalms.Y);
            if (!isTop && _dawonWarning && !DawonShrunk)
            {
                var spec = HazardSpec.Donut(_bottomCenter, 30f, 35f, world.NowSec, _dawonAct, id: MoltingPlumageAid, actionId: MoltingPlumageAid);
                sink.SubmitHazard(in spec);
            }
            else if (isTop && _lyonWarning && !LyonShrunk)
            {
                var spec = HazardSpec.Donut(_topCenter, 20f, 25f, world.NowSec, _lyonAct, id: RagingWindsVisual1Aid, actionId: RagingWindsVisual1Aid);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class Cll4LayerAoeComponent : EncounterComponent
    {
        private const int MaxCasts = 16;
        private struct ActiveCast
        {
            public ulong EntityId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly uint _actionId;
        private readonly HazardShape _shape;
        private readonly float _param1;
        private readonly float _param2;
        private readonly bool _isTop;
        private readonly ActiveCast[] _casts = new ActiveCast[MaxCasts];
        private int _count;

        public Cll4LayerAoeComponent(EncounterModule module, uint actionId, HazardShape shape, float param1, float param2, bool isTop)
            : base(module)
        {
            _actionId = actionId;
            _shape = shape;
            _param1 = param1;
            _param2 = param2;
            _isTop = isTop;
        }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(_actionId);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != _actionId || _count >= MaxCasts)
                return;
            _casts[_count++] = new ActiveCast
            {
                EntityId = caster.EntityId,
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != _actionId)
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].EntityId == caster.EntityId)
                {
                    var rem = _count - i - 1;
                    if (rem > 0)
                        Array.Copy(_casts, i + 1, _casts, i, rem);
                    _casts[--_count] = default;
                    return;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (CLL4DawonModule.IsTopLayer(world.Player.PositionYalms.Y) != _isTop)
                return;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var c = ref _casts[i];
                var spec = _shape switch
                {
                    HazardShape.Donut => HazardSpec.Donut(c.OriginXZ, _param2, _param1, c.StartSec, c.EndSec, id: _actionId, actionId: _actionId),
                    HazardShape.Cross => HazardSpec.Cross(c.OriginXZ, c.FacingRad, _param1, _param2, c.StartSec, c.EndSec, id: _actionId, actionId: _actionId),
                    HazardShape.Cone => HazardSpec.Cone(c.OriginXZ, c.FacingRad, _param1, _param2, c.StartSec, c.EndSec, id: _actionId, actionId: _actionId),
                    _ => HazardSpec.Circle(c.OriginXZ, _param1, c.StartSec, c.EndSec, id: _actionId, actionId: _actionId)
                };
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class Cll4LayerGazeComponent : EncounterComponent
    {
        private readonly uint _actionId;
        private readonly bool _isTop;
        private bool _active;
        private Vector2 _originXZ;
        private float _startSec;
        private float _endSec;

        public Cll4LayerGazeComponent(EncounterModule module, uint actionId, bool isTop) : base(module)
        {
            _actionId = actionId;
            _isTop = isTop;
        }

        public override void Reset() => _active = false;
        public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(_actionId);

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != _actionId)
                return;
            _active = true;
            _originXZ = caster.PosXZ;
            _startSec = nowSec;
            _endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == _actionId)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || CLL4DawonModule.IsTopLayer(world.Player.PositionYalms.Y) != _isTop)
                return;

            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.Gaze,
                OriginXZ = _originXZ,
                StartSec = _startSec,
                EndSec = _endSec,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
        }
    }

    private sealed class Cll4WindsPeakComponent : EncounterComponent
    {
        private const uint WindsPeakAid = 20847u;
        private const uint WindsPeakKbAid = 20848u;
        private bool _aoeActive;
        private Vector2 _aoeOrigin;
        private float _aoeStart;
        private float _aoeEnd;
        private bool _kbActive;
        private Vector2 _kbOrigin;
        private float _kbStart;
        private float _kbEnd;

        public Cll4WindsPeakComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _aoeActive = false;
            _kbActive = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(WindsPeakAid);
            sink.RegisterOwnedActionId(WindsPeakKbAid);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == WindsPeakAid)
            {
                _aoeActive = true;
                _aoeOrigin = caster.PosXZ;
                _aoeStart = nowSec;
                _aoeEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f;
            }
            else if (cast.ActionId == WindsPeakKbAid)
            {
                _kbActive = true;
                _kbOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _kbStart = nowSec;
                _kbEnd = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == WindsPeakAid)
                _aoeActive = false;
            else if (cast.ActionId == WindsPeakKbAid)
                _kbActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!CLL4DawonModule.IsTopLayer(world.Player.PositionYalms.Y))
                return;

            if (_aoeActive)
            {
                var spec = HazardSpec.Circle(_aoeOrigin, 5f, _aoeStart, _aoeEnd, id: WindsPeakAid, actionId: WindsPeakAid);
                sink.SubmitHazard(in spec);
            }
            if (_kbActive)
            {
                var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                sink.SubmitKinematicsOverride(new KinematicsSpec
                {
                    Kind = KinematicsKind.Knockback,
                    OriginXZ = _kbOrigin,
                    DistanceYalms = 10f,
                    StartSec = _kbStart,
                    EndSec = _kbEnd,
                    IsRadial = true,
                    ImmuneCanNegate = true,
                    TargetPartyMask = mask
                });
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = _kbOrigin,
                    RadiusYalms = 10f,
                    TargetPartyMask = mask,
                    Weight = 1.4f,
                    StartSec = _kbStart,
                    EndSec = _kbEnd,
                    IsMandatory = false
                });
            }
        }
    }

    private sealed class Cll4NaturesPulseComponent : EncounterComponent
    {
        private const uint P1 = 20833u, P2 = 20834u, P3 = 20835u;
        private bool _active;
        private int _step;
        private Vector2 _centerXZ;
        private float _nextHitSec;

        public Cll4NaturesPulseComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _active = false;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(P1);
            sink.RegisterOwnedActionId(P2);
            sink.RegisterOwnedActionId(P3);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != P1)
                return;
            _active = true;
            _step = 0;
            _centerXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _nextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 4f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active)
                return;
            var order = cast.ActionId switch { P1 => 0, P2 => 1, P3 => 2, _ => -1 };
            if (order != _step)
                return;
            _step++;
            if (_step >= 3)
                _active = false;
            else
                _nextHitSec = nowSec + 1.5f;
        }

        public override void OnActorUntargetable(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == CLL4DawonModule.LyonOid)
                _active = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || !CLL4DawonModule.IsTopLayer(world.Player.PositionYalms.Y))
                return;
            var spec = _step switch
            {
                0 => HazardSpec.Circle(_centerXZ, 10f, world.NowSec, _nextHitSec, id: P1, actionId: P1),
                1 => HazardSpec.Donut(_centerXZ, 10f, 20f, world.NowSec, _nextHitSec, id: P2, actionId: P2),
                _ => HazardSpec.Donut(_centerXZ, 20f, 30f, world.NowSec, _nextHitSec, id: P3, actionId: P3)
            };
            sink.SubmitHazard(in spec);
        }
    }

    private sealed class Cll4NaturesBloodComponent : EncounterComponent
    {
        private const uint FirstAid = 20831u;
        private const uint RestAid = 20832u;
        private const int MaxLines = 16;

        private struct ExaLine
        {
            public uint WaveId;
            public Vector2 NextPosXZ;
            public Vector2 DirXZ;
            public float NextHitSec;
            public int Remaining;
        }

        private readonly ExaLine[] _lines = new ExaLine[MaxLines];
        private int _count;
        private uint _seq = 1u;

        public Cll4NaturesBloodComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _seq = 1u;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(FirstAid);
            sink.RegisterOwnedActionId(RestAid);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != FirstAid || _count >= MaxLines)
                return;
            _lines[_count++] = new ExaLine
            {
                WaveId = FirstAid ^ (_seq++ * 2654435761u),
                NextPosXZ = caster.PosXZ,
                DirXZ = MechanicsMath.DirectionFromFacing(cast.RotationRad),
                NextHitSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f,
                Remaining = 7
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != FirstAid && cast.ActionId != RestAid)
                return;
            var pos = caster.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                if (Vector2.DistanceSquared(_lines[i].NextPosXZ, pos) <= 1f)
                {
                    _lines[i].Remaining--;
                    if (_lines[i].Remaining <= 0)
                    {
                        var rem = _count - i - 1;
                        if (rem > 0)
                            Array.Copy(_lines, i + 1, _lines, i, rem);
                        _lines[--_count] = default;
                    }
                    else
                    {
                        _lines[i].NextPosXZ = pos + _lines[i].DirXZ * 6f;
                        _lines[i].NextHitSec = nowSec + 1.1f;
                    }
                    return;
                }
            }
        }

        public override void OnActorUntargetable(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == CLL4DawonModule.LyonOid)
                _count = 0;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0 || !CLL4DawonModule.IsTopLayer(world.Player.PositionYalms.Y))
                return;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var l = ref _lines[i];
                sink.SubmitTrailingWave(new TrailingWaveSpec
                {
                    WaveId = l.WaveId,
                    OriginXZ = l.NextPosXZ,
                    DirectionXZ = l.DirXZ,
                    RadiusYalms = 4f,
                    StepDistanceYalms = 6f,
                    IntervalSec = 1.1f,
                    FirstHitAtSec = l.NextHitSec,
                    RemainingSteps = l.Remaining
                });
            }
        }
    }

    private sealed class Cll4ObeyComponent : EncounterComponent
    {
        private const uint FervidJumpOid = 0x1EB03Eu;
        private const uint FrigidJumpOid = 0x1EB03Du;
        private const uint FervidJumpAid = 20864u;
        private const uint FrigidJumpAid = 20863u;
        private const int MaxEntries = 8;

        private struct JumpEntry
        {
            public bool IsCross;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float ActivationSec;
        }

        private readonly JumpEntry[] _entries = new JumpEntry[MaxEntries];
        private int _count;
        private bool _first = true;
        private Vector2 _lastBossPos = new(80f, -813f);

        public Cll4ObeyComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _first = true;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(FervidJumpAid);
            sink.RegisterOwnedActionId(FrigidJumpAid);
        }

        public override void Update(in EncounterWorldView world)
        {
            if (world.HasPrimaryBoss && world.PrimaryBoss.DataId == CLL4DawonModule.DawonOid)
                _lastBossPos = world.PrimaryBoss.PosXZ;
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            bool isCross;
            if (actor.DataId == FervidJumpOid)
                isCross = true;
            else if (actor.DataId == FrigidJumpOid)
                isCross = false;
            else
                return;

            if (_count >= MaxEntries)
                return;

            var pos = actor.PosXZ;
            var prevPos = _count == 0 ? _lastBossPos : _entries[_count - 1].OriginXZ;
            var delta = pos - prevPos;
            var facing = isCross ? MathF.Atan2(delta.X, delta.Y) : 0f;
            var act = _count == 0
                ? nowSec + (_first ? 11.5f : 13.8f)
                : _entries[0].ActivationSec + 5.1f * _count;

            _entries[_count++] = new JumpEntry
            {
                IsCross = isCross,
                OriginXZ = pos,
                FacingRad = facing,
                ActivationSec = act
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count == 0)
                return;
            if (cast.ActionId != FervidJumpAid && cast.ActionId != FrigidJumpAid)
                return;

            var rem = _count - 1;
            if (rem > 0)
                Array.Copy(_entries, 1, _entries, 0, rem);
            _entries[--_count] = default;
            _first = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0 || CLL4DawonModule.IsTopLayer(world.Player.PositionYalms.Y))
                return;
            ref readonly var e = ref _entries[0];
            var spec = e.IsCross
                ? HazardSpec.Cross(e.OriginXZ, e.FacingRad, 50f, 7f, world.NowSec, e.ActivationSec, id: FervidJumpAid, actionId: FervidJumpAid)
                : HazardSpec.Donut(e.OriginXZ, 12f, 60f, world.NowSec, e.ActivationSec, id: FrigidJumpAid, actionId: FrigidJumpAid);
            sink.SubmitHazard(in spec);
        }
    }

    private sealed class Cll4VerdantScarletPlumeComponent : EncounterComponent
    {
        private const uint VerdantOid = 0x2EBEu;
        private const uint ScarletOid = 0x2EBFu;
        private const uint FlutterAid = 20880u;
        private const uint BurnAid = 20865u;
        private const uint ExplosionAid = 20866u;
        private const int MaxPlumes = 16;

        private struct PlumePos
        {
            public uint Sequence;
            public Vector2 PosXZ;
            public bool IsDonut;
            public float ActivationSec;
        }

        private readonly PlumePos[] _plumes = new PlumePos[MaxPlumes];
        private int _count;
        private uint _sequence;
        private bool _first = true;
        private Vector2 _flutterOrigin;
        private float _flutterRot;
        private bool _flutterPending;
        private float _flutterAct;

        public Cll4VerdantScarletPlumeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _sequence = 0;
            _first = true;
            _flutterPending = false;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(BurnAid);
            sink.RegisterOwnedActionId(ExplosionAid);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (!_first || _count >= MaxPlumes)
                return;
            bool isDonut;
            if (actor.DataId == VerdantOid)
                isDonut = true;
            else if (actor.DataId == ScarletOid)
                isDonut = false;
            else
                return;

            _plumes[_count++] = new PlumePos
            {
                Sequence = ++_sequence,
                PosXZ = actor.PosXZ,
                IsDonut = isDonut,
                ActivationSec = nowSec + 10.5f
            };
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != FlutterAid)
                return;
            _flutterPending = true;
            _flutterOrigin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _flutterRot = cast.RotationRad;
            _flutterAct = nowSec + 8.5f;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_flutterPending)
                return;
            _flutterPending = false;
            var dir = MechanicsMath.DirectionFromFacing(_flutterRot);
            var right = new Vector2(dir.Y, -dir.X);
            var shift = dir * 28f;

            for (var i = 0; i < world.Actors.Length && _count < MaxPlumes; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId != VerdantOid && a.DataId != ScarletOid)
                    continue;
                var rel = a.PosXZ - _flutterOrigin;
                var fwd = Vector2.Dot(rel, dir);
                var lat = MathF.Abs(Vector2.Dot(rel, right));
                if (fwd >= 0f && fwd <= 30f && lat <= 15f)
                {
                    _plumes[_count++] = new PlumePos
                    {
                        Sequence = ++_sequence,
                        PosXZ = a.PosXZ + shift,
                        IsDonut = a.DataId == VerdantOid,
                        ActivationSec = _flutterAct
                    };
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == BurnAid || cast.ActionId == ExplosionAid)
            {
                _count = 0;
                _first = false;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0 || CLL4DawonModule.IsTopLayer(world.Player.PositionYalms.Y))
                return;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var p = ref _plumes[i];
                var spec = p.IsDonut
                    ? HazardSpec.Donut(p.PosXZ, 3f, 12f, world.NowSec, p.ActivationSec, id: HazardSpec.InstanceId(ExplosionAid, p.Sequence), actionId: ExplosionAid)
                    : HazardSpec.Circle(p.PosXZ, 10f, world.NowSec, p.ActivationSec, id: HazardSpec.InstanceId(BurnAid, p.Sequence), actionId: BurnAid);
                sink.SubmitHazard(in spec);
            }
        }
    }

    private sealed class Cll4LeftRightHammerComponent : EncounterComponent
    {
        private const uint L1 = 20874u, L2 = 20879u, R1 = 20877u, R2 = 20876u;
        private const int MaxCasts = 8;

        private struct HammerCast
        {
            public ulong EntityId;
            public uint HazardId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float ActivationSec;
        }

        private readonly HammerCast[] _casts = new HammerCast[MaxCasts];
        private int _count;
        private uint _sequence;

        public Cll4LeftRightHammerComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _count = 0;
            _sequence = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(L1);
            sink.RegisterOwnedActionId(L2);
            sink.RegisterOwnedActionId(R1);
            sink.RegisterOwnedActionId(R2);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != L1 && cast.ActionId != L2 && cast.ActionId != R1 && cast.ActionId != R2)
                return;
            if (_count >= MaxCasts)
                return;

            var act = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
            var insertIdx = _count;
            while (insertIdx > 0 && _casts[insertIdx - 1].ActivationSec > act)
            {
                _casts[insertIdx] = _casts[insertIdx - 1];
                insertIdx--;
            }
            _casts[insertIdx] = new HammerCast
            {
                EntityId = caster.EntityId,
                HazardId = HazardSpec.InstanceId(L1, ++_sequence),
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                ActivationSec = act
            };
            _count++;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != L1 && cast.ActionId != L2 && cast.ActionId != R1 && cast.ActionId != R2)
                return;
            for (var i = 0; i < _count; i++)
            {
                if (_casts[i].EntityId == caster.EntityId)
                {
                    var rem = _count - i - 1;
                    if (rem > 0)
                        Array.Copy(_casts, i + 1, _casts, i, rem);
                    _casts[--_count] = default;
                    return;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0 || CLL4DawonModule.IsTopLayer(world.Player.PositionYalms.Y))
                return;

            var deadline = _casts[0].ActivationSec + 1.9f;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var c = ref _casts[i];
                if (c.ActivationSec >= deadline)
                    continue;
                var spec = HazardSpec.Cone(c.OriginXZ, c.FacingRad, 20f, 1.5707963f, world.NowSec, c.ActivationSec, id: c.HazardId, actionId: L1);
                sink.SubmitHazard(in spec);
            }
        }
    }
}
