using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D10hellslid;

/// <summary>
/// Encounter script for 'd10hellslid' (Hells' Lid, Territory 742, CFC 284).
/// Verified against FFLogs v2 (Enc 4514), CN Lumina, planmap.lgb, and BMR D10HellsLid.
/// </summary>
public sealed class D10hellslidEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d10hellslid";
    public const uint MapTerritoryId = 742u;

    // Boss & mechanic DataIds (BMR D10HellsLid + FFLogs).
    public const uint OidOtakeMaru = 0x20BCu;
    public const uint OidKamaitachi = 0x20BDu;
    public const uint OidNortherly = 0x20F1u; // 8433
    public const uint OidGale = 0x20F2u;      // 8434
    public const uint OidGenbu = 0x20BFu;
    public const uint OidChelonianGate = 0x2116u;

    // Boss 1 (Otake-maru) IDs.
    public const uint AidHundredTonzeSwing = 10174u;
    public const uint AidTenTonzeSlash = 10175u;
    public const uint AidLiquidCarapace = 10176u;
    public const uint AidDisrobeVisual = 10177u;
    public const uint AidDisrobe = 10178u;
    public const uint AidStoneCudgel = 10179u;
    public const uint AidEruptiveLeap = 10180u;
    public const uint AidVolcanicDebris = 10181u;
    public const uint IconPrey = 1u;

    // Boss 2 (Kamaitachi) IDs.
    public const uint AidTornado = 9342u;
    public const uint AidThePatientBlade = 10183u;
    public const uint AidCirclingWinds = 10184u;
    public const uint AidRollingWinds = 10185u;
    public const uint AidWhisperInTheWind = 10186u;
    public const uint AidReapersGale = 10187u;
    public const uint AidLateHarvest = 10188u;
    public const uint AidWindage = 10189u;
    public const uint AidTheStormsGrip = 10190u;
    public const uint AidReapersGaleVisual = 10599u;
    public const uint TetherLateHarvest = 72u;

    // Boss 3 (Genbu) IDs.
    public const uint AidHellOfWater = 10192u;
    public const uint AidHellOfWaste = 10193u;
    public const uint AidHellOfWasteAoe = 10194u;
    public const uint AidHellOfWaves = 10195u;
    public const uint AidSinisterTide = 10196u;
    public const uint AidDivineCataract = 10199u;
    public const uint AidHellOfWavesVisual = 10878u;
    public const uint IconHellOfWaste = 43u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D10hellslidEncounterScript()
    {
        RegisterBoss(new D101OtakeMaruModule(), [OidOtakeMaru]);
        RegisterBoss(new D102KamaitachiModule(), [OidKamaitachi]);
        RegisterBoss(new D103GenbuModule(), [OidGenbu]);
    }

    private sealed class D101OtakeMaruModule : EncounterModule
    {
        private static readonly Vector2[] ArenaVertices =
        [
            new(-70.35f, 109.84f), new(-76.61f, 109.84f), new(-78.74f, 110.41f), new(-83.23f, 112.32f),
            new(-84.54f, 113.5f), new(-85.57f, 115.58f), new(-87.99f, 118.93f), new(-89.03f, 119.86f),
            new(-90.3f, 124.61f), new(-91.44f, 126.47f), new(-91.88f, 127.89f), new(-92.15f, 131.13f),
            new(-91.86f, 133.32f), new(-90.68f, 134.95f), new(-87.71f, 140.88f), new(-85.01f, 143.33f),
            new(-84.64f, 144f), new(-79.38f, 148.34f), new(-74.36f, 149.41f), new(-66.12f, 149.41f),
            new(-60.49f, 146.79f), new(-57.53f, 144.3f), new(-54.8f, 141.11f), new(-51.35f, 135.68f),
            new(-50.81f, 133.44f), new(-50.98f, 128.55f), new(-51.8f, 124.49f), new(-54.91f, 119.09f),
            new(-55.54f, 117.02f), new(-57.4f, 114.87f), new(-58.97f, 114.28f), new(-64.1f, 110.79f),
            new(-65.87f, 109.83f), new(-68.25f, 109.84f)
        ];

        public D101OtakeMaruModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([ArenaVertices])))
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
            // Source: Stormblood/Dungeon/D10HellsLid/D101OtakeMaru.cs cross-checked with Lumina & FFLogs.
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidVolcanicDebris, HazardShape.Circle, 6f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidDisrobe, HazardShape.Circle, 4f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidTenTonzeSlash, HazardShape.Cone, 45.6f, 0.524f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidHundredTonzeSwing, HazardShape.Circle, 13.6f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new StoneCudgelComponent(this));
            ActivatePersistentComponent(new OtakeMaruVisualOwnershipComponent(this));
        }

        /// <summary>Owns Prey icon (1) and non-AoE / visual Otake-maru actions verified in FFLogs.</summary>
        private sealed class OtakeMaruVisualOwnershipComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconPrey);
                sink.RegisterOwnedActionId(AidLiquidCarapace);
                sink.RegisterOwnedActionId(AidDisrobeVisual);
            }
        }

        /// <summary>Tracks delayed no-cast Stone Cudgel explosions (10179, r=11.6f) seeded by Disrobe (10178).</summary>
        private sealed class StoneCudgelComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxClubs = 12;
            private struct ClubEntry
            {
                public Vector2 OriginXZ;
                public float EndSec;
                public uint Id;
                public bool Imminent;
            }

            private readonly ClubEntry[] _clubs = new ClubEntry[MaxClubs];
            private int _count;
            private uint _nextSeq = 1u;

            public override void Reset()
            {
                _count = 0;
                _nextSeq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidStoneCudgel);
                sink.RegisterOwnedActionId(AidEruptiveLeap);
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidDisrobe || _count >= MaxClubs)
                    return;

                _clubs[_count++] = new ClubEntry
                {
                    OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                    EndSec = nowSec + 8.3f,
                    Id = 101790u + _nextSeq++,
                    Imminent = false
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (_count == 0)
                    return;

                if (cast.ActionId == AidEruptiveLeap)
                {
                    var idx = FindNearest(cast.HasLocation ? cast.LocationXZ : caster.PosXZ, 4f);
                    if (idx < 0)
                        return;

                    _clubs[idx].EndSec = nowSec + 1.1f;
                    _clubs[idx].Imminent = true;
                    for (var i = 0; i < _count; i++)
                    {
                        if (i != idx && !_clubs[i].Imminent)
                            _clubs[i].EndSec = nowSec + 4.9f;
                    }
                }
                else if (cast.ActionId == AidStoneCudgel)
                {
                    var idx = FindNearest(caster.PosXZ, 4f);
                    if (idx >= 0)
                        RemoveAt(idx);
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _clubs[i].EndSec + 4.0f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _clubs[i];
                    var startSec = MathF.Max(world.NowSec, c.EndSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Circle(
                        c.OriginXZ,
                        11.6f,
                        startSec,
                        c.EndSec,
                        id: c.Id,
                        dangerWeight: c.Imminent ? 3.0f : 2.0f,
                        actionId: AidStoneCudgel));
                }
            }

            private int FindNearest(Vector2 posXZ, float maxDistSq)
            {
                var best = -1;
                var bestDist = maxDistSq;
                for (var i = 0; i < _count; i++)
                {
                    var d = Vector2.DistanceSquared(_clubs[i].OriginXZ, posXZ);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = i;
                    }
                }
                return best;
            }

            private void RemoveAt(int idx)
            {
                var last = _count - 1;
                _clubs[idx] = _clubs[last];
                _count = last;
            }
        }
    }

    private sealed class D102KamaitachiModule : EncounterModule
    {
        public D102KamaitachiModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(59f, -120f), 19.5f))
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
            // Source: Stormblood/Dungeon/D10HellsLid/D102Kamaitachi.cs cross-checked with Lumina & FFLogs.
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidTornado, HazardShape.Circle, 6f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidReapersGaleVisual, HazardShape.Circle, 20f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidRollingWinds, HazardShape.Rect, 84.2f, 5f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidCirclingWinds, HazardShape.Donut, 20f, 10f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidThePatientBlade, HazardShape.Cone, 44.2f, 1.571f, originSource: AoeOriginSource.SourceActor, defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidReapersGale, StatusId = 0u, Severity = 3, HintCode = "raidwide" }
            ]));
            ActivatePersistentComponent(new VoidzoneComponent(this, 2f, entityDataId: OidGale, dropActionId: 0u));
            ActivatePersistentComponent(new VoidzoneComponent(this, 4f, entityDataId: OidNortherly, dropActionId: 0u));
            ActivatePersistentComponent(new LateHarvestDashComponent(this));
            ActivatePersistentComponent(new KamaitachiVisualOwnershipComponent(this));
        }

        /// <summary>Registers non-AoE / visual Kamaitachi actions.</summary>
        private sealed class KamaitachiVisualOwnershipComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidWhisperInTheWind);
                sink.RegisterOwnedActionId(AidWindage);
                sink.RegisterOwnedActionId(AidTheStormsGrip);
            }
        }

        /// <summary>Tracks Gale-to-Gale tether 72 dashes (no-cast Late Harvest 10188, width 10 rect).</summary>
        private sealed class LateHarvestDashComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxDashes = 12;
            private struct DashEntry
            {
                public ulong SourceId;
                public ulong TargetId;
                public Vector2 SrcPos;
                public Vector2 DstPos;
                public float EndSec;
                public uint Id;
                public bool Tethered;
            }

            private readonly DashEntry[] _dashes = new DashEntry[MaxDashes];
            private int _count;
            private uint _nextSeq = 1u;

            public override void Reset()
            {
                _count = 0;
                _nextSeq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedTetherId(TetherLateHarvest);
                sink.RegisterOwnedActionId(AidLateHarvest);
            }

            public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != TetherLateHarvest || _count >= MaxDashes)
                    return;

                _dashes[_count++] = new DashEntry
                {
                    SourceId = source.EntityId,
                    TargetId = tether.TargetEntityId,
                    SrcPos = source.PosXZ,
                    DstPos = source.PosXZ,
                    EndSec = nowSec + 6.1f,
                    Id = 101880u + _nextSeq++,
                    Tethered = true
                };
            }

            public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
            {
                if (tether.TetherId != 0u && tether.TetherId != TetherLateHarvest)
                    return;

                for (var i = 0; i < _count; i++)
                {
                    if (_dashes[i].SourceId == source.EntityId && _dashes[i].Tethered)
                    {
                        _dashes[i].SrcPos = source.PosXZ;
                        _dashes[i].EndSec = nowSec + 1.1f;
                        _dashes[i].Tethered = false;
                    }
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != AidLateHarvest || _count == 0)
                    return;

                var best = -1;
                var bestDist = float.MaxValue;
                for (var i = 0; i < _count; i++)
                {
                    var targetPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    var d = Vector2.DistanceSquared(_dashes[i].SrcPos, caster.PosXZ)
                        + Vector2.DistanceSquared(_dashes[i].DstPos, targetPos);
                    if (d < bestDist)
                    {
                        bestDist = d;
                        best = i;
                    }
                }
                if (best >= 0)
                    RemoveAt(best);
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    ref var d = ref _dashes[i];
                    if (d.Tethered)
                    {
                        if (world.TryFindActor(d.SourceId, out var src))
                            d.SrcPos = src.PosXZ;
                        if (world.TryFindActor(d.TargetId, out var tgt))
                            d.DstPos = tgt.PosXZ;
                    }

                    if (world.NowSec > d.EndSec + 4.0f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var d = ref _dashes[i];
                    var diff = d.DstPos - d.SrcPos;
                    var len = diff.Length();
                    if (len <= 0.1f)
                        continue;

                    var facing = MathF.Atan2(diff.X, diff.Y);
                    var startSec = MathF.Max(world.NowSec, d.EndSec - 0.35f);
                    sink.SubmitHazard(HazardSpec.Rect(
                        d.SrcPos,
                        facing,
                        len,
                        5f,
                        startSec,
                        d.EndSec,
                        ownerEntityId: d.SourceId,
                        id: d.Id,
                        dangerWeight: 2.5f,
                        actionId: AidLateHarvest));
                }
            }

            private void RemoveAt(int idx)
            {
                var last = _count - 1;
                _dashes[idx] = _dashes[last];
                _count = last;
            }
        }
    }

    private sealed class D103GenbuModule : EncounterModule
    {
        private static readonly Vector2[] ArenaVertices =
        [
            new(58.15f, -495.005f), new(65.85f, -495.005f), new(69.7f, -488.337f), new(77.4f, -488.337f),
            new(81.25f, -481.668f), new(77.4f, -475f), new(81.25f, -468.332f), new(77.4f, -461.663f),
            new(69.7f, -461.663f), new(65.85f, -454.995f), new(58.15f, -454.995f), new(54.3f, -461.663f),
            new(46.6f, -461.663f), new(42.75f, -468.332f), new(46.6f, -475f), new(42.75f, -481.668f),
            new(46.6f, -488.337f), new(54.3f, -488.337f)
        ];

        public D103GenbuModule()
            : base(ArenaBoundsSpec.FromComplexPolygon(ComplexPolygonArena.Create([ArenaVertices])))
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
            // Source: Stormblood/Dungeon/D10HellsLid/D103Genbu.cs cross-checked with Lumina & FFLogs.
            ActivatePersistentComponent(new SimpleAoeComponent(this, AidHellOfWater, HazardShape.Cross, 50f, 3.5f, originSource: AoeOriginSource.CastLocation, defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidHellOfWaves, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidHellOfWavesVisual, StatusId = 0u, Severity = 3, HintCode = "raidwide" }
            ]));
            ActivatePersistentComponent(new KnockbackComponent(this, AidHellOfWaves, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
            ActivatePersistentComponent(new KnockbackComponent(this, AidHellOfWavesVisual, 10f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAtWall: true));
            ActivatePersistentComponent(new SpreadFromIconComponent(this, IconHellOfWaste, 8f, durationSec: 3.1f, clearActionId: AidHellOfWasteAoe));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [OidChelonianGate], priority: 20, reasonCode: "chelonian_gate"));
            ActivatePersistentComponent(new GenbuVisualOwnershipComponent(this));
        }

        /// <summary>Registers visual/shell Genbu casts verified in FFLogs.</summary>
        private sealed class GenbuVisualOwnershipComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidHellOfWaste);
                sink.RegisterOwnedActionId(AidSinisterTide);
                sink.RegisterOwnedActionId(AidDivineCataract);
            }
        }
    }
}
