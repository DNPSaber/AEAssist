using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Ex7zeromus;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 965 for duty 'ex7zeromus' (Territory 1169).
/// Backfilled with full Ex7Zeromus mechanics (VisceralWhirl, FracturedEventide, DarkMatter, SableThread,
/// VoidMeteor, VoidBio, BondsOfDarkness, Nox, BlackHole, Nostalgia, FlowOfTheAbyss, ChasmicNails).
/// </summary>
public sealed class Ex7zeromusEncounterScript : EcsEncounterModule
{
    public const string Key = "ex7zeromus";
    public const uint MapTerritoryId = 1169u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public Ex7zeromusEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Extreme/Ex7Zeromus/Ex7Zeromus.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x40ADu, 10, isBoss: true);

        // Existing verified SimpleAOEs
        b.SimpleAoe(35662u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35650u, HazardShape.Circle, 12f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35657u, HazardShape.Cross, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35683u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(36145u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35676u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(36148u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35710u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35714u, HazardShape.Rect, 60f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // Flare tower aftereffects (FlareKill 5y circle)
        b.SimpleAoe(35682u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);

        // Chasmic Nails (5x 40-deg cones -> 20-deg half-angle = 0.349066 rad)
        b.SimpleAoe(35705u, HazardShape.Cone, 60f, 0.349f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35706u, HazardShape.Cone, 60f, 0.349f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35707u, HazardShape.Cone, 60f, 0.349f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35708u, HazardShape.Cone, 60f, 0.349f, 0f, AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(35709u, HazardShape.Cone, 60f, 0.349f, 0f, AoeOriginSource.CastLocation, isCharge: false);

        // VoidMeteor tether charges (width 4 -> halfWidth 2)
        b.SimpleAoe(35672u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.SourceActor, isCharge: true);
        b.SimpleAoe(35673u, HazardShape.Rect, 40f, 2f, 0f, AoeOriginSource.SourceActor, isCharge: true);

        // Nostalgia multi-hit raidwide sequence
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35693u, statusId: 0u, severity: 3, hintCode: "nostalgia_bury1");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35694u, statusId: 0u, severity: 3, hintCode: "nostalgia_bury2");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35695u, statusId: 0u, severity: 3, hintCode: "nostalgia_bury3");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35696u, statusId: 0u, severity: 3, hintCode: "nostalgia_bury4");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35697u, statusId: 0u, severity: 4, hintCode: "nostalgia_roar1");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35698u, statusId: 0u, severity: 4, hintCode: "nostalgia_roar2");
        b.CombatHint(CombatHintKind.Raidwide, actionId: 35699u, statusId: 0u, severity: 4, hintCode: "nostalgia_primal_roar");

        // DarkMatter tankbuster resolve hint
        b.CombatHint(CombatHintKind.TankBuster, actionId: 35716u, statusId: 0u, severity: 5, hintCode: "dark_matter");

        // SableThread wild charge target selection hint
        b.CombatHint(CombatHintKind.PersonalDamage, actionId: 35567u, statusId: 0u, severity: 4, hintCode: "sable_thread_target");

        // Flow of the Abyss Akh Rhai puddle resolve
        b.SimpleAoe(35701u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.SourceActor, isCharge: false);

        // Spread/stack status facts
        b.Status(3762u, 100); // DivisiveDark -> DarkDivides (35666)
        b.Status(3799u, 101); // ForkedLightning -> ForkedLightning (35668)
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Existing verified components
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 35806u, 5f));
        ActivatePersistentComponent(new TowerComponent(this, 35680u, defaultRadiusYalms: 5f, defaultMinSoakers: 4, defaultMaxSoakers: 4));
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 36146u, 5f));

        // SableThread wild charge (width 12 -> halfWidth 6, length 60)
        ActivatePersistentComponent(new WildChargeComponent(this, 35643u, halfWidthYalms: 6f, lengthYalms: 60f));

        // DarkMatter tankbuster bait (3-hit 8y circle, icon 364)
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 8f, 0f, actionId: 35716u, iconId: 364u, tetherId: 0u, isTankBuster: true, defaultDurationSec: 5f));

        // VisceralWhirl offset rects (35652/35653 right safe, 35655/35656 left safe)
        ActivatePersistentComponent(new VisceralWhirlComponent(this));

        // FlareScald aftereffect puddle (5y circle, lasts ~2.1s)
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 0u, dropActionId: 35766u, dropDurationSec: 2.5f));

        // VoidBio toxic bubbles (OID 0x40AF)
        ActivatePersistentComponent(new VoidzoneComponent(this, 2f, entityDataId: 0x40AFu));

        // BondsOfDarkness chains (tether 163, break within 5s)
        ActivatePersistentComponent(new TetherComponent(this, 163u, TetherMechanicKind.Chains, distanceYalms: 20f, durationSec: 5.5f));

        // DarkDivides (SID 3762 -> AID 35666) and ForkedLightning (SID 3799 -> AID 35668) spreads
        ActivatePersistentComponent(new StatusSpreadComponent(this, 3762u, 35666u, 5f));
        ActivatePersistentComponent(new StatusSpreadComponent(this, 3799u, 35668u, 5f));

        // VoidMeteor tether charges (252/253 close, 254/255 stretched)
        ActivatePersistentComponent(new TetherComponent(this, 252u, TetherMechanicKind.StretchTether, distanceYalms: 26f, durationSec: 6f));
        ActivatePersistentComponent(new TetherComponent(this, 253u, TetherMechanicKind.StretchTether, distanceYalms: 26f, durationSec: 6f));
        ActivatePersistentComponent(new TetherComponent(this, 254u, TetherMechanicKind.StretchTether, distanceYalms: 26f, durationSec: 6f));
        ActivatePersistentComponent(new TetherComponent(this, 255u, TetherMechanicKind.StretchTether, distanceYalms: 26f, durationSec: 6f));

        // BlackHole bait icon 330 (5y) and expanding voidzone event object 0x1EB94C
        ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Circle, 5f, 0f, actionId: 0u, iconId: 330u, tetherId: 0u, isTankBuster: false, defaultDurationSec: 8f));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 0x1EB94Cu));

        // FracturedEventide rotating laser (60x8 -> halfWidth 4, 21 steps, 7 deg/step, 0.5s interval)
        ActivatePersistentComponent(new RotatingAoeComponent(this, 35646u, 35762u, HazardShape.Rect, 60f, 4f, 0.122173f, 0.5f, 21));

        // Sparkling / Branding Flare spreads & pairs
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 35684u, 4f));
        ActivatePersistentComponent(new StackWithCastComponent(this, 35685u, 4f));

        // Nox chasing AoE (10y circle, 1.6s interval, 5 hits, icon 197)
        ActivatePersistentComponent(new ChasingAoeComponent(this, 36138u, 36132u, 10f, intervalSec: 1.6f, numHits: 5, iconId: 197u));

        // Flow of the Abyss: Akh Rhai spread (icon 23 -> 35700), Umbral Rays stack (icon 62 -> 35702/36154), Umbral Prism pair stack (icon 211 -> 35703)
        ActivatePersistentComponent(new SpreadFromIconComponent(this, 23u, 5f, durationSec: 5f, clearActionId: 35700u));
        ActivatePersistentComponent(new VoidzoneComponent(this, 5f, entityDataId: 0u, dropActionId: 35700u, dropDurationSec: 8f));
        ActivatePersistentComponent(new UmbralRaysStackComponent(this));
        ActivatePersistentComponent(new StackWithIconComponent(this, 211u, 35703u, 5f, durationSec: 5f));
    }

    private sealed class VisceralWhirlComponent : EncounterComponent
    {
        private const int MaxRects = 4;
        private struct RectEntry
        {
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public float HalfWidth;
            public float StartSec;
            public float EndSec;
        }

        private readonly RectEntry[] _rects = new RectEntry[MaxRects];
        private int _count;

        public VisceralWhirlComponent(EncounterModule module) : base(module) { }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(35652u);
            sink.RegisterOwnedActionId(35653u);
            sink.RegisterOwnedActionId(35655u);
            sink.RegisterOwnedActionId(35656u);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_count >= MaxRects)
                return;
            var id = cast.ActionId;
            if (id is not (35652u or 35653u or 35655u or 35656u))
                return;

            var isOffset = id is 35653u or 35656u;
            var length = isOffset ? 60f : 29f;
            var halfWidth = 14f;
            var origin = caster.PosXZ;
            if (isOffset)
            {
                var fwd = MechanicsMath.DirectionFromFacing(cast.RotationRad);
                // OrthoL for R-safe (35653), OrthoR for L-safe (35656) matching BMR VisceralWhirl
                var side = id == 35653u ? new Vector2(fwd.Y, -fwd.X) : new Vector2(-fwd.Y, fwd.X);
                origin += side * halfWidth;
            }
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 8.8f;
            _rects[_count++] = new RectEntry
            {
                ActionId = id,
                OriginXZ = origin,
                FacingRad = cast.RotationRad,
                Length = length,
                HalfWidth = halfWidth,
                StartSec = MathF.Max(nowSec, endSec - 0.35f),
                EndSec = endSec
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (35652u or 35653u or 35655u or 35656u))
                return;
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_rects[i].ActionId == cast.ActionId)
                {
                    _rects[i] = _rects[--_count];
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var r = ref _rects[i];
                var startSec = MathF.Max(world.NowSec, r.EndSec - 0.35f);
                sink.SubmitHazard(HazardSpec.Rect(r.OriginXZ, r.FacingRad, r.Length, r.HalfWidth, startSec, r.EndSec, id: r.ActionId, actionId: r.ActionId));
            }
        }
    }

    private sealed class StatusSpreadComponent : EncounterComponent
    {
        private readonly uint _statusId;
        private readonly uint _clearActionId;
        private readonly float _radiusYalms;
        private readonly ulong[] _targets = new ulong[8];
        private readonly float[] _endSec = new float[8];
        private int _count;

        public StatusSpreadComponent(EncounterModule module, uint statusId, uint clearActionId, float radiusYalms) : base(module)
        {
            _statusId = statusId;
            _clearActionId = clearActionId;
            _radiusYalms = radiusYalms;
        }

        public override void Reset() => _count = 0;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            if (_clearActionId != 0u)
                sink.RegisterOwnedActionId(_clearActionId);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != _statusId || actor.EntityId == 0UL)
                return;
            var end = nowSec + MathF.Max(0.5f, status.RemainingSec);
            for (var i = 0; i < _count; i++)
            {
                if (_targets[i] == actor.EntityId)
                {
                    _endSec[i] = end;
                    return;
                }
            }
            if (_count < 8)
            {
                _targets[_count] = actor.EntityId;
                _endSec[_count] = end;
                _count++;
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != _statusId)
                return;
            RemoveTarget(actor.EntityId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (_clearActionId != 0u && cast.ActionId == _clearActionId)
                _count = 0;
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _endSec[i] + 0.1f)
                {
                    _count--;
                    _targets[i] = _targets[_count];
                    _endSec[i] = _endSec[_count];
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_targets[i] == world.Player.EntityId)
                    continue;
                if (!world.TryFindActor(_targets[i], out var t) || t.IsDead)
                    continue;
                var startSec = MathF.Max(world.NowSec, _endSec[i] - 0.35f);
                sink.SubmitHazard(HazardSpec.Circle(t.PosXZ, _radiusYalms, startSec, _endSec[i], ownerEntityId: t.EntityId, id: _clearActionId ^ unchecked((uint)t.EntityId), actionId: _clearActionId));
            }
        }

        private void RemoveTarget(ulong entityId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_targets[i] == entityId)
                {
                    _count--;
                    _targets[i] = _targets[_count];
                    _endSec[i] = _endSec[_count];
                }
            }
        }
    }

    private sealed class UmbralRaysStackComponent : EncounterComponent
    {
        private const uint PrimaryResolveActionId = 35702u;
        private const uint SecondaryResolveActionId = 36154u;
        private readonly StackWithIconComponent _inner;

        public UmbralRaysStackComponent(EncounterModule module) : base(module)
        {
            _inner = new StackWithIconComponent(module, 62u, PrimaryResolveActionId, 6f, durationSec: 5.1f);
        }

        public override void Reset() => _inner.Reset();

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            _inner.RegisterOwnedIds(sink);
            sink.RegisterOwnedActionId(SecondaryResolveActionId);
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec) =>
            _inner.OnEventIcon(in actor, iconId, targetEntityId, nowSec);

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == SecondaryResolveActionId)
            {
                var normalized = cast with { ActionId = PrimaryResolveActionId };
                _inner.OnEventCast(in caster, in normalized, nowSec);
                return;
            }
            _inner.OnEventCast(in caster, in cast, nowSec);
        }

        public override void Update(in EncounterWorldView world) => _inner.Update(in world);

        public override void Emit(in EncounterWorldView world, IMechanicSink sink) => _inner.Emit(in world, sink);
    }
}
