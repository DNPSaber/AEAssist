using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D10stoneVigil;

/// <summary>
/// Generated from BossModReborn CFC 11 for duty 'd10stone_vigil' (Territory 1042).
/// </summary>
public sealed class D10stoneVigilEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d10stone_vigil";
    public const uint MapTerritoryId = 1042u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D10stoneVigilEncounterScript()
    {
        RegisterBoss(new D101ChudoYudoModule(), [0x5B5u]);
        RegisterBoss(new D102KoshcheiModule(), [0x38C7u]);
        RegisterBoss(new D103IsgebindModule(), [0x5AFu]);
    }

    private sealed class D101ChudoYudoModule : EncounterModule
    {
        private const float Rad45 = MathF.PI * 0.25f;

        private static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.CustomMultiDiff(
            new Vector2(0f, 116f),
            19.7f,
            19.7f,
            [
                ArenaCutout.Rect(new Vector2(-20f, 136f), 3f, 3f, Rad45),
                ArenaCutout.Rect(new Vector2(20f, 136f), 3f, 3f, Rad45),
                ArenaCutout.Rect(new Vector2(-20f, 96f), 3f, 3f, Rad45),
                ArenaCutout.Rect(new Vector2(20f, 96f), 3f, 3f, Rad45),
                ArenaCutout.Rect(new Vector2(-4.1f, 99f), 0.5f, 4f),
                ArenaCutout.Circle(new Vector2(-4.5f, 96f), 0.9f),
                ArenaCutout.Rect(new Vector2(4.1f, 99f), 0.5f, 4f),
                ArenaCutout.Circle(new Vector2(4.5f, 96f), 0.9f),
            ]);

        public D101ChudoYudoModule()
            : base(DefaultArena)
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D10StoneVigil/D101ChudoYudo.cs
            // Verified ActionIds (CrossCheckedCommunity BMR + CN Lumina, T1042/C11 The Stone Vigil).
            // 903 (Swinge): Lumina cast=4.0s, ct=3, r=0, er=40, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 903u, HazardShape.Cone, 44.24f, 0.524f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            // 902 (Lion's Breath): Lumina cast=1.0s, ct=3, r=0, er=6, no omen, ta=false -> scoped Cleave + SourceActor 1.0s.
            ActivatePersistentComponent(new CleaveComponent(this, 902u, HazardShape.Cone, 10.24f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x5B5u]));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 902u, HazardShape.Cone, 10.24f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 1f));
        }
    }

    private sealed class D102KoshcheiModule : EncounterModule
    {
        public D102KoshcheiModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(44f, -80f), 13.5f, 10.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D10StoneVigil/D102Koshchei.cs
            // Verified ActionIds (CrossCheckedCommunity BMR + CN Lumina, T1042/C11 The Stone Vigil).
            ActivatePersistentComponent(new TyphoonExaflareComponent(this));
            // 29053 (Sonic Storm): Lumina cast=3.0s, ct=2, r=100, er=6, ta=true -> CastLocation.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 29053u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.TankBuster, ActionId = 28732u, StatusId = 0u, Severity = 4, HintCode = "tankbuster" },
            ]));
        }

        /// <summary>Tracks moving Typhoon maelstrom lines traveling west across the room.</summary>
        private sealed class TyphoonExaflareComponent(EncounterModule module) : EncounterComponent(module)
        {
            private const uint MaelstromVisualDataId = 0x38C8u;
            private const uint TyphoonActionId = 28731u;
            private const float StepX = -1.745f;
            private const float MinX = 30.4f;
            private const float StepSec = 0.6f;
            private const int MaxLines = 8;

            private struct Line
            {
                public bool Active;
                public Vector2 NextPosXZ;
                public float NextSec;
                public int Remaining;
            }

            private readonly Line[] _lines = new Line[MaxLines];

            public override void Reset() => Array.Clear(_lines, 0, _lines.Length);
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(TyphoonActionId);

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != TyphoonActionId || caster.PosXZ.X < MinX - 1f || caster.PosXZ.X > 58f)
                    return;

                var idx = FindLineIndex(caster.PosXZ.Y);
                if (idx < 0)
                {
                    idx = AllocateLine(caster.PosXZ, nowSec);
                    if (idx < 0)
                        return;
                    _lines[idx].Remaining = 17;
                }

                ref var line = ref _lines[idx];
                if (line.Remaining <= 4)
                    line.Remaining = 17;
                line.NextPosXZ = new Vector2(MathF.Max(MinX, caster.PosXZ.X + StepX), caster.PosXZ.Y);
                line.NextSec = nowSec + StepSec;
                line.Remaining--;
                if (line.Remaining <= 0)
                    line.Active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (actor.DataId != MaelstromVisualDataId || actor.IsDead)
                        continue;
                    if (FindLineIndex(actor.PosXZ.Y) >= 0)
                        continue;
                    AllocateLine(actor.PosXZ, world.NowSec);
                }

                for (var i = 0; i < _lines.Length; i++)
                {
                    if (_lines[i].Active && world.NowSec > _lines[i].NextSec + 3f)
                        _lines[i].Active = false;
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _lines.Length; i++)
                {
                    ref readonly var line = ref _lines[i];
                    if (!line.Active)
                        continue;
                    var shown = Math.Min(line.Remaining, 4);
                    for (var k = 0; k < shown; k++)
                    {
                        var pos = new Vector2(MathF.Max(MinX, line.NextPosXZ.X + StepX * k), line.NextPosXZ.Y);
                        var endSec = MathF.Max(world.NowSec + 0.1f, line.NextSec + StepSec * k);
                        var startSec = MathF.Max(world.NowSec, endSec - 0.35f);
                        var weight = k == 0 ? 1.5f : 0.8f;
                        sink.SubmitHazard(HazardSpec.Circle(pos, 3f, startSec, endSec, id: TyphoonActionId + (uint)(i * 16 + k), dangerWeight: weight, actionId: TyphoonActionId));
                    }
                }
            }

            private int AllocateLine(Vector2 posXZ, float nowSec)
            {
                for (var s = 0; s < _lines.Length; s++)
                {
                    if (!_lines[s].Active)
                    {
                        _lines[s] = new Line { Active = true, NextPosXZ = posXZ, NextSec = nowSec, Remaining = 4 };
                        return s;
                    }
                }
                return -1;
            }

            private int FindLineIndex(float z)
            {
                for (var i = 0; i < _lines.Length; i++)
                {
                    if (_lines[i].Active && MathF.Abs(_lines[i].NextPosXZ.Y - z) < 1f)
                        return i;
                }
                return -1;
            }
        }
    }

    private sealed class D103IsgebindModule : EncounterModule
    {
        private static readonly Vector2 ArenaCenter = new(0f, -248f);

        public D103IsgebindModule()
            : base(ArenaBoundsSpec.Circle(ArenaCenter, 23.7f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D10StoneVigil/D103Isgebind.cs
            // Verified ActionIds (CrossCheckedCommunity BMR + CN Lumina, T1042/C11 The Stone Vigil).
            ActivatePersistentComponent(new TouchdownComponent(this, ArenaCenter));
            // 1026 (Cauterize): Lumina cast=4.0s, ct=4, r=0, er=48, xa=20, ta=false -> SourceActor.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1026u, HazardShape.Rect, 48f, 10f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            // 1024 (3.0s) / 1023 (2.5s) (Sheet of Ice): Lumina ct=2, r=100, er=5, ta=true -> CastLocation.
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1024u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1023u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            // 1022 (Frost Breath): Lumina cast=1.0s, ct=3, r=0, er=20, no omen, ta=false -> scoped Cleave + SourceActor 1.0s.
            ActivatePersistentComponent(new CleaveComponent(this, 1022u, HazardShape.Cone, 27f, 1.047f, activeOnlyDuringCast: false, enemyOids: [0x5AFu]));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1022u, HazardShape.Cone, 27f, 1.047f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 1f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 1025u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        /// <summary>Tracks Isgebind's Touchdown landing circle (5y at arena center) from timeline event 0x008E.</summary>
        private sealed class TouchdownComponent(EncounterModule module, Vector2 center) : EncounterComponent(module)
        {
            private const uint BossDataId = 0x5AFu;
            private const uint TouchdownActionId = 1027u;
            private bool _active;
            private float _endSec;

            public override void Reset() => _active = false;
            public override void RegisterOwnedIds(IMechanicSink sink) => sink.RegisterOwnedActionId(TouchdownActionId);

            public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
            {
                if (timelineId == 0x008Eu && actor.DataId == BossDataId)
                {
                    _active = true;
                    _endSec = nowSec + 7.8f;
                }
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == TouchdownActionId)
                    _active = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                if (_active && world.NowSec > _endSec + 0.5f)
                    _active = false;
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var endSec = _endSec;
                if (_active && endSec > world.NowSec)
                    sink.SubmitHazard(HazardSpec.Circle(center, 5f, MathF.Max(world.NowSec, endSec - 0.35f), endSec, id: TouchdownActionId, actionId: TouchdownActionId));
            }
        }
    }
}
