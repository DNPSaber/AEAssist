using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.D18copperbellMinesHard;

/// <summary>
/// Generated from BossModReborn CFC 18 for duty 'd18copperbell_mines_hard' (Territory 349).
/// </summary>
public sealed class D18copperbellMinesHardEncounterScript : MultiBossEncounterScript
{
    public const string Key = "d18copperbell_mines_hard";
    public const uint MapTerritoryId = 349u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public D18copperbellMinesHardEncounterScript()
    {
        RegisterBoss(new D181HecatoncheirMastermindModule(), [0x947u]);
        RegisterBoss(new D182GogmagolemModule(), [0x94Du, 0x94Eu]);
        RegisterBoss(new D183OuranosModule(), [0x952u]);
    }

    private sealed class D181HecatoncheirMastermindModule : EncounterModule
    {
        public D181HecatoncheirMastermindModule()
            : base(ArenaBoundsSpec.CustomMultiDiff(
                new Vector2(80.5f, -70.5f),
                14.5f,
                23.5f,
                [ArenaCutout.Rect(new Vector2(70f, -70.5f), 4f, 16f)]))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D18CopperbellMinesHard/D181HecatoncheirMastermind.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 720u, HazardShape.Cone, 7.71f, 0.785f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1680u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 10f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1679u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 3.5f));
            ActivatePersistentComponent(new CleaveComponent(this, 989u, HazardShape.Cone, 7.9f, 0.524f, activeOnlyDuringCast: false, enemyOids: [0x947u]));
        }
    }

    private sealed class D182GogmagolemModule : EncounterModule
    {
        public D182GogmagolemModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(27.5f, 110.25f), 23.5f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D18CopperbellMinesHard/D182Gogmagolem.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1693u, HazardShape.Circle, 6.6f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1684u, HazardShape.Circle, 20f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 4f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1683u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1682u, HazardShape.Circle, 8.2f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 1f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 399u, HazardShape.Cone, 6.6f, 0.785f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CleaveComponent(this, 1681u, HazardShape.Rect, 47.2f, 4f, activeOnlyDuringCast: false, enemyOids: [0x94Du]));
            ActivatePersistentComponent(new AddsPriorityComponent(this, [0x94Eu, 0x94Fu, 0x950u, 0x951u], priority: 10));
            ActivatePersistentComponent(new GogmagolemClearTrackerComponent(this));
        }

        // Tracks dual-boss completion matching BMR D182GogmagolemStates.Raw.Update:
        // fight ends only after Biggy has spawned and both Gogmagolem and Biggy are defeated.
        private sealed class GogmagolemClearTrackerComponent : EncounterComponent
        {
            private const uint BiggyDataId = 0x94Eu;
            private bool _biggySeen;
            private bool _cleared;

            public GogmagolemClearTrackerComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _biggySeen = false;
                _cleared = false;
            }

            public override void Update(in EncounterWorldView world)
            {
                var biggyAlive = false;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != BiggyDataId)
                        continue;
                    if (!a.IsDead)
                    {
                        _biggySeen = true;
                        biggyAlive = true;
                        break;
                    }
                }
                _cleared = !biggyAlive && _biggySeen && (!world.HasPrimaryBoss || world.PrimaryBoss.IsDead);
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                if (_cleared)
                    return;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId == BiggyDataId && !a.IsDead && a.IsTargetable)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = a.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 15,
                            ReasonCode = "focus_biggy"
                        });
                    }
                }
            }
        }
    }

    private sealed class D183OuranosModule : EncounterModule
    {
        public D183OuranosModule()
            : base(ArenaBoundsSpec.Circle(new Vector2(-95f, 12f), 35f))
        {
            RegisterComponents();
        }

        protected override void OnInitializeComponents() => RegisterComponents();

        private void RegisterComponents()
        {
            // Source: RealmReborn/Dungeon/D18CopperbellMinesHard/D183Ouranos.cs
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1687u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isChargeRect: false, defaultDurationSec: 2f));
            ActivatePersistentComponent(new SimpleAoeComponent(this, 1686u, HazardShape.Circle, 9.42f, 0f, 0f, AoeOriginSource.SourceActor, isChargeRect: false, defaultDurationSec: 3f));
            ActivatePersistentComponent(new CleaveComponent(this, 989u, HazardShape.Cone, 9.42f, 0.524f, activeOnlyDuringCast: false, enemyOids: [0x952u]));
            ActivatePersistentComponent(new SandPillarComponent(this));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Raidwide, ActionId = 1688u, StatusId = 0u, Severity = 3, HintCode = "raidwide" },
            ]));
        }

        // Projects next moving SandPillar impact position per AbyssWorm2 caster (BMR SandPillar).
        private sealed class SandPillarComponent : EncounterComponent
        {
            private const uint SandPillarActionId = 1689u;
            private const int MaxChains = 16;

            private struct ChainEntry
            {
                public ulong CasterId;
                public Vector2 LastPosXZ;
                public Vector2 PrevPosXZ;
                public float LastTimeSec;
            }

            private readonly ChainEntry[] _chains = new ChainEntry[MaxChains];
            private int _count;

            public SandPillarComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                Array.Clear(_chains, 0, _count);
                _count = 0;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(SandPillarActionId);
            }

            public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId != SandPillarActionId)
                    return;

                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                for (var i = 0; i < _count; i++)
                {
                    if (_chains[i].CasterId != caster.EntityId)
                        continue;

                    var prev = (nowSec - _chains[i].LastTimeSec) < 1.5f ? _chains[i].LastPosXZ : pos;
                    _chains[i].PrevPosXZ = prev;
                    _chains[i].LastPosXZ = pos;
                    _chains[i].LastTimeSec = nowSec;
                    return;
                }

                if (_count < MaxChains)
                {
                    _chains[_count++] = new ChainEntry
                    {
                        CasterId = caster.EntityId,
                        LastPosXZ = pos,
                        PrevPosXZ = pos,
                        LastTimeSec = nowSec
                    };
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (world.NowSec - _chains[i].LastTimeSec > 1.2f)
                    {
                        var remaining = _count - i - 1;
                        if (remaining > 0) Array.Copy(_chains, i + 1, _chains, i, remaining);
                        _chains[--_count] = default;
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                for (var i = 0; i < _count; i++)
                {
                    ref readonly var c = ref _chains[i];
                    if (world.NowSec - c.LastTimeSec > 1.2f)
                        continue;
                    var next = c.LastPosXZ + (c.LastPosXZ - c.PrevPosXZ);
                    sink.SubmitHazard(HazardSpec.Circle(
                        next,
                        4f,
                        c.LastTimeSec,
                        c.LastTimeSec + 0.6f,
                        ownerEntityId: c.CasterId,
                        id: SandPillarActionId ^ ((uint)i + 1u) * 2654435761u,
                        dangerWeight: 2.5f, actionId: SandPillarActionId));
                }
            }
        }
    }
}
