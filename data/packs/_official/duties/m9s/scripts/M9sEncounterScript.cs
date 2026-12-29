using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.M9s;

/// <summary>
/// Encounter script for M9S Vamp Fatale (CFC 1069, Territory 1321).
/// Zero-alloc implementation covering all BossModReborn mechanics and IDs.
/// </summary>
public sealed class M9sEncounterScript : EcsEncounterModule
{
    public const string Key = "m9s";
    public const uint MapTerritoryId = 1321u;

    private static readonly Vector2 DefaultCenter = new(100f, 100f);
    private const float DegToRad = MathF.PI / 180f;

    private const ushort TagNarrowRectOn = 10;
    private const ushort TagNarrowRectOff = 11;
    private const ushort TagCircleOn = 12;
    private const ushort TagCircleOff = 13;
    private const ushort TagShrink15 = 14;
    private const ushort TagShrink10 = 15;
    private const ushort TagShrink5 = 16;

    internal const ushort ModIdNarrowRect = 10;
    internal const short ModPrioNarrowRect = 20;
    internal const ushort ModIdCircle = 20;
    internal const short ModPrioCircle = 30;
    internal const ushort ModIdShrink15 = 30;
    internal const short ModPrioShrink15 = 40;
    internal const ushort ModIdShrink10 = 40;
    internal const short ModPrioShrink10 = 50;
    internal const ushort ModIdShrink5 = 50;
    internal const short ModPrioShrink5 = 60;

    public static readonly ArenaBoundsSpec DefaultArena = ArenaBoundsSpec.Rect(DefaultCenter, 20f, 20f);
    public static readonly ArenaBoundsSpec NarrowRectArena = ArenaBoundsSpec.Rect(DefaultCenter, 10f, 20f);
    public static readonly ArenaBoundsSpec CircleArena = ArenaBoundsSpec.Circle(DefaultCenter, 20f);
    public static readonly ArenaBoundsSpec Shrink15Arena = ArenaBoundsSpec.Rect(new Vector2(100f, 105f), 10f, 15f);
    public static readonly ArenaBoundsSpec Shrink10Arena = ArenaBoundsSpec.Rect(new Vector2(100f, 110f), 10f, 10f);
    public static readonly ArenaBoundsSpec Shrink5Arena = ArenaBoundsSpec.Rect(new Vector2(100f, 115f), 10f, 5f);

    // Object IDs (OID)
    private const uint OidVampFatale = 0x4ADFu;
    private const uint OidVampetteFatale = 0x4C2Fu;
    private const uint OidCoffinmaker = 0x4AE0u;
    private const uint OidFatalFlail = 0x4AE1u;
    private const uint OidDeadlyDoornail = 0x4AE2u;
    private const uint OidCharnelCell2 = 0x4AE3u;
    private const uint OidCharnelCell = 0x4AF3u;
    private const uint OidCharnelCell1 = 0x4AF4u;
    private const uint OidNeckbiter = 0x4AF5u;
    private const uint OidCoffinmakerSmall = 0x4AF6u;

    // Action IDs (AID)
    private const uint AidKillerVoice = 45956u;
    private const uint AidHardcoreCast = 45914u;
    private const uint AidHardcore = 45951u;
    private const uint AidHardcoreBig = 45952u;
    private const uint AidVampStomp = 45940u;
    private const uint AidVampStompRing = 45940u;
    private const uint AidBlastBeatVampette = 45941u;
    private const uint AidBlastBeatPlayer = 45942u;
    private const uint AidBrutalRainCast = 45917u;
    private const uint AidBrutalRain = 45955u;
    private const uint AidSadisticScreech = 45875u;
    private const uint AidDeadWake = 45927u;
    private const uint AidCoffinfillerLong = 45928u;
    private const uint AidCoffinfillerMed = 45929u;
    private const uint AidCoffinfillerShort = 45930u;
    private const uint AidHalfMoonLL = 45943u;
    private const uint AidHalfMoonLR = 45944u;
    private const uint AidHalfMoonBigLL = 45945u;
    private const uint AidHalfMoonBigLR = 45946u;
    private const uint AidHalfMoonRR = 45947u;
    private const uint AidHalfMoonRL = 45948u;
    private const uint AidHalfMoonBigRR = 45949u;
    private const uint AidHalfMoonBigRL = 45950u;
    private const uint AidCrowdKillCast = 45886u;
    private const uint AidCrowdKill = 45933u;
    private const uint AidFinaleFataleCast = 45888u;
    private const uint AidFinaleFataleBigCast = 45889u;
    private const uint AidFinaleFatale = 45935u;
    private const uint AidFinaleFataleBig = 45936u;
    private const uint AidPulpingPulse = 45939u;
    private const uint AidAetherlettingCast = 45967u;
    private const uint AidAetherlettingCone = 45969u;
    private const uint AidAetherlettingPuddle = 45970u;
    private const uint AidAetherlettingCross = 45971u;
    private const uint AidInsatiableThirstCast = 45892u;
    private const uint AidInsatiableThirst = 45938u;
    private const uint AidGravegrazerBig = 45931u;
    private const uint AidGravegrazerSmall = 45932u;
    private const uint AidPlummet = 45963u;
    private const uint AidElectrocution = 46857u;
    private const uint AidBloodyBondage = 45974u;
    private const uint AidUltrasonicSpreadCast = 45980u;
    private const uint AidUltrasonicSpreadTank = 47235u;
    private const uint AidUltrasonicSpreadRest = 45982u;
    private const uint AidUltrasonicAmpCast = 45981u;
    private const uint AidUltrasonicAmp = 45983u;
    private const uint AidBloodyBondageUndeadDeathmatch = 45985u;
    private const uint AidSanguineScratchFirst = 45989u;
    private const uint AidSanguineScratchRest = 45991u;
    private const uint AidBreakdownDrop1 = 45992u;
    private const uint AidBreakwingBeat1 = 45993u;
    private const uint AidBreakdownDrop2 = 45994u;
    private const uint AidBreakwingBeat2 = 45995u;
    private const uint AidFinaleFataleEnrageCast = 45934u;
    private const uint AidFinaleFataleEnrage = 45937u;

    // Status IDs (SID)
    private const uint SidVampettePattern = 2056u;
    private const uint SidCurseOfTheBombpyre = 4729u;
    private const uint SidVampetteDistance = 1957u;
    private const uint SidSatisfied = 4727u;
    private const uint SidHellAwaits = 4730u;
    private const uint SidHellInACellFirst = 4731u;
    private const uint SidHellInACellLast = 4737u;
    private const uint SidHeelOfTheCellFirst = 4739u;

    // Headmarker Icon IDs
    private const uint IconShareMulti = 305u;

    // Tether IDs
    private const uint TetherChains = 353u;
    private const uint TetherChainsStretched = 354u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public M9sEncounterScript()
        : base(DefaultArena)
    {
        RegisterComponents();
    }

    public override void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(DefaultArena);

        b.SimpleAoe(AidVampStomp, HazardShape.Circle, 10f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidDeadWake, HazardShape.Rect, 10f, 10f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);
        b.SimpleAoe(AidPulpingPulse, HazardShape.Circle, 5f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false);

        b.MapEffect(0x00, 0x00020001u, TagNarrowRectOn);
        b.MapEffect(0x00, 0x00080004u, TagNarrowRectOff);
        b.MapEffect(0x10, 0x00020001u, TagCircleOn);
        b.MapEffect(0x10, 0x00080004u, TagCircleOff);
        b.MapEffect(0x11, 0x00020001u, TagShrink15);
        b.MapEffect(0x11, 0x00200010u, TagShrink10);
        b.MapEffect(0x11, 0x00800040u, TagShrink5);

        b.On(MechEventKind.MapEffect, TagNarrowRectOn)
            .ClearArenaModifier(ModIdCircle);
        b.On(MechEventKind.MapEffect, TagNarrowRectOn)
            .ClearArenaModifier(ModIdShrink15);
        b.On(MechEventKind.MapEffect, TagNarrowRectOn)
            .ClearArenaModifier(ModIdShrink10);
        b.On(MechEventKind.MapEffect, TagNarrowRectOn)
            .ClearArenaModifier(ModIdShrink5);
        b.On(MechEventKind.MapEffect, TagNarrowRectOn)
            .SetArenaModifier(ModIdNarrowRect, ModPrioNarrowRect, ArenaModifierOp.ReplaceOuter, NarrowRectArena);
        b.On(MechEventKind.MapEffect, TagNarrowRectOff)
            .ClearArenaModifier(ModIdNarrowRect);
        b.On(MechEventKind.MapEffect, TagNarrowRectOff)
            .ClearArenaModifier(ModIdCircle);
        b.On(MechEventKind.MapEffect, TagNarrowRectOff)
            .ClearArenaModifier(ModIdShrink15);
        b.On(MechEventKind.MapEffect, TagNarrowRectOff)
            .ClearArenaModifier(ModIdShrink10);
        b.On(MechEventKind.MapEffect, TagNarrowRectOff)
            .ClearArenaModifier(ModIdShrink5);

        b.On(MechEventKind.MapEffect, TagCircleOn)
            .ClearArenaModifier(ModIdNarrowRect);
        b.On(MechEventKind.MapEffect, TagCircleOn)
            .ClearArenaModifier(ModIdShrink15);
        b.On(MechEventKind.MapEffect, TagCircleOn)
            .ClearArenaModifier(ModIdShrink10);
        b.On(MechEventKind.MapEffect, TagCircleOn)
            .ClearArenaModifier(ModIdShrink5);
        b.On(MechEventKind.MapEffect, TagCircleOn)
            .SetArenaModifier(ModIdCircle, ModPrioCircle, ArenaModifierOp.ReplaceOuter, CircleArena);
        b.On(MechEventKind.MapEffect, TagCircleOff)
            .ClearArenaModifier(ModIdCircle);
        b.On(MechEventKind.MapEffect, TagCircleOff)
            .ClearArenaModifier(ModIdNarrowRect);
        b.On(MechEventKind.MapEffect, TagCircleOff)
            .ClearArenaModifier(ModIdShrink15);
        b.On(MechEventKind.MapEffect, TagCircleOff)
            .ClearArenaModifier(ModIdShrink10);
        b.On(MechEventKind.MapEffect, TagCircleOff)
            .ClearArenaModifier(ModIdShrink5);

        b.On(MechEventKind.MapEffect, TagShrink15)
            .ClearArenaModifier(ModIdShrink10);
        b.On(MechEventKind.MapEffect, TagShrink15)
            .ClearArenaModifier(ModIdShrink5);
        b.On(MechEventKind.MapEffect, TagShrink15)
            .SetArenaModifier(ModIdShrink15, ModPrioShrink15, ArenaModifierOp.ReplaceOuter, Shrink15Arena);
        b.On(MechEventKind.MapEffect, TagShrink10)
            .ClearArenaModifier(ModIdShrink5);
        b.On(MechEventKind.MapEffect, TagShrink10)
            .SetArenaModifier(ModIdShrink10, ModPrioShrink10, ArenaModifierOp.ReplaceOuter, Shrink10Arena);
        b.On(MechEventKind.MapEffect, TagShrink5)
            .SetArenaModifier(ModIdShrink5, ModPrioShrink5, ArenaModifierOp.ReplaceOuter, Shrink5Arena);

        b.CombatHint(CombatHintKind.Raidwide, actionId: AidKillerVoice, severity: 3, hintCode: "killer_voice");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidHardcoreCast, severity: 4, hintCode: "hardcore_tb");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBrutalRainCast, severity: 3, hintCode: "brutal_rain");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidSadisticScreech, severity: 3, hintCode: "sadistic_screech");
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

    internal void ClearAllArenaModifiersSynced(ushort keepModifierId = 0)
    {
        if (keepModifierId != ModIdNarrowRect) ClearArenaModifierSynced(ModIdNarrowRect);
        if (keepModifierId != ModIdCircle) ClearArenaModifierSynced(ModIdCircle);
        if (keepModifierId != ModIdShrink15) ClearArenaModifierSynced(ModIdShrink15);
        if (keepModifierId != ModIdShrink10) ClearArenaModifierSynced(ModIdShrink10);
        if (keepModifierId != ModIdShrink5) ClearArenaModifierSynced(ModIdShrink5);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        var arena = ActivatePersistentComponent(new ArenaChangesComponent(this));
        ActivatePersistentComponent(new HardcoreComponent(this));
        ActivatePersistentComponent(new BombpyreRingComponent(this, arena));
        ActivatePersistentComponent(new BlastBeatComponent(this, arena));
        ActivatePersistentComponent(new CurseOfTheBombpyreComponent(this));
        ActivatePersistentComponent(new BrutalRainComponent(this));
        ActivatePersistentComponent(new CoffinfillerComponent(this));
        ActivatePersistentComponent(new HalfMoonComponent(this, arena));
        ActivatePersistentComponent(new AetherlettingConeComponent(this));
        var aetherPuddles = ActivatePersistentComponent(new AetherlettingPuddleComponent(this, arena));
        ActivatePersistentComponent(new AetherlettingCrossComponent(this, aetherPuddles));
        ActivatePersistentComponent(new PlummetTowerComponent(this));
        ActivatePersistentComponent(new ElectrocutionComponent(this));
        ActivatePersistentComponent(new GravegrazerComponent(this, arena));
        ActivatePersistentComponent(new HellInACellComponent(this, arena));
        ActivatePersistentComponent(new TowerComponent(this, AidBloodyBondageUndeadDeathmatch, defaultRadiusYalms: 6f, defaultMinSoakers: 4, defaultMaxSoakers: 4));
        ActivatePersistentComponent(new SanguineScratchComponent(this));
        ActivatePersistentComponent(new BreakdownWingComponent(this, arena));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidDeadlyDoornail], priority: 15, reasonCode: "deadly_doornail"));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidFatalFlail], priority: 10, reasonCode: "fatal_flail"));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidCoffinmaker], priority: 10, reasonCode: "coffinmaker"));
        ActivatePersistentComponent(new DelayedRaidwideComponent(this));
    }

    private sealed class ArenaChangesComponent : EncounterComponent
    {
        private readonly M9sEncounterScript _script;
        private bool _showSideWarning;
        private float _warningStartSec;

        public bool Active { get; private set; }
        public Vector2 Center { get; private set; } = DefaultCenter;

        public ArenaChangesComponent(M9sEncounterScript module) : base(module)
        {
            _script = module;
        }

        public override void Reset()
        {
            _showSideWarning = false;
            _warningStartSec = 0f;
            Active = false;
            Center = DefaultCenter;
            _script.ClearAllArenaModifiersSynced();
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            switch (mapEffect.Index)
            {
                case 0x00:
                    if (mapEffect.State == 0x00020001u)
                    {
                        _showSideWarning = false;
                        Active = true;
                        Center = DefaultCenter;
                        _script.ClearAllArenaModifiersSynced(ModIdNarrowRect);
                        _script.SetArenaModifierSynced(ModIdNarrowRect, ModPrioNarrowRect, ArenaModifierOp.ReplaceOuter, in NarrowRectArena);
                    }
                    else if (mapEffect.State == 0x00080004u)
                    {
                        _showSideWarning = false;
                        Active = false;
                        Center = DefaultCenter;
                        _script.ClearAllArenaModifiersSynced();
                    }
                    break;

                case 0x0F:
                    if (mapEffect.State == 0x00020001u)
                    {
                        _showSideWarning = true;
                        _warningStartSec = mapEffect.ObservedAtSec;
                    }
                    else if (mapEffect.State == 0x00080004u)
                    {
                        _showSideWarning = false;
                    }
                    break;

                case 0x10:
                    if (mapEffect.State == 0x00020001u)
                    {
                        Center = DefaultCenter;
                        _script.ClearAllArenaModifiersSynced(ModIdCircle);
                        _script.SetArenaModifierSynced(ModIdCircle, ModPrioCircle, ArenaModifierOp.ReplaceOuter, in CircleArena);
                    }
                    else if (mapEffect.State == 0x00080004u)
                    {
                        Center = DefaultCenter;
                        _script.ClearAllArenaModifiersSynced();
                    }
                    break;

                case 0x11:
                    if (mapEffect.State == 0x00020001u)
                    {
                        Center = new Vector2(100f, 105f);
                        _script.ClearAllArenaModifiersSynced(ModIdShrink15);
                        _script.SetArenaModifierSynced(ModIdShrink15, ModPrioShrink15, ArenaModifierOp.ReplaceOuter, in Shrink15Arena);
                    }
                    else if (mapEffect.State == 0x00200010u)
                    {
                        Center = new Vector2(100f, 110f);
                        _script.ClearAllArenaModifiersSynced(ModIdShrink10);
                        _script.SetArenaModifierSynced(ModIdShrink10, ModPrioShrink10, ArenaModifierOp.ReplaceOuter, in Shrink10Arena);
                    }
                    else if (mapEffect.State == 0x00800040u)
                    {
                        Center = new Vector2(100f, 115f);
                        _script.ClearAllArenaModifiersSynced(ModIdShrink5);
                        _script.SetArenaModifierSynced(ModIdShrink5, ModPrioShrink5, ArenaModifierOp.ReplaceOuter, in Shrink5Arena);
                    }
                    break;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_showSideWarning)
                return;

            var start = _warningStartSec > 0f ? _warningStartSec : world.NowSec;
            var end = world.NowSec + 5f;
            var left = HazardSpec.Rect(new Vector2(85f, 100f), 0f, 20f, 5f, start, end, backLengthYalms: 20f, id: 0x0F0001u, dangerWeight: 2f, actionId: AidSadisticScreech);
            var right = HazardSpec.Rect(new Vector2(115f, 100f), 0f, 20f, 5f, start, end, backLengthYalms: 20f, id: 0x0F0002u, dangerWeight: 2f, actionId: AidSadisticScreech);
            sink.SubmitHazard(in left);
            sink.SubmitHazard(in right);
        }
    }

    private sealed class HardcoreComponent : EncounterComponent
    {
        private struct BaitEntry
        {
            public ulong SourceId;
            public ulong TargetId;
            public uint ActionId;
            public float Radius;
            public float StartSec;
            public float EndSec;
        }

        private readonly BaitEntry[] _baits = new BaitEntry[8];
        private int _count;

        public HardcoreComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_baits, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHardcore);
            sink.RegisterOwnedActionId(AidHardcoreBig);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidHardcore && cast.ActionId != AidHardcoreBig)
                return;
            if (_count >= _baits.Length)
                return;

            var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            if (targetId == 0UL)
                return;

            _baits[_count++] = new BaitEntry
            {
                SourceId = caster.EntityId,
                TargetId = targetId,
                ActionId = cast.ActionId,
                Radius = cast.ActionId == AidHardcore ? 6f : 15f,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidHardcore && cast.ActionId != AidHardcoreBig)
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_baits[i].SourceId == caster.EntityId && _baits[i].ActionId == cast.ActionId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _baits[i].EndSec + 0.25f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var b = ref _baits[i];
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.TankBuster,
                    SourceEntityId = b.SourceId,
                    TargetEntityId = b.TargetId,
                    ActionOrStatusId = b.ActionId,
                    TriggerAtSec = b.EndSec,
                    Severity = 4,
                    HintCode = b.ActionId == AidHardcoreBig ? "hardcore_big_tb" : "hardcore_tb"
                });

                if (b.TargetId == selfId)
                    continue;

                if (!world.TryFindActor(b.TargetId, out var target) || target.IsDead)
                    continue;

                var id = b.ActionId ^ unchecked((uint)b.TargetId);
                var hazard = HazardSpec.Circle(
                    target.PosXZ,
                    b.Radius,
                    b.StartSec,
                    b.EndSec,
                    HazardCertainty.AllyOwnedDynamic,
                    b.TargetId,
                    id,
                    dangerWeight: 2.5f,
                    actionId: b.ActionId);
                sink.SubmitHazard(in hazard);
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_baits, index + 1, _baits, index, remaining);
            _baits[--_count] = default;
        }
    }

    private sealed class BombpyreRingComponent : EncounterComponent
    {
        private readonly ArenaChangesComponent _arena;
        private bool _active;
        private float _startSec;
        private float _radius;

        public BombpyreRingComponent(EncounterModule module, ArenaChangesComponent arena) : base(module)
        {
            _arena = arena;
        }

        public override void Reset()
        {
            _active = false;
            _startSec = 0f;
            _radius = 0f;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidVampStompRing)
            {
                _active = true;
                _startSec = nowSec;
                _radius = 0f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (!_active)
                return;

            _radius = (world.NowSec - _startSec) * 2f;
            if (_radius > 56.6f || _radius < 0f)
            {
                _active = false;
                _radius = 0f;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _radius <= 0.1f)
                return;

            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = AidVampStompRing ^ 0xB01Bu,
                Kind = RadarMarkerKind.CircleRing,
                PosXZ = _arena.Center,
                RadiusYalms = _radius,
                Label = "ring",
                ExpiresAtSec = world.NowSec + 0.5f
            });
        }
    }

    private sealed class BlastBeatComponent : EncounterComponent
    {
        private const float BlastRadius = 8.25f;
        private const float DisplayLeadSec = 3.5f;

        private struct VampetteEntry
        {
            public ulong EntityId;
            public Vector2 EndPos;
            public float ActivationSec;
            public bool HasPrediction;
            public bool ConfirmedByCast;
        }

        private readonly ArenaChangesComponent _arena;
        private readonly VampetteEntry[] _vampettes = new VampetteEntry[16];
        private int _count;

        public BlastBeatComponent(EncounterModule module, ArenaChangesComponent arena) : base(module)
        {
            _arena = arena;
        }

        public override void Reset()
        {
            Array.Clear(_vampettes, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBlastBeatVampette);
        }

        public override void OnActorPlayActionTimeline(in EncounterActor actor, ushort timelineId, float nowSec)
        {
            if (actor.DataId == OidVampetteFatale && timelineId == 0x11D1u)
                FindOrAdd(actor.EntityId);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidVampetteDistance || actor.DataId != OidVampetteFatale)
                return;
            // Extra 0x4B belongs to BreakdownWing during Sanguine Scratch.
            if (status.ExtraParam == 0x4Bu)
                return;

            var idx = FindOrAdd(actor.EntityId);
            if (idx < 0 || _vampettes[idx].ConfirmedByCast)
                return;

            var center = _arena.Center;
            var fwd = MechanicsMath.DirectionFromFacing(actor.FacingRad);
            var orthoL = new Vector2(fwd.Y, -fwd.X);
            var toCenter = center - actor.PosXZ;
            var rel = actor.PosXZ - center;
            var rotated = Vector2.Dot(orthoL, toCenter) > 0f
                ? new Vector2(rel.Y, -rel.X)
                : new Vector2(-rel.Y, rel.X);

            var delay = status.ExtraParam == 0x25u ? 4.6f
                : status.ExtraParam == 0x33u ? 8.1f
                : 11.6f;

            _vampettes[idx].EndPos = center + rotated;
            _vampettes[idx].ActivationSec = nowSec + delay;
            _vampettes[idx].HasPrediction = true;
            SortByActivation();
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidBlastBeatVampette)
                return;

            var idx = FindOrAdd(caster.EntityId);
            if (idx < 0)
                return;

            _vampettes[idx].EndPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _vampettes[idx].ActivationSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1f;
            _vampettes[idx].HasPrediction = true;
            _vampettes[idx].ConfirmedByCast = true;
            SortByActivation();
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBlastBeatVampette)
                RemoveByEntity(caster.EntityId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBlastBeatVampette)
                RemoveByEntity(caster.EntityId);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_vampettes[i].HasPrediction && world.NowSec > _vampettes[i].ActivationSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var earliest = float.PositiveInfinity;
            var futureEmitted = 0;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var v = ref _vampettes[i];
                if (!v.HasPrediction)
                    continue;
                if (v.ActivationSec - DisplayLeadSec > world.NowSec)
                    continue;
                if (v.ActivationSec < earliest)
                    earliest = v.ActivationSec;
            }

            for (var i = 0; i < _count; i++)
            {
                ref readonly var v = ref _vampettes[i];
                if (!v.HasPrediction)
                    continue;
                if (v.ActivationSec - DisplayLeadSec > world.NowSec)
                    continue;

                var start = MathF.Max(world.NowSec, v.ActivationSec - 0.5f);
                var id = AidBlastBeatVampette ^ unchecked((uint)v.EntityId);
                var hazard = HazardSpec.Circle(v.EndPos, BlastRadius, start, v.ActivationSec, ownerEntityId: v.EntityId, id: id, dangerWeight: 2f, actionId: AidBlastBeatVampette);
                sink.SubmitHazard(in hazard);

                if (futureEmitted < 2 && v.ActivationSec > earliest + 0.5f)
                {
                    sink.SubmitFutureHazard(in hazard);
                    futureEmitted++;
                }
            }
        }

        private int FindOrAdd(ulong entityId)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_vampettes[i].EntityId == entityId)
                    return i;
            }
            if (_count >= _vampettes.Length)
                return -1;
            _vampettes[_count] = new VampetteEntry { EntityId = entityId };
            return _count++;
        }

        private void SortByActivation()
        {
            for (var i = 1; i < _count; i++)
            {
                var key = _vampettes[i];
                var j = i - 1;
                while (j >= 0 && CompareActivation(_vampettes[j], key) > 0)
                {
                    _vampettes[j + 1] = _vampettes[j];
                    j--;
                }
                _vampettes[j + 1] = key;
            }
        }

        private static int CompareActivation(in VampetteEntry a, in VampetteEntry b)
        {
            var ta = a.HasPrediction ? a.ActivationSec : float.PositiveInfinity;
            var tb = b.HasPrediction ? b.ActivationSec : float.PositiveInfinity;
            return ta.CompareTo(tb);
        }

        private void RemoveByEntity(ulong entityId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_vampettes[i].EntityId == entityId)
                {
                    RemoveAt(i);
                    return;
                }
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_vampettes, index + 1, _vampettes, index, remaining);
            _vampettes[--_count] = default;
        }
    }

    private sealed class CurseOfTheBombpyreComponent : EncounterComponent
    {
        private struct SpreadEntry
        {
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly SpreadEntry[] _spreads = new SpreadEntry[8];
        private int _count;

        public CurseOfTheBombpyreComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_spreads, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBlastBeatPlayer);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidCurseOfTheBombpyre || actor.EntityId == 0UL)
                return;

            var end = nowSec + (status.RemainingSec > 0.1f ? status.RemainingSec : 15f);
            for (var i = 0; i < _count; i++)
            {
                if (_spreads[i].TargetId == actor.EntityId)
                {
                    _spreads[i].EndSec = end;
                    return;
                }
            }
            if (_count < _spreads.Length)
            {
                _spreads[_count++] = new SpreadEntry
                {
                    TargetId = actor.EntityId,
                    StartSec = nowSec,
                    EndSec = end
                };
            }
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId != SidCurseOfTheBombpyre)
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_spreads[i].TargetId == actor.EntityId)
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
                if (world.NowSec > _spreads[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var s = ref _spreads[i];
                if (s.TargetId == selfId)
                    continue;
                if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                    continue;

                var id = SidCurseOfTheBombpyre ^ unchecked((uint)s.TargetId);
                var hazard = HazardSpec.Circle(
                    target.PosXZ,
                    8f,
                    s.StartSec,
                    s.EndSec,
                    HazardCertainty.AllyOwnedDynamic,
                    s.TargetId,
                    id,
                    dangerWeight: 2f,
                    actionId: AidBlastBeatPlayer);
                sink.SubmitHazard(in hazard);
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_spreads, index + 1, _spreads, index, remaining);
            _spreads[--_count] = default;
        }
    }

    private sealed class BrutalRainComponent : EncounterComponent
    {
        private bool _active;
        private ulong _targetId;
        private float _startSec;
        private float _endSec;
        private int _castCount;
        private int _satisfiedExtra;

        public BrutalRainComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _active = false;
            _targetId = 0UL;
            _startSec = 0f;
            _endSec = 0f;
            _castCount = 0;
            _satisfiedExtra = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedHeadmarkerId(IconShareMulti);
            sink.RegisterOwnedActionId(AidBrutalRain);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidSatisfied && actor.DataId == OidVampFatale)
                _satisfiedExtra = status.ExtraParam / 4;
        }

        public override void OnEventIcon(in EncounterActor actor, uint iconId, ulong targetEntityId, float nowSec)
        {
            if (iconId != IconShareMulti || targetEntityId == 0UL)
                return;

            _active = true;
            _targetId = targetEntityId;
            _startSec = nowSec;
            _endSec = nowSec + 5.1f;
            _castCount = 0;
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!_active || cast.ActionId != AidBrutalRain)
                return;

            _castCount++;
            if (_castCount >= 3 + _satisfiedExtra)
            {
                _active = false;
                _castCount = 0;
            }
            else
            {
                _endSec = nowSec + 1.5f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (world.HasPrimaryBoss && world.TryGetStatus(world.PrimaryBoss.EntityId, SidSatisfied, out var sat))
                _satisfiedExtra = sat.ExtraParam / 4;

            if (_active && world.NowSec > _endSec + 1.5f)
            {
                _active = false;
                _castCount = 0;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_active || _targetId == 0UL)
                return;
            if (!world.TryFindActor(_targetId, out var target) || target.IsDead)
                return;

            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Mitigation,
                SourceEntityId = world.PrimaryBoss.EntityId,
                TargetEntityId = _targetId,
                ActionOrStatusId = AidBrutalRain,
                TriggerAtSec = _endSec,
                Severity = 3,
                HintCode = "brutal_rain_stack"
            });

            if (_targetId == world.Player.EntityId)
                return;

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.StackOnAlly,
                TargetXZ = target.PosXZ,
                RadiusYalms = 4.8f,
                TargetEntityId = _targetId,
                TargetPartyMask = PartyBitMask.All8,
                Weight = 5f,
                StartSec = _startSec,
                EndSec = _endSec,
                IsMandatory = true
            });
        }
    }

    private sealed class CoffinfillerComponent : EncounterComponent
    {
        private struct RectCast
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Length;
            public float StartSec;
            public float EndSec;
        }

        private readonly RectCast[] _casts = new RectCast[16];
        private int _count;

        public CoffinfillerComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_casts, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCoffinfillerLong);
            sink.RegisterOwnedActionId(AidCoffinfillerMed);
            sink.RegisterOwnedActionId(AidCoffinfillerShort);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var len = cast.ActionId switch
            {
                AidCoffinfillerLong => 32f,
                AidCoffinfillerMed => 22f,
                AidCoffinfillerShort => 12f,
                _ => 0f
            };
            if (len <= 0f || _count >= _casts.Length)
                return;

            _casts[_count++] = new RectCast
            {
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                Length = len,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
            };
            SortByEnd();
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidCoffinfillerLong && cast.ActionId != AidCoffinfillerMed && cast.ActionId != AidCoffinfillerShort)
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _casts[i].EndSec + 0.2f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var max = _count < 4 ? _count : 4;
            for (var i = 0; i < max; i++)
            {
                ref readonly var c = ref _casts[i];
                var id = c.ActionId ^ unchecked((uint)c.CasterId);
                var hazard = HazardSpec.Rect(c.OriginXZ, c.FacingRad, c.Length, 2.5f, c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: id, dangerWeight: i < 2 ? 2f : 1f, actionId: c.ActionId);
                if (i < 2)
                    sink.SubmitHazard(in hazard);
                else
                    sink.SubmitFutureHazard(in hazard);
            }
        }

        private void SortByEnd()
        {
            for (var i = 1; i < _count; i++)
            {
                var key = _casts[i];
                var j = i - 1;
                while (j >= 0 && _casts[j].EndSec > key.EndSec)
                {
                    _casts[j + 1] = _casts[j];
                    j--;
                }
                _casts[j + 1] = key;
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_casts, index + 1, _casts, index, remaining);
            _casts[--_count] = default;
        }
    }

    private sealed class HalfMoonComponent : EncounterComponent
    {
        private const float HalfAngle = MathF.PI * 0.5f;

        private struct ConeCast
        {
            public ulong CasterId;
            public uint ActionId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float Radius;
            public float StartSec;
            public float EndSec;
        }

        private readonly ArenaChangesComponent _arena;
        private readonly ConeCast[] _casts = new ConeCast[8];
        private int _count;

        public HalfMoonComponent(EncounterModule module, ArenaChangesComponent arena) : base(module)
        {
            _arena = arena;
        }

        public override void Reset()
        {
            Array.Clear(_casts, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidHalfMoonLL);
            sink.RegisterOwnedActionId(AidHalfMoonLR);
            sink.RegisterOwnedActionId(AidHalfMoonBigLL);
            sink.RegisterOwnedActionId(AidHalfMoonBigLR);
            sink.RegisterOwnedActionId(AidHalfMoonRR);
            sink.RegisterOwnedActionId(AidHalfMoonRL);
            sink.RegisterOwnedActionId(AidHalfMoonBigRR);
            sink.RegisterOwnedActionId(AidHalfMoonBigRL);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            var radius = cast.ActionId switch
            {
                AidHalfMoonLL or AidHalfMoonLR or AidHalfMoonRR or AidHalfMoonRL => 60f,
                AidHalfMoonBigLL or AidHalfMoonBigLR or AidHalfMoonBigRR or AidHalfMoonBigRL => 64f,
                _ => 0f
            };
            if (radius <= 0f || _count >= _casts.Length)
                return;

            _casts[_count++] = new ConeCast
            {
                CasterId = caster.EntityId,
                ActionId = cast.ActionId,
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                Radius = radius,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
            };
            SortByEnd();
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!IsHalfMoon(cast.ActionId))
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == caster.EntityId && _casts[i].ActionId == cast.ActionId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _casts[i].EndSec + 0.25f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var isMelee = world.Player.Role == JobRole.Tank || world.Player.Role == JobRole.MeleeDps;
            ref readonly var first = ref _casts[0];
            var firstId = first.ActionId ^ unchecked((uint)first.CasterId);
            var firstHazard = HazardSpec.Cone(first.OriginXZ, first.FacingRad, first.Radius, HalfAngle, first.StartSec, first.EndSec, ownerEntityId: first.CasterId, id: firstId, dangerWeight: 2.5f, actionId: first.ActionId);

            if (_arena.Active && isMelee && first.EndSec - 2.5f > world.NowSec)
                sink.SubmitFutureHazard(in firstHazard);
            else
                sink.SubmitHazard(in firstHazard);

            if (_count > 1)
            {
                ref readonly var second = ref _casts[1];
                var secondId = second.ActionId ^ unchecked((uint)second.CasterId);
                var secondHazard = HazardSpec.Cone(second.OriginXZ, second.FacingRad, second.Radius, HalfAngle, second.StartSec, second.EndSec, ownerEntityId: second.CasterId, id: secondId, dangerWeight: 1.5f, actionId: second.ActionId);
                sink.SubmitFutureHazard(in secondHazard);
            }
        }

        private static bool IsHalfMoon(uint actionId) => actionId is
            AidHalfMoonLL or AidHalfMoonLR or AidHalfMoonBigLL or AidHalfMoonBigLR or
            AidHalfMoonRR or AidHalfMoonRL or AidHalfMoonBigRR or AidHalfMoonBigRL;

        private void SortByEnd()
        {
            for (var i = 1; i < _count; i++)
            {
                var key = _casts[i];
                var j = i - 1;
                while (j >= 0 && _casts[j].EndSec > key.EndSec)
                {
                    _casts[j + 1] = _casts[j];
                    j--;
                }
                _casts[j + 1] = key;
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_casts, index + 1, _casts, index, remaining);
            _casts[--_count] = default;
        }
    }

    private sealed class AetherlettingConeComponent : EncounterComponent
    {
        private const float HalfAngle = 22.5f * DegToRad;

        private struct ConeCast
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly ConeCast[] _casts = new ConeCast[16];
        private int _count;

        public AetherlettingConeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_casts, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAetherlettingCone);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidAetherlettingCone || _count >= _casts.Length)
                return;

            _casts[_count++] = new ConeCast
            {
                CasterId = caster.EntityId,
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 9f
            };
            SortByEnd();
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidAetherlettingCone)
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == caster.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _casts[i].EndSec + 0.25f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var max = _count < 4 ? _count : 4;
            for (var i = 0; i < max; i++)
            {
                ref readonly var c = ref _casts[i];
                var id = AidAetherlettingCone ^ unchecked((uint)c.CasterId);
                var hazard = HazardSpec.Cone(c.OriginXZ, c.FacingRad, 40f, HalfAngle, c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: id, dangerWeight: i < 2 ? 2.5f : 1f, actionId: AidAetherlettingCone);
                if (i < 2)
                    sink.SubmitHazard(in hazard);
                else
                    sink.SubmitFutureHazard(in hazard);
            }
        }

        private void SortByEnd()
        {
            for (var i = 1; i < _count; i++)
            {
                var key = _casts[i];
                var j = i - 1;
                while (j >= 0 && _casts[j].EndSec > key.EndSec)
                {
                    _casts[j + 1] = _casts[j];
                    j--;
                }
                _casts[j + 1] = key;
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_casts, index + 1, _casts, index, remaining);
            _casts[--_count] = default;
        }
    }

    private sealed class AetherlettingPuddleComponent : EncounterComponent
    {
        private static readonly float[] HectorAnglesRad =
        [
            157.5f * DegToRad,  // 0: D4 (R2)
            112.5f * DegToRad,  // 1: H2
            67.5f * DegToRad,   // 2: D2 (M2)
            22.5f * DegToRad,   // 3: ST (OT)
            -22.5f * DegToRad,  // 4: MT
            -67.5f * DegToRad,  // 5: D3 (R1)
            -112.5f * DegToRad, // 6: H1
            -157.5f * DegToRad, // 7: D1 (M1)
        ];

        private struct SpreadEntry
        {
            public ulong CasterId;
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly ArenaChangesComponent _arena;
        private readonly SpreadEntry[] _spreads = new SpreadEntry[8];
        private int _count;

        public int NumFinishedSpreads { get; private set; }

        public AetherlettingPuddleComponent(EncounterModule module, ArenaChangesComponent arena) : base(module)
        {
            _arena = arena;
        }

        public override void Reset()
        {
            Array.Clear(_spreads, 0, _count);
            _count = 0;
            NumFinishedSpreads = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAetherlettingPuddle);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidAetherlettingCast)
            {
                NumFinishedSpreads = 0;
                return;
            }
            if (cast.ActionId != AidAetherlettingPuddle || _count >= _spreads.Length)
                return;

            var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            if (targetId == 0UL)
                return;

            _spreads[_count++] = new SpreadEntry
            {
                CasterId = caster.EntityId,
                TargetId = targetId,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidAetherlettingPuddle)
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_spreads[i].CasterId == caster.EntityId)
                {
                    RemoveAt(i);
                    NumFinishedSpreads++;
                }
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _spreads[i].EndSec + 0.25f)
                {
                    RemoveAt(i);
                    NumFinishedSpreads++;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var selfId = world.Player.EntityId;
            var selfTargeted = false;
            var selfStart = 0f;
            var selfEnd = 0f;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var s = ref _spreads[i];
                if (s.TargetId == selfId)
                {
                    selfTargeted = true;
                    selfStart = s.StartSec;
                    selfEnd = s.EndSec;
                    continue;
                }
                if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                    continue;

                var id = AidAetherlettingPuddle ^ unchecked((uint)s.TargetId);
                var hazard = HazardSpec.Circle(
                    target.PosXZ,
                    6f,
                    s.StartSec,
                    s.EndSec,
                    HazardCertainty.AllyOwnedDynamic,
                    s.TargetId,
                    id,
                    dangerWeight: 2f,
                    actionId: AidAetherlettingPuddle);
                sink.SubmitHazard(in hazard);
            }

            if (!selfTargeted)
                return;

            var idx = world.Player.PartyPosition switch
            {
                PartyPosition.MT => 4,
                PartyPosition.ST => 3,
                PartyPosition.H1 => 6,
                PartyPosition.H2 => 1,
                PartyPosition.D1 => 7,
                PartyPosition.D2 => 2,
                PartyPosition.D3 => 5,
                PartyPosition.D4 => 0,
                _ => -1
            };

            if (idx >= 0)
            {
                var baitPos = _arena.Center + MechanicsMath.DirectionFromFacing(HectorAnglesRad[idx]) * 18f;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = baitPos,
                    RadiusYalms = 1.5f,
                    TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                    Weight = 4f,
                    StartSec = selfStart,
                    EndSec = selfEnd,
                    IsMandatory = false
                });
            }
            else
            {
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.StayOutside,
                    TargetXZ = _arena.Center,
                    RadiusYalms = 18.5f,
                    TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                    Weight = 3f,
                    StartSec = selfStart,
                    EndSec = selfEnd,
                    IsMandatory = false
                });
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_spreads, index + 1, _spreads, index, remaining);
            _spreads[--_count] = default;
        }
    }

    private sealed class AetherlettingCrossComponent : EncounterComponent
    {
        private struct CrossCast
        {
            public ulong CasterId;
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly AetherlettingPuddleComponent _puddles;
        private readonly CrossCast[] _casts = new CrossCast[16];
        private int _count;

        public AetherlettingCrossComponent(EncounterModule module, AetherlettingPuddleComponent puddles) : base(module)
        {
            _puddles = puddles;
        }

        public override void Reset()
        {
            Array.Clear(_casts, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidAetherlettingCross);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidAetherlettingCross || _count >= _casts.Length)
                return;

            _casts[_count++] = new CrossCast
            {
                CasterId = caster.EntityId,
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 14f
            };
            SortByEnd();
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidAetherlettingCross)
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_casts[i].CasterId == caster.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _casts[i].EndSec + 0.25f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var gateOpen = _puddles.NumFinishedSpreads >= 8 || (_casts[0].EndSec - world.NowSec <= 6f);
            if (!gateOpen)
                return;

            var max = _count < 4 ? _count : 4;
            for (var i = 0; i < max; i++)
            {
                ref readonly var c = ref _casts[i];
                var id = AidAetherlettingCross ^ unchecked((uint)c.CasterId);
                var hazard = HazardSpec.Cross(c.OriginXZ, c.FacingRad, 40f, 5f, c.StartSec, c.EndSec, ownerEntityId: c.CasterId, id: id, dangerWeight: i < 2 ? 2.5f : 1f, actionId: AidAetherlettingCross);
                if (i < 2)
                    sink.SubmitHazard(in hazard);
                else
                    sink.SubmitFutureHazard(in hazard);
            }
        }

        private void SortByEnd()
        {
            for (var i = 1; i < _count; i++)
            {
                var key = _casts[i];
                var j = i - 1;
                while (j >= 0 && _casts[j].EndSec > key.EndSec)
                {
                    _casts[j + 1] = _casts[j];
                    j--;
                }
                _casts[j + 1] = key;
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_casts, index + 1, _casts, index, remaining);
            _casts[--_count] = default;
        }
    }

    private sealed class PlummetTowerComponent : EncounterComponent
    {
        private struct TowerEntry
        {
            public ulong CasterId;
            public Vector2 PosXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly TowerEntry[] _towers = new TowerEntry[8];
        private int _count;

        public PlummetTowerComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_towers, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidPlummet);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidPlummet || _count >= _towers.Length)
                return;

            _towers[_count++] = new TowerEntry
            {
                CasterId = caster.EntityId,
                PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidPlummet)
                return;

            for (var i = _count - 1; i >= 0; i--)
            {
                if (_towers[i].CasterId == caster.EntityId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _towers[i].EndSec + 0.25f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            var tankMask = PartyBitMask.Empty;
            var nonTankMask = PartyBitMask.Empty;
            for (var i = 0; i < world.Party.Length; i++)
            {
                var slot = world.Party[i].PartySlot >= 0 ? world.Party[i].PartySlot : i;
                if (world.Party[i].Role == JobRole.Tank)
                    tankMask = tankMask.With(slot);
                else
                    nonTankMask = nonTankMask.With(slot);
            }

            if (_count >= 2)
            {
                var slots = default(SlotCandidateBuffer8);
                var n = _count < 8 ? _count : 8;
                for (var i = 0; i < n; i++)
                {
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = _towers[i].PosXZ,
                        CoreRadiusYalms = 3f,
                        AllowedPositions = PartyPositionMask.MT | PartyPositionMask.ST,
                        ForbiddenPartyMask = nonTankMask,
                        IsVitalSlot = true
                    };
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidPlummet,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)n,
                    Slots = slots,
                    ResolveAtSec = _towers[0].EndSec,
                    AllowedPartyMask = tankMask
                });
            }

            for (var i = 0; i < _count; i++)
            {
                ref readonly var t = ref _towers[i];
                var id = AidPlummet ^ unchecked((uint)t.CasterId);

                if (world.Player.Role == JobRole.Tank && _count == 1)
                {
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = t.PosXZ,
                        RadiusYalms = 3f,
                        TargetPartyMask = tankMask,
                        Weight = 5f,
                        StartSec = t.StartSec,
                        EndSec = t.EndSec,
                        IsMandatory = true
                    });
                }
                else if (world.Player.Role != JobRole.Tank)
                {
                    var avoidMask = !nonTankMask.IsEmpty ? nonTankMask : PartyBitMask.All8;
                    var avoid = HazardSpec.Circle(t.PosXZ, 3f, t.StartSec, t.EndSec, targetPartyMask: avoidMask, id: id, dangerWeight: 2f, actionId: AidPlummet);
                    sink.SubmitHazard(in avoid);
                }
            }
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_towers, index + 1, _towers, index, remaining);
            _towers[--_count] = default;
        }
    }

    private sealed class ElectrocutionComponent : EncounterComponent
    {
        private bool _casting;
        private ulong _casterId;
        private Vector2 _castPos;
        private float _castStartSec;
        private float _castEndSec;

        private bool _showVoidzone;
        private bool _voidzoneActive;
        private Vector2 _doornailPos;
        private float _growStartSec;
        private bool _hasGrowStart;
        private float _voidzoneEndSec;

        public ElectrocutionComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            _casting = false;
            _casterId = 0UL;
            _castPos = Vector2.Zero;
            _castStartSec = 0f;
            _castEndSec = 0f;
            _showVoidzone = false;
            _voidzoneActive = false;
            _doornailPos = Vector2.Zero;
            _growStartSec = 0f;
            _hasGrowStart = false;
            _voidzoneEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidElectrocution);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidElectrocution)
                return;

            _casting = true;
            _casterId = caster.EntityId;
            _castPos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            _castStartSec = nowSec;
            _castEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidElectrocution)
                return;

            _casting = false;
            _doornailPos = caster.PosXZ;
            _showVoidzone = true;
            _voidzoneEndSec = nowSec + 40f;
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index < 0x12 || mapEffect.Index > 0x19)
                return;

            if (mapEffect.State == 0x00200010u)
            {
                _voidzoneActive = true;
            }
            else if (mapEffect.State == 0x00080004u)
            {
                _showVoidzone = false;
                _voidzoneActive = false;
                _hasGrowStart = false;
                _voidzoneEndSec = 0f;
            }
        }

        public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
        {
            var state = ((uint)param1 << 16) | param2;
            if (state == 0x00100020u)
            {
                _growStartSec = nowSec;
                _hasGrowStart = true;
                _voidzoneEndSec = nowSec + 20f;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_casting && world.NowSec > _castEndSec + 0.25f)
                _casting = false;
            if (_showVoidzone || _voidzoneActive)
            {
                if (_voidzoneEndSec <= 0f)
                    _voidzoneEndSec = world.NowSec + 40f;
                else if (world.NowSec > _voidzoneEndSec)
                {
                    _showVoidzone = false;
                    _voidzoneActive = false;
                    _hasGrowStart = false;
                    _voidzoneEndSec = 0f;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_casting)
            {
                var castHazard = HazardSpec.Circle(_castPos, 3f, _castStartSec, _castEndSec, ownerEntityId: _casterId, id: AidElectrocution, dangerWeight: 2f, actionId: AidElectrocution);
                sink.SubmitHazard(in castHazard);
            }

            if (!_showVoidzone)
                return;

            var radius = 3f;
            if (_voidzoneActive && _hasGrowStart)
            {
                var elapsed = world.NowSec - _growStartSec;
                if (elapsed > 0f)
                    radius = MathF.Min(10f, 3f + elapsed * 0.5f);
            }

            var voidzone = HazardSpec.Circle(_doornailPos, radius, world.NowSec, world.NowSec + 1f, id: 0x90E1ECu, dangerWeight: 2f, actionId: AidElectrocution);
            sink.SubmitHazard(in voidzone);
        }
    }

    private sealed class GravegrazerComponent : EncounterComponent
    {
        private readonly ArenaChangesComponent _arena;
        private readonly ulong[] _smallIds = new ulong[16];
        private readonly ulong[] _bigIds = new ulong[16];
        private int _smallCount;
        private int _bigCount;

        public GravegrazerComponent(EncounterModule module, ArenaChangesComponent arena) : base(module)
        {
            _arena = arena;
        }

        public override void Reset()
        {
            Array.Clear(_smallIds, 0, _smallCount);
            Array.Clear(_bigIds, 0, _bigCount);
            _smallCount = 0;
            _bigCount = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGravegrazerBig);
            sink.RegisterOwnedActionId(AidGravegrazerSmall);
        }

        public override void OnActorCreated(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidNeckbiter)
                AddId(_smallIds, ref _smallCount, actor.EntityId);
            else if (actor.DataId == OidCoffinmakerSmall)
                AddId(_bigIds, ref _bigCount, actor.EntityId);
        }

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec)
        {
            if (actor.DataId == OidNeckbiter)
                RemoveId(_smallIds, ref _smallCount, actor.EntityId);
            else if (actor.DataId == OidCoffinmakerSmall)
                RemoveId(_bigIds, ref _bigCount, actor.EntityId);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_arena.Active)
                return;

            var end = world.NowSec + 1f;
            for (var i = 0; i < _smallCount; i++)
            {
                if (!world.TryFindActor(_smallIds[i], out var actor) || actor.IsDead)
                    continue;
                var id = AidGravegrazerSmall ^ unchecked((uint)actor.EntityId);
                var hazard = HazardSpec.Rect(actor.PosXZ, actor.FacingRad, 10f, 2.5f, world.NowSec, end, ownerEntityId: actor.EntityId, id: id, dangerWeight: 2f, actionId: AidGravegrazerSmall);
                sink.SubmitHazard(in hazard);
            }

            for (var i = 0; i < _bigCount; i++)
            {
                if (!world.TryFindActor(_bigIds[i], out var actor) || actor.IsDead)
                    continue;
                var id = AidGravegrazerBig ^ unchecked((uint)actor.EntityId);
                var hazard = HazardSpec.Rect(actor.PosXZ, actor.FacingRad, 20f, 2.5f, world.NowSec, end, ownerEntityId: actor.EntityId, id: id, dangerWeight: 2f, actionId: AidGravegrazerBig);
                sink.SubmitHazard(in hazard);
            }
        }

        private static void AddId(ulong[] ids, ref int count, ulong entityId)
        {
            for (var i = 0; i < count; i++)
            {
                if (ids[i] == entityId)
                    return;
            }
            if (count < ids.Length)
                ids[count++] = entityId;
        }

        private static void RemoveId(ulong[] ids, ref int count, ulong entityId)
        {
            for (var i = count - 1; i >= 0; i--)
            {
                if (ids[i] != entityId)
                    continue;
                var remaining = count - i - 1;
                if (remaining > 0)
                    Array.Copy(ids, i + 1, ids, i, remaining);
                ids[--count] = 0UL;
                return;
            }
        }
    }

    private sealed class HellInACellComponent : EncounterComponent
    {
        private const float UltrasonicTankHalfAngle = 50f * DegToRad;
        private const float UltrasonicRestHalfAngle = 22.5f * DegToRad;

        private struct TowerEntry
        {
            public ulong CasterId;
            public Vector2 PosXZ;
            public float StartSec;
            public float EndSec;
            public float CwAngle;
        }

        private struct BaitEntry
        {
            public ulong SourceId;
            public ulong TargetId;
            public uint ActionId;
            public float HalfAngle;
            public float StartSec;
            public float EndSec;
        }

        private readonly ArenaChangesComponent _arena;
        private readonly TowerEntry[] _towers = new TowerEntry[4];
        private int _towerCount;
        private int _towerCastsResolved;
        private PartyBitMask _soakedMask;

        private readonly BaitEntry[] _baits = new BaitEntry[4];
        private int _baitCount;

        public HellInACellComponent(EncounterModule module, ArenaChangesComponent arena) : base(module)
        {
            _arena = arena;
        }

        public override void Reset()
        {
            Array.Clear(_towers, 0, _towerCount);
            _towerCount = 0;
            _towerCastsResolved = 0;
            _soakedMask = PartyBitMask.Empty;
            Array.Clear(_baits, 0, _baitCount);
            _baitCount = 0;
            _pendingSpreadBaits = false;
            _pendingSpreadSourceId = 0UL;
            _pendingSpreadStart = 0f;
            _pendingSpreadEnd = 0f;
            _pendingAmpBait = false;
            _pendingAmpSourceId = 0UL;
            _pendingAmpStart = 0f;
            _pendingAmpEnd = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBloodyBondage);
            sink.RegisterOwnedActionId(AidUltrasonicSpreadCast);
            sink.RegisterOwnedActionId(AidUltrasonicSpreadTank);
            sink.RegisterOwnedActionId(AidUltrasonicSpreadRest);
            sink.RegisterOwnedActionId(AidUltrasonicAmpCast);
            sink.RegisterOwnedActionId(AidUltrasonicAmp);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidHellAwaits && actor.PartySlot >= 0)
                _soakedMask = _soakedMask.With(actor.PartySlot);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (status.StatusId == SidHellAwaits && actor.PartySlot >= 0)
                _soakedMask = _soakedMask.Without(actor.PartySlot);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidBloodyBondage && _towerCount < _towers.Length)
            {
                var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
                _towers[_towerCount++] = new TowerEntry
                {
                    CasterId = caster.EntityId,
                    PosXZ = pos,
                    StartSec = nowSec,
                    EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f,
                    CwAngle = MechanicsMath.ClockwiseAngleAround(_arena.Center, MechanicsMath.TrueNorthXZ, pos)
                };
                if (_towerCount == 4)
                    SortTowersClockwise();
                return;
            }

            if (cast.ActionId == AidUltrasonicSpreadCast)
            {
                QueueUltrasonicSpreadBaits(caster.EntityId, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f);
                return;
            }

            if (cast.ActionId == AidUltrasonicAmpCast)
            {
                QueueUltrasonicAmpBait(caster.EntityId, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f);
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidBloodyBondage)
                return;

            for (var i = _towerCount - 1; i >= 0; i--)
            {
                if (_towers[i].CasterId == caster.EntityId)
                {
                    RemoveTowerAt(i);
                    _towerCastsResolved++;
                }
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId == AidUltrasonicSpreadTank)
                RemoveBaitsByAction(AidUltrasonicSpreadTank);
            else if (cast.ActionId == AidUltrasonicSpreadRest)
                RemoveBaitsByAction(AidUltrasonicSpreadRest);
            else if (cast.ActionId == AidUltrasonicAmp)
                RemoveBaitsByAction(AidUltrasonicAmp);
        }

        private bool _pendingSpreadBaits;
        private ulong _pendingSpreadSourceId;
        private float _pendingSpreadStart;
        private float _pendingSpreadEnd;

        private bool _pendingAmpBait;
        private ulong _pendingAmpSourceId;
        private float _pendingAmpStart;
        private float _pendingAmpEnd;

        private void QueueUltrasonicSpreadBaits(ulong sourceId, float startSec, float endSec)
        {
            _pendingSpreadBaits = true;
            _pendingSpreadSourceId = sourceId;
            _pendingSpreadStart = startSec;
            _pendingSpreadEnd = endSec;
        }

        private void QueueUltrasonicAmpBait(ulong sourceId, float startSec, float endSec)
        {
            _pendingAmpBait = true;
            _pendingAmpSourceId = sourceId;
            _pendingAmpStart = startSec;
            _pendingAmpEnd = endSec;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_pendingSpreadBaits)
            {
                _pendingSpreadBaits = false;
                var tankAdded = false;
                var healerAdded = false;
                var dpsAdded = false;

                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (m.IsDead)
                        continue;
                    if (world.TryGetStatus(m.EntityId, SidHellAwaits, out var s) && s.RemainingSec >= 1f)
                        continue;

                    if (m.Role == JobRole.Tank && !tankAdded)
                    {
                        AddBait(_pendingSpreadSourceId, m.EntityId, AidUltrasonicSpreadTank, UltrasonicTankHalfAngle, _pendingSpreadStart, _pendingSpreadEnd);
                        tankAdded = true;
                    }
                    else if (m.Role == JobRole.Healer && !healerAdded)
                    {
                        AddBait(_pendingSpreadSourceId, m.EntityId, AidUltrasonicSpreadRest, UltrasonicRestHalfAngle, _pendingSpreadStart, _pendingSpreadEnd);
                        healerAdded = true;
                    }
                    else if (m.Role is JobRole.MeleeDps or JobRole.RangedDps or JobRole.MagicDps && !dpsAdded)
                    {
                        AddBait(_pendingSpreadSourceId, m.EntityId, AidUltrasonicSpreadRest, UltrasonicRestHalfAngle, _pendingSpreadStart, _pendingSpreadEnd);
                        dpsAdded = true;
                    }
                }
            }

            if (_pendingAmpBait)
            {
                _pendingAmpBait = false;
                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (m.IsDead || m.Role != JobRole.Tank)
                        continue;
                    if (world.HasStatus(m.EntityId, SidHellAwaits))
                        continue;

                    AddBait(_pendingAmpSourceId, m.EntityId, AidUltrasonicAmp, UltrasonicTankHalfAngle, _pendingAmpStart, _pendingAmpEnd);
                    break;
                }
            }

            for (var i = _towerCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _towers[i].EndSec + 0.5f)
                {
                    RemoveTowerAt(i);
                    _towerCastsResolved++;
                }
            }

            for (var i = _baitCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _baits[i].EndSec + 0.5f)
                    RemoveBaitAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            EmitTowers(in world, sink);
            EmitCharnelCells(in world, sink);
            EmitUltrasonicBaits(in world, sink);
        }

        private void EmitTowers(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_towerCount == 0)
                return;

            var allowedMask = PartyBitMask.All8 & ~_soakedMask;
            var activeLp = (_towerCastsResolved / 4) + 1;

            if (_towerCount == 4)
            {
                var slots = default(SlotCandidateBuffer8);
                slots[0] = MakeTowerSlot(0, _towers[0].PosXZ, PartyPositionMask.MT | PartyPositionMask.ST, _soakedMask);
                slots[1] = MakeTowerSlot(1, _towers[1].PosXZ, PartyPositionMask.H1 | PartyPositionMask.H2, _soakedMask);
                slots[2] = MakeTowerSlot(2, _towers[2].PosXZ, PartyPositionMask.D1 | PartyPositionMask.D2, _soakedMask);
                slots[3] = MakeTowerSlot(3, _towers[3].PosXZ, PartyPositionMask.D3 | PartyPositionMask.D4, _soakedMask);

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidBloodyBondage,
                    StageIndex = (byte)(activeLp - 1),
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = 4,
                    Slots = slots,
                    ResolveAtSec = _towers[0].EndSec,
                    AllowedPartyMask = allowedMask
                });

                var selfLp = GetLightParty(world.Player.PartyPosition);
                var selfTowerIdx = GetTowerIndex(world.Player.PartyPosition);
                var selfSoaked = world.PlayerSlot >= 0 && _soakedMask.Has(world.PlayerSlot);

                if (!selfSoaked && selfLp == activeLp && selfTowerIdx >= 0)
                {
                    ref readonly var t = ref _towers[selfTowerIdx];
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.SoakDisk,
                        TargetXZ = t.PosXZ,
                        RadiusYalms = 4f,
                        TargetPartyMask = PartyBitMask.FromSlot(world.PlayerSlot),
                        Weight = 5f,
                        StartSec = t.StartSec,
                        EndSec = t.EndSec,
                        IsMandatory = true
                    });
                    return;
                }

                if (selfSoaked || (selfLp > 0 && selfLp != activeLp))
                {
                    for (var i = 0; i < _towerCount; i++)
                    {
                        ref readonly var t = ref _towers[i];
                        var avoid = HazardSpec.Circle(t.PosXZ, 4f, t.StartSec, t.EndSec, targetPartyMask: PartyBitMask.FromSlot(world.PlayerSlot), id: AidBloodyBondage ^ unchecked((uint)t.CasterId), dangerWeight: 2f, actionId: AidBloodyBondage);
                        sink.SubmitHazard(in avoid);
                    }
                    return;
                }
            }

            if (_towerCount == 1)
            {
                ref readonly var t = ref _towers[0];
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = t.PosXZ,
                    RadiusYalms = 4f,
                    TargetPartyMask = allowedMask,
                    Weight = 4f,
                    StartSec = t.StartSec,
                    EndSec = t.EndSec,
                    IsMandatory = true
                });
            }
            else if (_towerCount >= 2)
            {
                var slots = default(SlotCandidateBuffer8);
                var n = _towerCount < 8 ? _towerCount : 8;
                var resolveSec = _towers[0].EndSec;
                for (var i = 0; i < n; i++)
                {
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = _towers[i].PosXZ,
                        CoreRadiusYalms = 4f,
                        AllowedPositions = PartyPositionMask.All,
                        ForbiddenPartyMask = ~allowedMask & PartyBitMask.All8,
                        IsVitalSlot = true
                    };
                    if (_towers[i].EndSec < resolveSec)
                        resolveSec = _towers[i].EndSec;
                }
                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidBloodyBondage,
                    StageIndex = 0,
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = (byte)n,
                    Slots = slots,
                    ResolveAtSec = resolveSec,
                    AllowedPartyMask = allowedMask
                });
            }
        }

        private static void EmitCharnelCells(in EncounterWorldView world, IMechanicSink sink)
        {
            uint playerCellSid = 0u;
            for (var s = SidHellInACellFirst; s <= SidHellInACellLast; s++)
            {
                if (world.HasStatus(world.Player.EntityId, s))
                {
                    playerCellSid = SidHeelOfTheCellFirst + (s - SidHellInACellFirst);
                    break;
                }
            }

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.IsDead || !actor.IsTargetable)
                    continue;
                if (actor.DataId != OidCharnelCell && actor.DataId != OidCharnelCell1 && actor.DataId != OidCharnelCell2)
                    continue;

                if (playerCellSid != 0u)
                {
                    var isMatch = world.HasStatus(actor.EntityId, playerCellSid);
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = actor.DataId,
                        Kind = isMatch ? PriorityTargetKind.FocusAdd : PriorityTargetKind.Forbidden,
                        Priority = isMatch ? 25 : 0,
                        ReasonCode = isMatch ? "charnel_cell_match" : "charnel_cell_locked"
                    });
                }
                else
                {
                    sink.SubmitPriorityTarget(new PriorityTargetSpec
                    {
                        EntityId = actor.EntityId,
                        DataId = actor.DataId,
                        Kind = PriorityTargetKind.FocusAdd,
                        Priority = 10,
                        ReasonCode = "charnel_cell"
                    });
                }
            }
        }

        private void EmitUltrasonicBaits(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            for (var i = 0; i < _baitCount; i++)
            {
                ref readonly var b = ref _baits[i];
                if (b.TargetId == selfId)
                    continue;
                if (!world.TryFindActor(b.SourceId, out var src))
                    continue;
                if (!world.TryFindActor(b.TargetId, out var tgt) || tgt.IsDead)
                    continue;

                var facing = MechanicsMath.FacingBetween(src.PosXZ, tgt.PosXZ);
                var id = b.ActionId ^ unchecked((uint)b.TargetId);
                var hazard = HazardSpec.Cone(
                    src.PosXZ,
                    facing,
                    40f,
                    b.HalfAngle,
                    b.StartSec,
                    b.EndSec,
                    HazardCertainty.AllyOwnedDynamic,
                    b.SourceId,
                    id,
                    dangerWeight: 2f,
                    actionId: b.ActionId);
                sink.SubmitHazard(in hazard);
            }
        }

        private void AddBait(ulong sourceId, ulong targetId, uint actionId, float halfAngle, float startSec, float endSec)
        {
            if (_baitCount >= _baits.Length)
                return;
            _baits[_baitCount++] = new BaitEntry
            {
                SourceId = sourceId,
                TargetId = targetId,
                ActionId = actionId,
                HalfAngle = halfAngle,
                StartSec = startSec,
                EndSec = endSec
            };
        }

        private static SlotCandidateSpec MakeTowerSlot(byte idx, Vector2 pos, PartyPositionMask allowed, PartyBitMask forbidden) =>
            new()
            {
                SlotIndex = idx,
                AnchorXZ = pos,
                CoreRadiusYalms = 4f,
                AllowedPositions = allowed,
                ForbiddenPartyMask = forbidden,
                IsVitalSlot = true
            };

        private static int GetTowerIndex(PartyPosition pos) => pos switch
        {
            PartyPosition.MT or PartyPosition.ST => 0,
            PartyPosition.H1 or PartyPosition.H2 => 1,
            PartyPosition.D1 or PartyPosition.D2 => 2,
            PartyPosition.D3 or PartyPosition.D4 => 3,
            _ => -1
        };

        private static int GetLightParty(PartyPosition pos) => pos switch
        {
            PartyPosition.MT or PartyPosition.D1 or PartyPosition.D3 or PartyPosition.H1 => 1,
            PartyPosition.ST or PartyPosition.D2 or PartyPosition.D4 or PartyPosition.H2 => 2,
            _ => 0
        };

        private void SortTowersClockwise()
        {
            for (var i = 1; i < _towerCount; i++)
            {
                var key = _towers[i];
                var j = i - 1;
                while (j >= 0 && _towers[j].CwAngle > key.CwAngle)
                {
                    _towers[j + 1] = _towers[j];
                    j--;
                }
                _towers[j + 1] = key;
            }
        }

        private void RemoveTowerAt(int index)
        {
            var remaining = _towerCount - index - 1;
            if (remaining > 0)
                Array.Copy(_towers, index + 1, _towers, index, remaining);
            _towers[--_towerCount] = default;
        }

        private void RemoveBaitsByAction(uint actionId)
        {
            for (var i = _baitCount - 1; i >= 0; i--)
            {
                if (_baits[i].ActionId == actionId)
                    RemoveBaitAt(i);
            }
        }

        private void RemoveBaitAt(int index)
        {
            var remaining = _baitCount - index - 1;
            if (remaining > 0)
                Array.Copy(_baits, index + 1, _baits, index, remaining);
            _baits[--_baitCount] = default;
        }
    }

    private sealed class SanguineScratchComponent : EncounterComponent
    {
        private const float HalfAngle = 15f * DegToRad;
        private const float StepRad = 22.5f * DegToRad;

        private struct ScratchEntry
        {
            public Vector2 OriginXZ;
            public float FacingRad;
            public float StartSec;
            public float EndSec;
        }

        private readonly ScratchEntry[] _cones = new ScratchEntry[8];
        private int _count;
        private int _numCasts;

        public SanguineScratchComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_cones, 0, _count);
            _count = 0;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidSanguineScratchFirst);
            sink.RegisterOwnedActionId(AidSanguineScratchRest);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidSanguineScratchFirst || _count >= _cones.Length)
                return;

            _cones[_count++] = new ScratchEntry
            {
                OriginXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ,
                FacingRad = cast.RotationRad,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 3f
            };
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidSanguineScratchFirst && cast.ActionId != AidSanguineScratchRest)
                return;

            _numCasts++;
            if (_count == 0 || (_numCasts & 7) != 0)
                return;

            if (_numCasts == 40 || _numCasts == 80)
            {
                Array.Clear(_cones, 0, _count);
                _count = 0;
                return;
            }

            var nextEnd = nowSec + 2.4f;
            for (var i = 0; i < _count; i++)
            {
                _cones[i].FacingRad += StepRad;
                _cones[i].StartSec = nowSec;
                _cones[i].EndSec = nextEnd;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _cones[i].EndSec + 1.0f)
                {
                    _count--;
                    _cones[i] = _cones[_count];
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var c = ref _cones[i];
                var id = 0x905900u + (uint)i;
                var actionId = _numCasts < 8 ? AidSanguineScratchFirst : AidSanguineScratchRest;
                var hazard = HazardSpec.Cone(c.OriginXZ, c.FacingRad, 40f, HalfAngle, c.StartSec, c.EndSec, id: id, dangerWeight: 2.5f, actionId: actionId);
                sink.SubmitHazard(in hazard);

                if (i < 2)
                {
                    var next = HazardSpec.Cone(c.OriginXZ, c.FacingRad + StepRad, 40f, HalfAngle, c.EndSec, c.EndSec + 2.4f, id: 0x905940u + (uint)i, dangerWeight: 1f, actionId: AidSanguineScratchRest);
                    sink.SubmitFutureHazard(in next);
                }
            }
        }
    }

    private sealed class BreakdownWingComponent : EncounterComponent
    {
        private const float TetherLeashRadius = 10f;

        private struct BatEntry
        {
            public ulong EntityId;
            public Vector2 StartPos;
            public Vector2 EndPos;
        }

        private struct BlastEntry
        {
            public ulong BatId;
            public Vector2 OriginXZ;
            public bool IsDonut;
            public float StartSec;
            public float EndSec;
        }

        private readonly ArenaChangesComponent _arena;
        private readonly BatEntry[] _bats = new BatEntry[8];
        private int _batCount;
        private readonly BlastEntry[] _blasts = new BlastEntry[8];
        private int _blastCount;
        private readonly ulong[] _tetheredBatBySlot = new ulong[8];
        private int _numCasts;

        public BreakdownWingComponent(EncounterModule module, ArenaChangesComponent arena) : base(module)
        {
            _arena = arena;
        }

        public override void Reset()
        {
            Array.Clear(_bats, 0, _batCount);
            Array.Clear(_blasts, 0, _blastCount);
            Array.Clear(_tetheredBatBySlot, 0, _tetheredBatBySlot.Length);
            _batCount = 0;
            _blastCount = 0;
            _numCasts = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBreakdownDrop1);
            sink.RegisterOwnedActionId(AidBreakwingBeat1);
            sink.RegisterOwnedActionId(AidBreakdownDrop2);
            sink.RegisterOwnedActionId(AidBreakwingBeat2);
            sink.RegisterOwnedTetherId(TetherChains);
            sink.RegisterOwnedTetherId(TetherChainsStretched);
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.DataId != OidVampetteFatale)
                return;

            if (status.StatusId == SidVampetteDistance && status.ExtraParam == 0x4Bu)
            {
                if (_batCount < _bats.Length)
                {
                    var start = actor.PosXZ;
                    var end = _arena.Center - (start - _arena.Center);
                    _bats[_batCount++] = new BatEntry { EntityId = actor.EntityId, StartPos = start, EndPos = end };
                }
                return;
            }

            if (status.StatusId == SidVampettePattern && (status.ExtraParam == 0x426u || status.ExtraParam == 0x427u))
            {
                for (var i = 0; i < _batCount; i++)
                {
                    if (_bats[i].EntityId != actor.EntityId || _blastCount >= _blasts.Length)
                        continue;

                    _blasts[_blastCount++] = new BlastEntry
                    {
                        BatId = actor.EntityId,
                        OriginXZ = _numCasts == 0 ? _bats[i].EndPos : _bats[i].StartPos,
                        IsDonut = status.ExtraParam == 0x427u,
                        StartSec = nowSec,
                        EndSec = nowSec + 5.1f
                    };
                    return;
                }
            }
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherChains && tether.TetherId != TetherChainsStretched)
                return;
            if (source.PartySlot >= 0 && source.PartySlot < _tetheredBatBySlot.Length)
                _tetheredBatBySlot[source.PartySlot] = tether.TargetEntityId;
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherChains && tether.TetherId != TetherChainsStretched)
                return;
            if (source.PartySlot >= 0 && source.PartySlot < _tetheredBatBySlot.Length)
                _tetheredBatBySlot[source.PartySlot] = 0UL;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidBreakdownDrop1 or AidBreakdownDrop2 or AidBreakwingBeat1 or AidBreakwingBeat2)
            {
                _numCasts++;
                Array.Clear(_blasts, 0, _blastCount);
                _blastCount = 0;
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _blastCount - 1; i >= 0; i--)
            {
                if (world.NowSec > _blasts[i].EndSec + 0.5f)
                {
                    var remaining = _blastCount - i - 1;
                    if (remaining > 0)
                        Array.Copy(_blasts, i + 1, _blasts, i, remaining);
                    _blasts[--_blastCount] = default;
                }
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _blastCount; i++)
            {
                ref readonly var b = ref _blasts[i];
                var id = (b.IsDonut ? AidBreakwingBeat1 : AidBreakdownDrop1) ^ unchecked((uint)b.BatId);
                var hazard = b.IsDonut
                    ? HazardSpec.Donut(b.OriginXZ, 4f, 15f, b.StartSec, b.EndSec, ownerEntityId: b.BatId, id: id, dangerWeight: 2.5f, actionId: AidBreakwingBeat1)
                    : HazardSpec.Circle(b.OriginXZ, 7f, b.StartSec, b.EndSec, ownerEntityId: b.BatId, id: id, dangerWeight: 2.5f, actionId: AidBreakdownDrop1);
                sink.SubmitHazard(in hazard);
            }

            var selfSlot = world.PlayerSlot;
            if (selfSlot < 0 || selfSlot >= _tetheredBatBySlot.Length)
                return;

            var batId = _tetheredBatBySlot[selfSlot];
            if (batId == 0UL || !world.TryFindActor(batId, out var bat))
                return;

            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = bat.PosXZ,
                RadiusYalms = 7f,
                TargetPartyMask = PartyBitMask.FromSlot(selfSlot),
                Weight = 3f,
                StartSec = world.NowSec,
                EndSec = world.NowSec + 1f,
                IsMandatory = false
            });

            sink.SubmitRadarMarker(new RadarMarkerSpec
            {
                Id = TetherChains ^ unchecked((uint)batId),
                Kind = RadarMarkerKind.LineLink,
                PosXZ = world.Player.PosXZ,
                SecondaryXZ = bat.PosXZ,
                RadiusYalms = TetherLeashRadius,
                Label = "bat",
                ExpiresAtSec = world.NowSec + 0.5f
            });
        }
    }

    private sealed class DelayedRaidwideComponent : EncounterComponent
    {
        private struct PendingHint
        {
            public uint ResolveActionId;
            public ulong SourceEntityId;
            public float TriggerAtSec;
            public byte Severity;
            public string HintCode;
        }

        private readonly PendingHint[] _pending = new PendingHint[8];
        private int _count;

        public DelayedRaidwideComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_pending, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidCrowdKillCast);
            sink.RegisterOwnedActionId(AidCrowdKill);
            sink.RegisterOwnedActionId(AidFinaleFataleCast);
            sink.RegisterOwnedActionId(AidFinaleFataleBigCast);
            sink.RegisterOwnedActionId(AidFinaleFatale);
            sink.RegisterOwnedActionId(AidFinaleFataleBig);
            sink.RegisterOwnedActionId(AidInsatiableThirstCast);
            sink.RegisterOwnedActionId(AidInsatiableThirst);
            sink.RegisterOwnedActionId(AidFinaleFataleEnrageCast);
            sink.RegisterOwnedActionId(AidFinaleFataleEnrage);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            switch (cast.ActionId)
            {
                case AidCrowdKillCast:
                    AddPending(AidCrowdKill, caster.EntityId, nowSec + 5.9f, 3, "crowd_kill");
                    break;
                case AidFinaleFataleCast:
                    AddPending(AidFinaleFatale, caster.EntityId, nowSec + 6.2f, 4, "finale_fatale");
                    break;
                case AidFinaleFataleBigCast:
                    AddPending(AidFinaleFataleBig, caster.EntityId, nowSec + 6.2f, 4, "finale_fatale_big");
                    break;
                case AidInsatiableThirstCast:
                    AddPending(AidInsatiableThirst, caster.EntityId, nowSec + 3.2f, 4, "insatiable_thirst");
                    break;
                case AidFinaleFataleEnrageCast:
                    AddPending(AidFinaleFataleEnrage, caster.EntityId, nowSec + 10f, 5, "finale_fatale_enrage");
                    break;
            }
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_pending[i].ResolveActionId == cast.ActionId)
                    RemoveAt(i);
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (world.NowSec > _pending[i].TriggerAtSec + 1f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var p = ref _pending[i];
                sink.SubmitCombatHint(new CombatHintSpec
                {
                    Kind = CombatHintKind.Raidwide,
                    SourceEntityId = p.SourceEntityId,
                    ActionOrStatusId = p.ResolveActionId,
                    TriggerAtSec = p.TriggerAtSec,
                    Severity = p.Severity,
                    HintCode = p.HintCode
                });
            }
        }

        private void AddPending(uint resolveId, ulong sourceId, float triggerAtSec, byte severity, string hintCode)
        {
            if (_count >= _pending.Length)
                return;
            _pending[_count++] = new PendingHint
            {
                ResolveActionId = resolveId,
                SourceEntityId = sourceId,
                TriggerAtSec = triggerAtSec,
                Severity = severity,
                HintCode = hintCode
            };
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_pending, index + 1, _pending, index, remaining);
            _pending[--_count] = default;
        }
    }
}
