using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D07twinning;

/// <summary>
/// Encounter script for 'd07twinning' (The Twinning, Territory 840, CFC 655).
/// Covers all 3 bosses with verified planmap.lgb / BMR arenas, FFLogs headmarkers, and Laser/Bait/Spread components.
/// </summary>
public sealed class D07twinningEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d07twinning";
    public const uint MapTerritoryId = 840u;

    // Boss & mechanic actor DataIds (verified against BMR D07Twinning and CN Lumina / FFLogs).
    public const uint OidAlphaZaghnal = 0x27D1u;
    public const uint OidBetaZaghnal = 0x27D2u;
    public const uint OidIronCage = 0x27D3u;
    public const uint OidChargeVoidzone = 2001141u; // 0x1E88F5

    public const uint OidMithridates = 0x2803u;
    public const uint OidLevinball = 0x2804u;

    public const uint OidTheTycoon = 0x2805u;
    public const uint OidLasers = 0x1EAC39u; // 2010169

    // Boss 1 (Alpha Zaghnal) ActionIds & Headmarker IDs (FFLogs hjJ4HWQKDdbcLr3a#1).
    public const uint AidPounceErrant1 = 15711u;
    public const uint AidBeastRampant = 15712u;
    public const uint AidForlornImpact1 = 15713u;
    public const uint AidBeastPassant = 15714u;
    public const uint AidChargeEradicated = 15715u;
    public const uint AidBeastlyRoar = 15716u;
    public const uint AidAugurium = 15717u;
    public const uint AidForlornImpact2 = 15718u;
    public const uint AidForlornImpact3 = 15719u;
    public const uint AidForlornImpact4 = 15720u;
    public const uint AidPounceErrant2 = 15721u;
    public const uint AidPounceErrant3 = 15722u;
    public const uint AidPounce = 15724u;
    public const uint AidPounceErrant4 = 16842u;

    public const uint IconForlornTarget1 = 50u;
    public const uint IconForlornTarget2 = 51u;
    public const uint IconForlornTarget3 = 52u;
    public const uint IconForlornTarget4 = 53u;
    public const uint IconPounceErrant = 90u;
    public const uint IconChargeEradicated = 93u;

    // Boss 2 (Mithridates) ActionIds & Headmarker IDs.
    public const uint AidLaserbladeVisual = 15851u;
    public const uint AidLaserblade = 15852u;
    public const uint AidThunderBeam = 15853u;
    public const uint AidAllaganThunderVisual = 15854u;
    public const uint AidAllaganThunder = 15855u;
    public const uint AidElectricDischarge = 15856u;
    public const uint IconAllaganThunder = 160u;

    // Boss 3 (The Tycoon) ActionIds & Headmarker IDs.
    public const uint AidDefensiveArray = 15858u;
    public const uint AidMagitekRay = 15859u;
    public const uint AidTemporalFlow = 15861u;
    public const uint AidTemporalParadoxVisual = 15862u;
    public const uint AidTemporalParadox = 15863u;
    public const uint AidMagitekCrossray = 15864u;
    public const uint AidArtificialGravity = 15865u;
    public const uint AidHighGravity = 15866u;
    public const uint AidRailCannon = 15867u;
    public const uint AidHighTensionDischarger = 15868u;
    public const uint AidMagicrystal = 15884u;
    public const uint AidShatteredCrystal = 17306u;
    public const uint IconShatteredCrystal = 169u;

    // Verified arenas from planmap.lgb (MR 7921087 / 7921089 / 7921101) + BMR D07Twinning + FFLogs envelopes.
    public static readonly ArenaBoundsSpec Boss1Arena = ArenaBoundsSpec.Rect(new Vector2(200f, 285f), 19.5f, 19.5f);
    public static readonly ArenaBoundsSpec Boss2Arena = ArenaBoundsSpec.Circle(new Vector2(200f, 68f), 19.5f)
        .WithCutouts([
            ArenaCutout.Rect(new Vector2(200f, 88f), 20f, 1.25f),
            ArenaCutout.Rect(new Vector2(200f, 48f), 20f, 1.25f)
        ]);
    public static readonly ArenaBoundsSpec Boss3Arena = ArenaBoundsSpec.Circle(new Vector2(0f, -329f), 19.5f)
        .WithCutouts([
            ArenaCutout.Rect(new Vector2(0f, -309f), 20f, 1.25f)
        ]);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D07twinningEncounterScript()
    {
        RegisterBoss(new D071AlphaZaghnalModule(), [OidAlphaZaghnal], Boss1Arena);
        RegisterBoss(new D072MithridatesModule(), [OidMithridates], Boss2Arena);
        RegisterBoss(new D073TheTycoonModule(), [OidTheTycoon], Boss3Arena);
    }

    private sealed class D071AlphaZaghnalModule : EncounterModule
    {
        public D071AlphaZaghnalModule()
            : base(Boss1Arena)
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
            // Source: Shadowbringers/Dungeon/D07Twinning/D071AlphaZaghnal.cs cross-checked with Lumina & FFLogs.
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidAugurium,
                HazardShape.Cone,
                12f,
                1.047f,
                originSource: AoeOriginSource.CastLocation,
                defaultDurationSec: 4.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidBeastlyRoar, StatusId = 0u, Severity = 3, HintCode = "raidwide" }
            ]));
            ActivatePersistentComponent(new VoidzoneComponent(this, 8f, entityDataId: OidChargeVoidzone, dropActionId: 0u));
            ActivatePersistentComponent(new StackWithCastComponent(
                this,
                AidChargeEradicated,
                8f,
                suppressHeadmarkerId: IconChargeEradicated,
                defaultDurationSec: 5.0f,
                minSize: 4,
                maxSize: 4));
            ActivatePersistentComponent(new ForlornImpactBaitComponent(this));
            ActivatePersistentComponent(new PounceErrantSpreadComponent(this));
            ActivatePersistentComponent(new AlphaZaghnalVisualOwnershipComponent(this));
        }

        /// <summary>Registers stance/visual action IDs for Alpha Zaghnal.</summary>
        private sealed class AlphaZaghnalVisualOwnershipComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidBeastRampant);
                sink.RegisterOwnedActionId(AidBeastPassant);
                sink.RegisterOwnedActionId(AidPounce);
            }
        }

        /// <summary>Tracks 1-4 line baits (icons 50..53 -> 15713/15718/15719/15720) with cage protection.</summary>
        private sealed class ForlornImpactBaitComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxBaits = 8;
            private struct BaitEntry
            {
                public ulong TargetId;
                public uint IconId;
                public float EndSec;
                public uint Id;
            }

            private readonly BaitEntry[] _baits = new BaitEntry[MaxBaits];
            private int _count;
            private uint _nextSeq = 1u;

            public override void Reset()
            {
                _count = 0;
                _nextSeq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconForlornTarget1);
                sink.RegisterOwnedHeadmarkerId(IconForlornTarget2);
                sink.RegisterOwnedHeadmarkerId(IconForlornTarget3);
                sink.RegisterOwnedHeadmarkerId(IconForlornTarget4);
                sink.RegisterOwnedActionId(AidForlornImpact1);
                sink.RegisterOwnedActionId(AidForlornImpact2);
                sink.RegisterOwnedActionId(AidForlornImpact3);
                sink.RegisterOwnedActionId(AidForlornImpact4);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId is < IconForlornTarget1 or > IconForlornTarget4 || _count >= MaxBaits)
                    return;

                var delay = iconId switch
                {
                    IconForlornTarget1 => 7.2f,
                    IconForlornTarget2 => 7.4f,
                    IconForlornTarget3 => 7.7f,
                    _ => 7.8f
                };
                var resolvedTarget = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _baits[_count++] = new BaitEntry
                {
                    TargetId = resolvedTarget,
                    IconId = iconId,
                    EndSec = nowSec + delay,
                    Id = 71000u + _nextSeq++
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidForlornImpact1 or AidForlornImpact2 or AidForlornImpact3 or AidForlornImpact4)
                {
                    if (_count > 0)
                    {
                        for (var i = 1; i < _count; i++)
                            _baits[i - 1] = _baits[i];
                        _count--;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _baits[i].EndSec + 1.0f)
                        RemoveAt(i);
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_count == 0 || !world.HasPrimaryBoss)
                    return;

                var bossPos = world.PrimaryBoss.PosXZ;
                var selfId = world.Player.EntityId;

                for (var i = 0; i < _count; i++)
                {
                    ref readonly var b = ref _baits[i];
                    var startSec = MathF.Max(world.NowSec, b.EndSec - 0.35f);
                    var actionId = b.IconId switch
                    {
                        IconForlornTarget1 => AidForlornImpact1,
                        IconForlornTarget2 => AidForlornImpact2,
                        IconForlornTarget3 => AidForlornImpact3,
                        _ => AidForlornImpact4
                    };

                    if (b.TargetId != selfId)
                    {
                        if (!world.TryFindActor(b.TargetId, out var target))
                            continue;
                        var delta = target.PosXZ - bossPos;
                        var facing = delta.LengthSquared() > 1e-4f ? MathF.Atan2(delta.X, delta.Y) : world.PrimaryBoss.FacingRad;
                        sink.SubmitHazard(HazardSpec.Rect(
                            bossPos,
                            facing,
                            50f,
                            3f,
                            startSec,
                            b.EndSec,
                            certainty: HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: b.TargetId,
                            id: b.Id,
                            dangerWeight: 2.5f,
                            actionId: actionId));
                    }
                    else
                    {
                        // Avoid intersecting IronCage hitboxes when baiting Forlorn Impact away.
                        for (var k = 0; k < world.Actors.Length; k++)
                        {
                            ref readonly var cage = ref world.Actors[k];
                            if (cage.DataId != OidIronCage || cage.IsDead)
                                continue;
                            var toCage = cage.PosXZ - bossPos;
                            var dist = toCage.Length();
                            if (dist <= 3.5f)
                                continue;
                            var halfAngle = MathF.Asin(Math.Clamp(3.5f / dist, 0f, 1f));
                            var facing = MathF.Atan2(toCage.X, toCage.Y);
                            sink.SubmitHazard(HazardSpec.Cone(
                                bossPos,
                                facing,
                                50f,
                                halfAngle,
                                startSec,
                                b.EndSec,
                                certainty: HazardCertainty.DeterministicStatic,
                                ownerEntityId: cage.EntityId,
                                id: b.Id + 100u + (uint)k,
                                dangerWeight: 3.0f,
                                actionId: actionId));
                        }
                    }
                }
            }

            private void RemoveAt(int idx)
            {
                var last = _count - 1;
                _baits[idx] = _baits[last];
                _count = last;
            }
        }

        /// <summary>Tracks Pounce Errant spread (icon 90 -> 15711/15721/15722/16842, r=10f) and protects IronCage hitboxes.</summary>
        private sealed class PounceErrantSpreadComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxSpreads = 8;
            private struct SpreadEntry
            {
                public ulong TargetId;
                public float EndSec;
                public uint Id;
            }

            private readonly SpreadEntry[] _spreads = new SpreadEntry[MaxSpreads];
            private int _count;
            private uint _nextSeq = 1u;

            public override void Reset()
            {
                _count = 0;
                _nextSeq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedHeadmarkerId(IconPounceErrant);
                sink.RegisterOwnedActionId(AidPounceErrant1);
                sink.RegisterOwnedActionId(AidPounceErrant2);
                sink.RegisterOwnedActionId(AidPounceErrant3);
                sink.RegisterOwnedActionId(AidPounceErrant4);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId != IconPounceErrant || _count >= MaxSpreads)
                    return;

                var resolvedTarget = targetEntityId != 0UL ? targetEntityId : actor.EntityId;
                _spreads[_count++] = new SpreadEntry
                {
                    TargetId = resolvedTarget,
                    EndSec = nowSec + 4.8f,
                    Id = 71500u + _nextSeq++
                };
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is AidPounceErrant1 or AidPounceErrant2 or AidPounceErrant3 or AidPounceErrant4)
                {
                    if (_count > 0)
                    {
                        for (var i = 1; i < _count; i++)
                            _spreads[i - 1] = _spreads[i];
                        _count--;
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec > _spreads[i].EndSec + 1.0f)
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
                    ref readonly var s = ref _spreads[i];
                    var startSec = MathF.Max(world.NowSec, s.EndSec - 0.35f);
                    if (s.TargetId != selfId)
                    {
                        if (!world.TryFindActor(s.TargetId, out var target))
                            continue;
                        sink.SubmitHazard(HazardSpec.Circle(
                            target.PosXZ,
                            10f,
                            startSec,
                            s.EndSec,
                            certainty: HazardCertainty.AllyOwnedDynamic,
                            ownerEntityId: s.TargetId,
                            id: s.Id,
                            dangerWeight: 2.0f,
                            actionId: AidPounceErrant1));
                    }
                    else
                    {
                        for (var k = 0; k < world.Actors.Length; k++)
                        {
                            ref readonly var cage = ref world.Actors[k];
                            if (cage.DataId != OidIronCage || cage.IsDead)
                                continue;
                            sink.SubmitHazard(HazardSpec.Circle(
                                cage.PosXZ,
                                11f,
                                startSec,
                                s.EndSec,
                                certainty: HazardCertainty.DeterministicStatic,
                                ownerEntityId: cage.EntityId,
                                id: s.Id + 100u + (uint)k,
                                dangerWeight: 3.0f,
                                actionId: AidPounceErrant1));
                        }
                    }
                }
            }

            private void RemoveAt(int idx)
            {
                var last = _count - 1;
                _spreads[idx] = _spreads[last];
                _count = last;
            }
        }
    }

    private sealed class D072MithridatesModule : EncounterModule
    {
        public D072MithridatesModule()
            : base(Boss2Arena)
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
            // Source: Shadowbringers/Dungeon/D07Twinning/D072Mithridates.cs cross-checked with Lumina & FFLogs.
            // Shock (15857) has cast=8.0s and omen=1 in Lumina and is left to AutoHazardSensor.
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidLaserblade,
                HazardShape.Rect,
                50f,
                4f,
                originSource: AoeOriginSource.CastLocation,
                defaultDurationSec: 5.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidThunderBeam, StatusId = 0u, Severity = 4, HintCode = "tankbuster" }
            ]));
            ActivatePersistentComponent(new SpreadFromCastComponent(
                this,
                AidAllaganThunder,
                5f,
                suppressHeadmarkerId: IconAllaganThunder,
                defaultDurationSec: 5.0f));
            ActivatePersistentComponent(new MithridatesVisualOwnershipComponent(this));
        }

        /// <summary>Registers visual/shell casts for Mithridates.</summary>
        private sealed class MithridatesVisualOwnershipComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidLaserbladeVisual);
                sink.RegisterOwnedActionId(AidAllaganThunderVisual);
                sink.RegisterOwnedActionId(AidElectricDischarge);
            }
        }
    }

    private sealed class D073TheTycoonModule : EncounterModule
    {
        public D073TheTycoonModule()
            : base(Boss3Arena)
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
            // Source: Shadowbringers/Dungeon/D07Twinning/D073TheTycoon.cs cross-checked with Lumina & FFLogs.
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidHighGravity,
                HazardShape.Circle,
                8f,
                originSource: AoeOriginSource.CastLocation,
                defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = AidRailCannon, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = AidHighTensionDischarger, StatusId = 0u, Severity = 3, HintCode = "raidwide" }
            ]));
            ActivatePersistentComponent(new SpreadFromCastComponent(
                this,
                AidShatteredCrystal,
                5f,
                suppressHeadmarkerId: IconShatteredCrystal,
                defaultDurationSec: 6.0f));
            ActivatePersistentComponent(new TemporalParadoxMagitekRayComponent(this));
            ActivatePersistentComponent(new TycoonVisualOwnershipComponent(this));
        }

        /// <summary>Registers visual/shell casts for The Tycoon.</summary>
        private sealed class TycoonVisualOwnershipComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidDefensiveArray);
                sink.RegisterOwnedActionId(AidTemporalFlow);
                sink.RegisterOwnedActionId(AidMagitekCrossray);
                sink.RegisterOwnedActionId(AidArtificialGravity);
                sink.RegisterOwnedActionId(AidMagicrystal);
            }
        }

        /// <summary>
        /// Tracks no-cast / no-omen laser emitters (OID 0x1EAC39):
        /// short proximity rect (10x4, 15862 -> 15863, 6.5s) and long beam rect (40x4, 15859, 14.3s).
        /// </summary>
        private sealed class TemporalParadoxMagitekRayComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const int MaxLasers = 24;
            private struct LaserEntry
            {
                public ulong EntityId;
                public Vector2 OriginXZ;
                public float FacingRad;
                public float Length;
                public float StartSec;
                public float EndSec;
                public uint ActionId;
                public uint Id;
                public bool IsShort;
            }

            private readonly LaserEntry[] _entries = new LaserEntry[MaxLasers];
            private int _count;
            private uint _nextSeq = 1u;

            public override void Reset()
            {
                _count = 0;
                _nextSeq = 1u;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTemporalParadoxVisual);
                sink.RegisterOwnedActionId(AidTemporalParadox);
                sink.RegisterOwnedActionId(AidMagitekRay);
            }

            public override void OnActorCreated(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidLasers)
                    return;

                if (_count < MaxLasers)
                {
                    _entries[_count++] = new LaserEntry
                    {
                        EntityId = actor.EntityId,
                        OriginXZ = actor.PosXZ,
                        FacingRad = actor.FacingRad,
                        Length = 10f,
                        StartSec = nowSec,
                        EndSec = nowSec + 6.5f,
                        ActionId = AidTemporalParadoxVisual,
                        Id = 73000u + _nextSeq++,
                        IsShort = true
                    };
                }

                if (_count < MaxLasers)
                {
                    var longEnd = nowSec + 14.3f;
                    _entries[_count++] = new LaserEntry
                    {
                        EntityId = actor.EntityId,
                        OriginXZ = actor.PosXZ,
                        FacingRad = actor.FacingRad,
                        Length = 40f,
                        StartSec = MathF.Max(nowSec, longEnd - 0.35f),
                        EndSec = longEnd,
                        ActionId = AidMagitekRay,
                        Id = 73000u + _nextSeq++,
                        IsShort = false
                    };
                }
            }

            public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
            {
                if (actor.DataId != OidLasers)
                    return;

                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].EntityId == actor.EntityId)
                        RemoveAt(i);
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId is not (AidTemporalParadox or AidMagitekRay))
                    return;

                var pos = caster.PosXZ;
                var isShort = cast.ActionId == AidTemporalParadox;
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_entries[i].IsShort == isShort && Vector2.DistanceSquared(_entries[i].OriginXZ, pos) <= 1.0f)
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
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var e = ref _entries[i];
                    sink.SubmitHazard(HazardSpec.Rect(
                        e.OriginXZ,
                        e.FacingRad,
                        e.Length,
                        4f,
                        e.StartSec,
                        e.EndSec,
                        certainty: HazardCertainty.DeterministicStatic,
                        ownerEntityId: e.EntityId,
                        id: e.Id,
                        dangerWeight: e.IsShort ? 3.0f : 2.5f,
                        actionId: e.ActionId));
                }
            }

            private void RemoveAt(int idx)
            {
                var last = _count - 1;
                _entries[idx] = _entries[last];
                _count = last;
            }
        }
    }
}
