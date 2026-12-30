using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P12s1athena;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 943 for duty 'p12s1athena' (Territory 1154).
/// </summary>
public sealed class P12s1athenaEncounterScript : MultiBossEncounterScript
{
    public const string Key = "p12s1athena";
    public const uint MapTerritoryId = 1154u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P12s1athenaEncounterScript()
    {
        RegisterBoss(new P12S1AthenaModule(), [0x3F2Bu]);
        RegisterBoss(new P12S2PallasAthenaModule(), [0x3F35u]);
    }

    private sealed class P12S1AthenaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public P12S1AthenaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Savage/P12S1Athena/P12S1Athena.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
            b.Oid(0x3F2Bu, 10, isBoss: true);
            b.SimpleAoe(33518u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33546u, HazardShape.Cross, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33547u, HazardShape.Cross, 40f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33539u, HazardShape.Rect, 120f, 8f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new P12S1TowerAndLimitCutComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: 2002922u, dropActionId: 33526u));
        }

        private sealed class P12S1TowerAndLimitCutComponent : EncounterComponent
        {
            private const uint AidTower = 33554u;
            private const uint IconLimitCutBase = 79u;

            private readonly Vector2[] _towerPos = new Vector2[4];
            private readonly float[] _towerEnd = new float[4];
            private int _towerCount;
            private readonly ulong[] _lcTargetIds = new ulong[8];
            private readonly byte[] _lcOrderBySlot = new byte[8];
            private float _lcEndSec;

            public P12S1TowerAndLimitCutComponent(EncounterModule module) : base(module) { }

            public override void Reset()
            {
                _towerCount = 0;
                Array.Clear(_lcTargetIds, 0, 8);
                Array.Clear(_lcOrderBySlot, 0, 8);
                _lcEndSec = 0f;
            }

            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidTower);
                for (uint i = 0; i < 8u; i++)
                    sink.RegisterOwnedHeadmarkerId(IconLimitCutBase + i);
            }

            public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
            {
                if (iconId is < IconLimitCutBase or > (IconLimitCutBase + 7u))
                    return;
                var resolved = EncounterWorldView.ResolveIconTargetEntityId(in actor, targetEntityId);
                if (resolved == 0UL)
                    return;
                _lcTargetIds[iconId - IconLimitCutBase] = resolved;
                _lcEndSec = nowSec + 32f;
            }

            public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTower && _towerCount < _towerPos.Length)
                {
                    _towerPos[_towerCount] = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    _towerEnd[_towerCount] = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.0f;
                    _towerCount++;
                }
            }

            public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
            {
                if (cast.ActionId == AidTower)
                {
                    var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                    for (var i = _towerCount - 1; i >= 0; i--)
                    {
                        if (Vector2.DistanceSquared(_towerPos[i], pos) < 4f)
                        {
                            _towerCount--;
                            _towerPos[i] = _towerPos[_towerCount];
                            _towerEnd[i] = _towerEnd[_towerCount];
                            break;
                        }
                    }
                }
            }

            public override void Update(in EncounterWorldView world)
            {
                var now = world.NowSec;
                if (_lcEndSec > 0f && now > _lcEndSec)
                {
                    Array.Clear(_lcTargetIds, 0, 8);
                    Array.Clear(_lcOrderBySlot, 0, 8);
                    _lcEndSec = 0f;
                }
                for (var i = 0; i < 8; i++)
                {
                    if (_lcTargetIds[i] != 0UL && world.TryFindPartySlot(_lcTargetIds[i], out var slot) && (uint)slot < 8u)
                        _lcOrderBySlot[slot] = (byte)(i + 1);
                }
                for (var i = _towerCount - 1; i >= 0; i--)
                {
                    if (now > _towerEnd[i] + 0.3f)
                    {
                        _towerCount--;
                        _towerPos[i] = _towerPos[_towerCount];
                        _towerEnd[i] = _towerEnd[_towerCount];
                    }
                }
            }

            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var now = world.NowSec;
                if (_towerCount > 0)
                {
                    var slots = default(SlotCandidateBuffer8);
                    var count = (byte)Math.Min(_towerCount, 4);
                    var earliestEnd = _towerEnd[0];
                    // Prefer Support/DPS light-party role separation for Paradigma towers (MinSoakers=1, MaxSoakers=1).
                    for (var i = 0; i < count; i++)
                    {
                        if (_towerEnd[i] < earliestEnd) earliestEnd = _towerEnd[i];
                        var isWest = _towerPos[i].X < 100f;
                        slots[i] = new SlotCandidateSpec
                        {
                            SlotIndex = (byte)i,
                            AnchorXZ = _towerPos[i],
                            CoreRadiusYalms = 3.0f,
                            AllowedPositions = count == 2 ? (isWest ? ChoreographyParsing.Group1Mask : ChoreographyParsing.Group2Mask) : PartyPositionMask.All,
                            IsVitalSlot = true,
                            MinSoakers = 1,
                            MaxSoakers = 1
                        };
                    }
                    sink.SubmitSlotAssignment(new SlotAssignmentSpec
                    {
                        RuleId = AidTower,
                        StageIndex = 0,
                        Mode = SlotAssignmentMode.PriorityQueue,
                        SlotCount = count,
                        Slots = slots,
                        ResolveAtSec = earliestEnd,
                        AllowedPartyMask = PartyBitMask.All8,
                        IsSingleSoakerTowerSet = true
                    });
                }

                if (_lcEndSec > now && (uint)world.PlayerSlot < 8u && _lcOrderBySlot[world.PlayerSlot] != 0)
                {
                    // Emit Limit Cut spread spacing around other marked players so odd/even baits stay separated.
                    for (var s = 0; s < 8; s++)
                    {
                        if (s == world.PlayerSlot || _lcOrderBySlot[s] == 0 || !world.TryGetPartyMember(s, out var pm) || !pm.IsAlive)
                            continue;
                        if ((_lcOrderBySlot[s] & 1) == (_lcOrderBySlot[world.PlayerSlot] & 1))
                        {
                            sink.SubmitHazard(HazardSpec.Circle(pm.PosXZ, 4f, now, MathF.Min(_lcEndSec, now + 2.5f),
                                HazardCertainty.AllyOwnedDynamic, pm.EntityId, IconLimitCutBase + (uint)s, dangerWeight: 1.5f, actionId: AidTower));
                        }
                    }
                }
            }
        }
    }

    private sealed class P12S2PallasAthenaModule : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public P12S2PallasAthenaModule()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 95f), 20f, 15f, 0f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Savage/P12S2PallasAthena/P12S2PallasAthena.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 95f), 20f, 15f, 0f));
            b.Oid(0x3F35u, 10, isBoss: true);
            b.SimpleAoe(33569u, HazardShape.Circle, 19f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(34435u, HazardShape.Circle, 19f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33613u, HazardShape.Donut, 30f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33584u, HazardShape.Rect, 20f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33576u, HazardShape.Circle, 2f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33587u, HazardShape.Circle, 4f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(33596u, HazardShape.Circle, 7f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new TetherComponent(this, 9u, TetherMechanicKind.Chains, distanceYalms: 20f));
        }
    }
}
