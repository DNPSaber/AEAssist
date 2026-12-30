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
    private const uint AidBarbedBurst = 45965u;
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
    private const uint SidHellInACellLast = 4738u;
    private const uint SidHeelOfTheCellFirst = 4739u;

    // Headmarker Icon IDs
    private const uint IconShareMulti = 305u;
    private const uint IconHardcore = 468u;
    private const uint IconAetherletting = 652u;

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

        b.SimpleAoe(AidVampStomp, HazardShape.Circle, 10f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidDeadWake, HazardShape.Rect, 10f, 10f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 5.0f);
        b.SimpleAoe(AidPulpingPulse, HazardShape.Circle, 5f, 0f, 0f, origin: AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);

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
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidBarbedBurst, severity: 5, hintCode: "barbed_burst_enrage");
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
        var bombpyreRing = ActivatePersistentComponent(new BombpyreRingComponent(this, arena));
        ActivatePersistentComponent(new BlastBeatComponent(this, arena));
        ActivatePersistentComponent(new CurseOfTheBombpyreComponent(this, arena, bombpyreRing));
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
        ActivatePersistentComponent(new UndeadDeathmatchTowerComponent(this, arena));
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
                        _showSideWarning = false;
                        Active = false;
                        Center = DefaultCenter;
                        _script.ClearAllArenaModifiersSynced(ModIdCircle);
                        _script.SetArenaModifierSynced(ModIdCircle, ModPrioCircle, ArenaModifierOp.ReplaceOuter, in CircleArena);
                    }
                    else if (mapEffect.State == 0x00080004u)
                    {
                        _showSideWarning = false;
                        Active = false;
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

        public override void Update(in EncounterWorldView world)
        {
            if (_showSideWarning && _warningStartSec > 0f && world.NowSec > _warningStartSec + 10f)
                _showSideWarning = false;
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
            sink.RegisterOwnedHeadmarkerId(IconHardcore);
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
                var hazStart = MathF.Max(world.NowSec, b.EndSec - 0.35f);
                var hazard = HazardSpec.Circle(
                    target.PosXZ,
                    b.Radius,
                    hazStart,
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

        public bool Active => _active;
        public float StartSec => _startSec;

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
        private const float InvSqrt2 = 0.70710678f;
        private const float Sin22_5 = 0.38268343f;
        private const float Cos22_5 = 0.92387953f;
        private const float MaxSpreadHorizonSec = 20f;

        private struct SpreadEntry
        {
            public ulong TargetId;
            public float StartSec;
            public float EndSec;
        }

        private readonly ArenaChangesComponent _arena;
        private readonly BombpyreRingComponent _ring;
        private readonly SpreadEntry[] _spreads = new SpreadEntry[8];
        private int _count;

        public CurseOfTheBombpyreComponent(
            EncounterModule module,
            ArenaChangesComponent arena,
            BombpyreRingComponent ring) : base(module)
        {
            _arena = arena;
            _ring = ring;
        }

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

            // SID 4729 has a 9999s nominal duration; cap initial horizon and refine dynamically from BombpyreRing.
            var clampedDur = status.RemainingSec > 0.1f && status.RemainingSec < MaxSpreadHorizonSec
                ? status.RemainingSec
                : 12f;
            var end = nowSec + clampedDur;
            for (var i = 0; i < _count; i++)
            {
                if (_spreads[i].TargetId == actor.EntityId)
                {
                    _spreads[i].StartSec = nowSec;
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

            RemoveByTarget(actor.EntityId);
        }

        public override void OnEventCast(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidBlastBeatPlayer)
                return;

            if (cast.TargetEntityId != 0UL)
            {
                RemoveByTarget(cast.TargetEntityId);
                return;
            }
            if (caster.EntityId != 0UL)
                RemoveByTarget(caster.EntityId);
        }

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                var maxLife = _ring.Active
                    ? MathF.Max(_spreads[i].EndSec, _ring.StartSec + MaxSpreadHorizonSec)
                    : _spreads[i].StartSec + MaxSpreadHorizonSec;
                if (world.NowSec > maxLife + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var selfId = world.Player.EntityId;
            var selfTargeted = false;
            var selfStart = 0f;
            var selfEnd = 0f;
            var center = _arena.Center;

            for (var i = 0; i < _count; i++)
            {
                ref readonly var s = ref _spreads[i];
                if (s.TargetId == selfId)
                {
                    selfTargeted = true;
                    selfStart = s.StartSec;
                    var selfDist = Vector2.Distance(world.Player.PosXZ, center);
                    selfEnd = EstimateDetonationSec(world.NowSec, s.StartSec, selfDist);
                    continue;
                }
                if (!world.TryFindActor(s.TargetId, out var target) || target.IsDead)
                    continue;

                var dist = Vector2.Distance(target.PosXZ, center);
                var estEnd = EstimateDetonationSec(world.NowSec, s.StartSec, dist);
                var hazStart = MathF.Max(world.NowSec, estEnd - 1.5f);
                var id = SidCurseOfTheBombpyre ^ unchecked((uint)s.TargetId);
                var hazard = HazardSpec.Circle(
                    target.PosXZ,
                    8f,
                    hazStart,
                    estEnd,
                    HazardCertainty.AllyOwnedDynamic,
                    s.TargetId,
                    id,
                    dangerWeight: 2f,
                    actionId: AidBlastBeatPlayer);
                sink.SubmitHazard(in hazard);
            }

            if (selfTargeted && world.Player.PartyPosition != PartyPosition.None)
            {
                var opt = Module.ActiveStrategy.GetOption("p1.blast_beat", "std_cw");
                var dir = ResolveClockDirection(world.Player.PartyPosition, opt);
                var anchorPos = center + (dir * 12f);
                var mask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = anchorPos,
                    RadiusYalms = 2f,
                    TargetPartyMask = mask,
                    Weight = 2.5f,
                    StartSec = selfStart,
                    EndSec = selfEnd,
                    IsMandatory = false
                });
            }
        }

        private float EstimateDetonationSec(float nowSec, float statusStartSec, float distFromCenter)
        {
            var est = _ring.Active
                ? _ring.StartSec + (distFromCenter * 0.5f)
                : MathF.Max(nowSec + 12f, statusStartSec + 12f);
            est = MathF.Min(est, nowSec + MaxSpreadHorizonSec);
            return MathF.Max(nowSec + 0.15f, est);
        }

        private void RemoveByTarget(ulong targetId)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                if (_spreads[i].TargetId == targetId)
                {
                    RemoveAt(i);
                    return;
                }
            }
        }

        private static Vector2 ResolveClockDirection(PartyPosition pos, string option)
        {
            if (string.Equals(option, "jp_clock", StringComparison.OrdinalIgnoreCase))
            {
                // Game8 layout: D3 MT D4 / D1 _ D2 / H1 ST H2
                return pos switch
                {
                    PartyPosition.MT => new Vector2(0f, -1f),
                    PartyPosition.D4 => new Vector2(InvSqrt2, -InvSqrt2),
                    PartyPosition.D2 => new Vector2(1f, 0f),
                    PartyPosition.H2 => new Vector2(InvSqrt2, InvSqrt2),
                    PartyPosition.ST => new Vector2(0f, 1f),
                    PartyPosition.H1 => new Vector2(-InvSqrt2, InvSqrt2),
                    PartyPosition.D1 => new Vector2(-1f, 0f),
                    PartyPosition.D3 => new Vector2(-InvSqrt2, -InvSqrt2),
                    _ => PartyGroupHelper.GetStandardClockDirectionXZ(pos)
                };
            }

            if (string.Equals(option, "cn_moogle_hemi", StringComparison.OrdinalIgnoreCase))
            {
                // CN Moogle hemisphere split: G1 West (MT NNW, D3 WNW, H1 WSW, D1 SSW), G2 East (D4 NNE, H2 ENE, D2 ESE, ST SSE).
                return pos switch
                {
                    PartyPosition.MT => new Vector2(-Sin22_5, -Cos22_5),
                    PartyPosition.D3 => new Vector2(-Cos22_5, -Sin22_5),
                    PartyPosition.H1 => new Vector2(-Cos22_5, Sin22_5),
                    PartyPosition.D1 => new Vector2(-Sin22_5, Cos22_5),
                    PartyPosition.D4 => new Vector2(Sin22_5, -Cos22_5),
                    PartyPosition.H2 => new Vector2(Cos22_5, -Sin22_5),
                    PartyPosition.D2 => new Vector2(Cos22_5, Sin22_5),
                    PartyPosition.ST => new Vector2(Sin22_5, Cos22_5),
                    _ => PartyGroupHelper.GetStandardClockDirectionXZ(pos)
                };
            }

            return PartyGroupHelper.GetStandardClockDirectionXZ(pos);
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
            {
                if (StackGatherHelper.TryResolveSelfGatherTarget(
                    in world,
                    5f,
                    PartyBitMask.Empty,
                    default,
                    out var gatherCenter,
                    out var gatherRadius))
                {
                    var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                    sink.SubmitGoal(new GoalHintSpec
                    {
                        Kind = GoalHintKind.StackOnAlly,
                        TargetXZ = gatherCenter,
                        RadiusYalms = gatherRadius,
                        TargetEntityId = 0UL,
                        TargetPartyMask = selfMask,
                        Weight = 4f,
                        StartSec = _startSec,
                        EndSec = _endSec,
                        IsMandatory = false
                    });
                }
                return;
            }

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
                var hazStart = MathF.Max(world.NowSec, c.EndSec - 0.35f);
                var hazard = HazardSpec.Rect(c.OriginXZ, c.FacingRad, c.Length, 2.5f, hazStart, c.EndSec, ownerEntityId: c.CasterId, id: id, dangerWeight: i < 2 ? 2f : 1f, actionId: c.ActionId);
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
            var firstStart = MathF.Max(world.NowSec, first.EndSec - 0.35f);
            var firstHazard = HazardSpec.Cone(first.OriginXZ, first.FacingRad, first.Radius, HalfAngle, firstStart, first.EndSec, ownerEntityId: first.CasterId, id: firstId, dangerWeight: 2.5f, actionId: first.ActionId);

            if (_arena.Active && isMelee && first.EndSec - 2.5f > world.NowSec)
                sink.SubmitFutureHazard(in firstHazard);
            else
                sink.SubmitHazard(in firstHazard);

            if (_count > 1)
            {
                ref readonly var second = ref _casts[1];
                var secondId = second.ActionId ^ unchecked((uint)second.CasterId);
                var secondStart = MathF.Max(world.NowSec, second.EndSec - 0.35f);
                var secondHazard = HazardSpec.Cone(second.OriginXZ, second.FacingRad, second.Radius, HalfAngle, secondStart, second.EndSec, ownerEntityId: second.CasterId, id: secondId, dangerWeight: 1.5f, actionId: second.ActionId);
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
                var hazStart = MathF.Max(world.NowSec, c.EndSec - 0.35f);
                var hazard = HazardSpec.Cone(c.OriginXZ, c.FacingRad, 40f, HalfAngle, hazStart, c.EndSec, ownerEntityId: c.CasterId, id: id, dangerWeight: i < 2 ? 2.5f : 1f, actionId: AidAetherlettingCone);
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
        // DirectionFromFacing frame: 0=South, +-180=North, +90=East, -90=West.
        // Hector / CN Moogle outer rim: MT NNW, D3 WNW, H1 WSW, D1 SSW / D4 NNE, H2 ENE, D2 ESE, ST SSE.
        private static readonly float[] HectorAnglesRad =
        [
            157.5f * DegToRad,  // 0: D4 (NNE)
            112.5f * DegToRad,  // 1: H2 (ENE)
            67.5f * DegToRad,   // 2: D2 (ESE)
            22.5f * DegToRad,   // 3: ST (SSE)
            -157.5f * DegToRad, // 4: MT (NNW)
            -112.5f * DegToRad, // 5: D3 (WNW)
            -67.5f * DegToRad,  // 6: H1 (WSW)
            -22.5f * DegToRad,  // 7: D1 (SSW)
        ];

        // Game8 outer rim angles aligned with JP clock (D3 MT D4 / D1 _ D2 / H1 ST H2):
        // MT NNW, D3 WNW, D1 WSW, H1 SSW / D4 NNE, D2 ENE, H2 ESE, ST SSE.
        private static readonly float[] Game8OuterAnglesRad =
        [
            157.5f * DegToRad,  // 0: D4 (NNE)
            67.5f * DegToRad,   // 1: H2 (ESE)
            112.5f * DegToRad,  // 2: D2 (ENE)
            22.5f * DegToRad,   // 3: ST (SSE)
            -157.5f * DegToRad, // 4: MT (NNW)
            -112.5f * DegToRad, // 5: D3 (WNW)
            -22.5f * DegToRad,  // 6: H1 (SSW)
            -67.5f * DegToRad,  // 7: D1 (WSW)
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
            sink.RegisterOwnedHeadmarkerId(IconAetherletting);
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
                var hazStart = MathF.Max(world.NowSec, s.EndSec - 0.35f);
                var hazard = HazardSpec.Circle(
                    target.PosXZ,
                    6f,
                    hazStart,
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

            var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
            var opt = Module.ActiveStrategy.GetOption("p3.aetherletting", "std_outer");

            if (idx >= 0)
            {
                Vector2 dir;
                if (string.Equals(opt, "cn_hector_outer", StringComparison.OrdinalIgnoreCase))
                    dir = MechanicsMath.DirectionFromFacing(HectorAnglesRad[idx]);
                else if (string.Equals(opt, "jp_outer", StringComparison.OrdinalIgnoreCase))
                    dir = MechanicsMath.DirectionFromFacing(Game8OuterAnglesRad[idx]);
                else
                    dir = PartyGroupHelper.GetStandardClockDirectionXZ(world.Player.PartyPosition);

                var baitPos = _arena.Center + (dir * 18f);
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.PointAnchor,
                    TargetXZ = baitPos,
                    RadiusYalms = 1.5f,
                    TargetPartyMask = selfMask,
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
                    TargetPartyMask = selfMask,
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
                var hazStart = MathF.Max(world.NowSec, c.EndSec - 0.35f);
                var hazard = HazardSpec.Cross(c.OriginXZ, c.FacingRad, 40f, 5f, hazStart, c.EndSec, ownerEntityId: c.CasterId, id: id, dangerWeight: i < 2 ? 2.5f : 1f, actionId: AidAetherlettingCross);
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
                // Deterministically order first 2 tank towers: West/North preferred for MT, East/South for ST.
                var firstIdx = 0;
                var secondIdx = 1;
                if (_count == 2)
                {
                    var p0 = _towers[0].PosXZ;
                    var p1 = _towers[1].PosXZ;
                    var p1MoreWestNorth = (p1.X + p1.Y) < (p0.X + p0.Y) - 0.5f;
                    if (p1MoreWestNorth)
                    {
                        firstIdx = 1;
                        secondIdx = 0;
                    }
                }
                for (var i = 0; i < n; i++)
                {
                    var srcIdx = _count == 2 ? (i == 0 ? firstIdx : secondIdx) : i;
                    var pref = _count == 2
                        ? (i == 0 ? PartyPosition.MT : PartyPosition.ST)
                        : PartyPosition.None;
                    slots[i] = new SlotCandidateSpec
                    {
                        SlotIndex = (byte)i,
                        AnchorXZ = _towers[srcIdx].PosXZ,
                        CoreRadiusYalms = 3f,
                        PreferredPosition = pref,
                        AllowedPositions = PartyPositionMask.MT | PartyPositionMask.ST,
                        ForbiddenPartyMask = nonTankMask,
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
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
                    AllowedPartyMask = tankMask,
                    IsSingleSoakerTowerSet = true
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
                    var hazStart = MathF.Max(world.NowSec, t.EndSec - 0.35f);
                    var avoid = HazardSpec.Circle(t.PosXZ, 3f, hazStart, t.EndSec, targetPartyMask: avoidMask, id: id, dangerWeight: 2f, actionId: AidPlummet);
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
        private struct DoornailEntry
        {
            public ulong EntityId;
            public Vector2 PosXZ;
            public bool Casting;
            public float CastStartSec;
            public float CastEndSec;
            public bool ShowVoidzone;
            public bool VoidzoneActive;
            public bool HasGrowStart;
            public float GrowStartSec;
            public float VoidzoneEndSec;
            public byte MapEffectIndex;
        }

        private readonly DoornailEntry[] _entries = new DoornailEntry[4];
        private int _count;

        public ElectrocutionComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_entries, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidElectrocution);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidElectrocution)
                return;

            var idx = FindOrAddEntry(caster.EntityId);
            if (idx < 0)
                return;

            ref var e = ref _entries[idx];
            e.EntityId = caster.EntityId;
            e.PosXZ = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            e.Casting = true;
            e.CastStartSec = nowSec;
            e.CastEndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 7f;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidElectrocution)
                return;

            var idx = FindOrAddEntry(caster.EntityId);
            if (idx < 0)
                return;

            ref var e = ref _entries[idx];
            e.Casting = false;
            e.PosXZ = caster.PosXZ;
            e.ShowVoidzone = true;
            e.VoidzoneEndSec = nowSec + 40f;
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index < 0x12 || mapEffect.Index > 0x19)
                return;

            if (mapEffect.State == 0x00200010u)
            {
                // Bind to existing entry with this MapEffectIndex, or oldest active entry without one.
                var idx = FindByMapEffect(mapEffect.Index);
                if (idx < 0)
                {
                    for (var i = 0; i < _count; i++)
                    {
                        if (_entries[i].MapEffectIndex == 0 && (_entries[i].ShowVoidzone || _entries[i].Casting))
                        {
                            idx = i;
                            break;
                        }
                    }
                }
                if (idx >= 0)
                {
                    _entries[idx].MapEffectIndex = mapEffect.Index;
                    _entries[idx].VoidzoneActive = true;
                }
            }
            else if (mapEffect.State == 0x00080004u)
            {
                var idx = FindByMapEffect(mapEffect.Index);
                if (idx >= 0)
                {
                    RemoveAt(idx);
                    return;
                }
                // Fallback: clear only the oldest active voidzone entry, leaving newer waves intact.
                for (var i = 0; i < _count; i++)
                {
                    if (_entries[i].ShowVoidzone)
                    {
                        RemoveAt(i);
                        return;
                    }
                }
            }
        }

        public override void OnActorEAnim(in EncounterActor actor, ushort param1, ushort param2, float nowSec)
        {
            if (actor.DataId != OidDeadlyDoornail)
                return;

            var state = ((uint)param1 << 16) | param2;
            if (state != 0x00100020u)
                return;

            var idx = FindByEntity(actor.EntityId);
            if (idx < 0)
            {
                // Match nearest tracked doornail within 3y if entity id was unseen before EAnim.
                var bestDistSq = 9f;
                for (var i = 0; i < _count; i++)
                {
                    var dSq = Vector2.DistanceSquared(_entries[i].PosXZ, actor.PosXZ);
                    if (dSq <= bestDistSq)
                    {
                        bestDistSq = dSq;
                        idx = i;
                    }
                }
            }
            if (idx >= 0)
            {
                _entries[idx].HasGrowStart = true;
                _entries[idx].GrowStartSec = nowSec;
                _entries[idx].VoidzoneEndSec = nowSec + 20f;
            }
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec) => RemoveByEntity(actor.EntityId);

        public override void OnActorDestroyed(in EncounterActor actor, float nowSec) => RemoveByEntity(actor.EntityId);

        public override void Update(in EncounterWorldView world)
        {
            for (var i = _count - 1; i >= 0; i--)
            {
                ref var e = ref _entries[i];
                if (e.Casting && world.NowSec > e.CastEndSec + 0.25f)
                    e.Casting = false;
                if ((e.ShowVoidzone || e.VoidzoneActive) && e.VoidzoneEndSec > 0f && world.NowSec > e.VoidzoneEndSec)
                {
                    e.ShowVoidzone = false;
                    e.VoidzoneActive = false;
                    e.HasGrowStart = false;
                    e.VoidzoneEndSec = 0f;
                }
                if (!e.Casting && !e.ShowVoidzone && !e.VoidzoneActive)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            for (var i = 0; i < _count; i++)
            {
                ref readonly var e = ref _entries[i];
                var entityTag = unchecked((uint)e.EntityId);
                if (e.Casting)
                {
                    var castStart = MathF.Max(world.NowSec, e.CastEndSec - 0.35f);
                    var castHazard = HazardSpec.Circle(e.PosXZ, 3f, castStart, e.CastEndSec, ownerEntityId: e.EntityId, id: AidElectrocution ^ entityTag, dangerWeight: 2f, actionId: AidElectrocution);
                    sink.SubmitHazard(in castHazard);
                }

                if (!e.ShowVoidzone)
                    continue;

                var radius = 3f;
                if (e.VoidzoneActive && e.HasGrowStart)
                {
                    var elapsed = world.NowSec - e.GrowStartSec;
                    if (elapsed > 0f)
                        radius = MathF.Min(10f, 3f + elapsed * 0.5f);
                }

                var voidzone = HazardSpec.Circle(e.PosXZ, radius, world.NowSec, world.NowSec + 1f, ownerEntityId: e.EntityId, id: 0x90E1ECu ^ entityTag, dangerWeight: 2f, actionId: AidElectrocution);
                sink.SubmitHazard(in voidzone);
            }
        }

        private int FindByEntity(ulong entityId)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].EntityId == entityId)
                    return i;
            }
            return -1;
        }

        private int FindByMapEffect(byte mapEffectIndex)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_entries[i].MapEffectIndex == mapEffectIndex)
                    return i;
            }
            return -1;
        }

        private int FindOrAddEntry(ulong entityId)
        {
            var idx = FindByEntity(entityId);
            if (idx >= 0)
                return idx;
            if (_count >= _entries.Length)
                return -1;
            _entries[_count] = new DoornailEntry { EntityId = entityId };
            return _count++;
        }

        private void RemoveByEntity(ulong entityId)
        {
            var idx = FindByEntity(entityId);
            if (idx >= 0)
                RemoveAt(idx);
        }

        private void RemoveAt(int index)
        {
            var remaining = _count - index - 1;
            if (remaining > 0)
                Array.Copy(_entries, index + 1, _entries, index, remaining);
            _entries[--_count] = default;
        }
    }

    private sealed class GravegrazerComponent : EncounterComponent
    {
        public GravegrazerComponent(EncounterModule module, ArenaChangesComponent arena) : base(module)
        {
            _ = arena;
        }

        public override void Reset() { }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidGravegrazerBig);
            sink.RegisterOwnedActionId(AidGravegrazerSmall);
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            var end = world.NowSec + 1f;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.IsDead)
                    continue;
                if (actor.DataId == OidNeckbiter)
                {
                    // Lumina 45932: R=5, X=5 (halfWidth=2.5f).
                    var id = AidGravegrazerSmall ^ unchecked((uint)actor.EntityId);
                    var hazard = HazardSpec.Rect(actor.PosXZ, actor.FacingRad, 5f, 2.5f, world.NowSec, end, ownerEntityId: actor.EntityId, id: id, dangerWeight: 2f, actionId: AidGravegrazerSmall);
                    sink.SubmitHazard(in hazard);
                }
                else if (actor.DataId == OidCoffinmakerSmall)
                {
                    // Lumina 45931: R=10, X=5 (halfWidth=2.5f).
                    var id = AidGravegrazerBig ^ unchecked((uint)actor.EntityId);
                    var hazard = HazardSpec.Rect(actor.PosXZ, actor.FacingRad, 10f, 2.5f, world.NowSec, end, ownerEntityId: actor.EntityId, id: id, dangerWeight: 2f, actionId: AidGravegrazerBig);
                    sink.SubmitHazard(in hazard);
                }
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

        private readonly BaitEntry[] _baits = new BaitEntry[6];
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
            _pendingAmpPreferredTargetId = 0UL;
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
                var explicitTarget = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
                QueueUltrasonicAmpBait(caster.EntityId, explicitTarget, nowSec, cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f);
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
                RemoveBaitByActionAndTarget(AidUltrasonicSpreadTank, cast.TargetEntityId);
            else if (cast.ActionId == AidUltrasonicSpreadRest)
                RemoveBaitByActionAndTarget(AidUltrasonicSpreadRest, cast.TargetEntityId);
            else if (cast.ActionId == AidUltrasonicAmp)
                RemoveBaitsByAction(AidUltrasonicAmp);
        }

        private bool _pendingSpreadBaits;
        private ulong _pendingSpreadSourceId;
        private float _pendingSpreadStart;
        private float _pendingSpreadEnd;

        private bool _pendingAmpBait;
        private ulong _pendingAmpSourceId;
        private ulong _pendingAmpPreferredTargetId;
        private float _pendingAmpStart;
        private float _pendingAmpEnd;

        private void QueueUltrasonicSpreadBaits(ulong sourceId, float startSec, float endSec)
        {
            _pendingSpreadBaits = true;
            _pendingSpreadSourceId = sourceId;
            _pendingSpreadStart = startSec;
            _pendingSpreadEnd = endSec;
        }

        private void QueueUltrasonicAmpBait(ulong sourceId, ulong preferredTargetId, float startSec, float endSec)
        {
            _pendingAmpBait = true;
            _pendingAmpSourceId = sourceId;
            _pendingAmpPreferredTargetId = preferredTargetId;
            _pendingAmpStart = startSec;
            _pendingAmpEnd = endSec;
        }

        private static bool HasCellJailStatus(in EncounterWorldView world, ulong entityId)
        {
            for (var s = SidHellInACellFirst; s <= SidHellInACellLast; s++)
            {
                if (world.HasStatus(entityId, s))
                    return true;
            }
            return false;
        }

        private PartyBitMask ResolveCurrentlyJailedMask(in EncounterWorldView world)
        {
            var cellMask = PartyBitMask.Empty;
            var aliveMask = PartyBitMask.Empty;
            for (var i = 0; i < world.Party.Length; i++)
            {
                ref readonly var m = ref world.Party[i];
                var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                if ((uint)slot >= 8u || m.IsDead)
                    continue;
                aliveMask = aliveMask.With(slot);
                if (HasCellJailStatus(in world, m.EntityId))
                    cellMask = cellMask.With(slot);
            }
            if (!cellMask.IsEmpty)
                return cellMask;

            // Fallback only when no 4731..4738 cell statuses are present and _soakedMask is a strict subset of alive players.
            var fallback = _soakedMask & aliveMask;
            if (!fallback.IsEmpty && fallback != aliveMask)
                return fallback;
            return PartyBitMask.Empty;
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_pendingSpreadBaits)
            {
                _pendingSpreadBaits = false;
                var jailedMask = ResolveCurrentlyJailedMask(in world);

                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (m.IsDead)
                        continue;
                    var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                    var isJailed = ((uint)slot < 8u && jailedMask.Has(slot)) || HasCellJailStatus(in world, m.EntityId);
                    if (isJailed)
                        continue;

                    if (m.Role == JobRole.Tank)
                        AddBait(_pendingSpreadSourceId, m.EntityId, AidUltrasonicSpreadTank, UltrasonicTankHalfAngle, _pendingSpreadStart, _pendingSpreadEnd);
                    else
                        AddBait(_pendingSpreadSourceId, m.EntityId, AidUltrasonicSpreadRest, UltrasonicRestHalfAngle, _pendingSpreadStart, _pendingSpreadEnd);
                }
            }

            if (_pendingAmpBait)
            {
                _pendingAmpBait = false;
                var jailedMask = ResolveCurrentlyJailedMask(in world);
                ulong explicitTargetId = 0UL;
                ulong healerTargetId = 0UL;
                ulong nonTankTargetId = 0UL;
                ulong fallbackTargetId = 0UL;

                for (var i = 0; i < world.Party.Length; i++)
                {
                    ref readonly var m = ref world.Party[i];
                    if (m.IsDead)
                        continue;
                    var slot = m.PartySlot >= 0 ? m.PartySlot : i;
                    var isJailed = ((uint)slot < 8u && jailedMask.Has(slot)) || HasCellJailStatus(in world, m.EntityId);
                    if (isJailed)
                        continue;

                    if (_pendingAmpPreferredTargetId != 0UL && m.EntityId == _pendingAmpPreferredTargetId)
                        explicitTargetId = m.EntityId;
                    if (healerTargetId == 0UL && m.Role == JobRole.Healer)
                        healerTargetId = m.EntityId;
                    if (nonTankTargetId == 0UL && m.Role != JobRole.Tank)
                        nonTankTargetId = m.EntityId;
                    if (fallbackTargetId == 0UL)
                        fallbackTargetId = m.EntityId;
                }

                var chosenTargetId = explicitTargetId != 0UL ? explicitTargetId
                    : healerTargetId != 0UL ? healerTargetId
                    : nonTankTargetId != 0UL ? nonTankTargetId
                    : fallbackTargetId;
                if (chosenTargetId != 0UL)
                    AddBait(_pendingAmpSourceId, chosenTargetId, AidUltrasonicAmp, UltrasonicTankHalfAngle, _pendingAmpStart, _pendingAmpEnd);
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

            var effectiveSoaked = _soakedMask;
            var lp1Mask = PartyBitMask.Empty;
            var lp2Mask = PartyBitMask.Empty;
            for (var p = 0; p < world.Party.Length; p++)
            {
                ref readonly var m = ref world.Party[p];
                var slot = m.PartySlot >= 0 ? m.PartySlot : p;
                if ((uint)slot >= 8u)
                    continue;
                if (world.HasStatus(m.EntityId, SidHellAwaits))
                    effectiveSoaked = effectiveSoaked.With(slot);
                if (m.PartyPosition != PartyPosition.None)
                {
                    var posBit = m.PartyPosition.ToMask();
                    if ((ChoreographyParsing.Group1Mask & posBit) != PartyPositionMask.None)
                        lp1Mask = lp1Mask.With(slot);
                    else if ((ChoreographyParsing.Group2Mask & posBit) != PartyPositionMask.None)
                        lp2Mask = lp2Mask.With(slot);
                }
            }

            var unsoakedMask = PartyBitMask.All8 & ~effectiveSoaked;
            // Derive Wave 2 from live Hell Awaits (4730) on LP1 rather than fragile cast-finished counter.
            int activeLp;
            if (!lp1Mask.IsEmpty && (effectiveSoaked & lp1Mask) != PartyBitMask.Empty)
                activeLp = 2;
            else if (!lp2Mask.IsEmpty && (effectiveSoaked & lp2Mask) != PartyBitMask.Empty)
                activeLp = 1;
            else
                activeLp = (_towerCastsResolved >= 4) ? 2 : 1;

            var cellOpt = Module.ActiveStrategy.GetOption("p4.hell_in_a_cell", string.Empty);
            var bondageOpt = Module.ActiveStrategy.GetOption("p4.bloody_bondage", "std_clock");
            bool useCcwOrder;
            bool useThmrPriority;
            if (string.Equals(cellOpt, "cw_tmrh", StringComparison.OrdinalIgnoreCase))
            {
                useCcwOrder = false;
                useThmrPriority = false;
            }
            else if (string.Equals(cellOpt, "ccw_thmr", StringComparison.OrdinalIgnoreCase))
            {
                useCcwOrder = true;
                useThmrPriority = true;
            }
            else if (string.Equals(bondageOpt, "cn_lp_split", StringComparison.OrdinalIgnoreCase))
            {
                useCcwOrder = false;
                useThmrPriority = false;
            }
            else
            {
                useCcwOrder = !Module.ActiveStrategy.PreferClockwise;
                useThmrPriority = string.Equals(bondageOpt, "jp_role_split", StringComparison.OrdinalIgnoreCase);
            }

            var activeLpPosMask = activeLp == 1 ? ChoreographyParsing.Group1Mask : ChoreographyParsing.Group2Mask;
            var otherLpPartyMask = activeLp == 1 ? lp2Mask : lp1Mask;
            var activeLpPartyMask = (activeLp == 1 ? lp1Mask : lp2Mask) & unsoakedMask;
            var allowedMask = !activeLpPartyMask.IsEmpty ? activeLpPartyMask : unsoakedMask;
            var forbiddenMask = effectiveSoaked | otherLpPartyMask | (PartyBitMask.All8 & ~allowedMask);

            var selfSlot = world.PlayerSlot;
            var selfMask = selfSlot >= 0 ? PartyBitMask.FromSlot(selfSlot) : PartyBitMask.All8;

            if (_towerCount == 4)
            {
                // Order 4 towers CW (or CCW if configured) from North.
                Span<int> order = stackalloc int[4];
                if (!useCcwOrder)
                {
                    order[0] = 0; order[1] = 1; order[2] = 2; order[3] = 3;
                }
                else
                {
                    order[0] = 0; order[1] = 3; order[2] = 2; order[3] = 1;
                }

                // Default / CN / Game8 cw_tmrh: Tank > Melee > Ranged > Healer; ccw_thmr: Tank > Healer > Melee > Ranged.
                var pref0 = activeLp == 1 ? PartyPosition.MT : PartyPosition.ST;
                var pref1 = useThmrPriority
                    ? (activeLp == 1 ? PartyPosition.H1 : PartyPosition.H2)
                    : (activeLp == 1 ? PartyPosition.D1 : PartyPosition.D2);
                var pref2 = useThmrPriority
                    ? (activeLp == 1 ? PartyPosition.D1 : PartyPosition.D2)
                    : (activeLp == 1 ? PartyPosition.D3 : PartyPosition.D4);
                var pref3 = useThmrPriority
                    ? (activeLp == 1 ? PartyPosition.D3 : PartyPosition.D4)
                    : (activeLp == 1 ? PartyPosition.H1 : PartyPosition.H2);

                var slots = default(SlotCandidateBuffer8);
                slots[0] = MakeTowerSlot(0, _towers[order[0]].PosXZ, pref0, activeLpPosMask, forbiddenMask);
                slots[1] = MakeTowerSlot(1, _towers[order[1]].PosXZ, pref1, activeLpPosMask, forbiddenMask);
                slots[2] = MakeTowerSlot(2, _towers[order[2]].PosXZ, pref2, activeLpPosMask, forbiddenMask);
                slots[3] = MakeTowerSlot(3, _towers[order[3]].PosXZ, pref3, activeLpPosMask, forbiddenMask);

                sink.SubmitSlotAssignment(new SlotAssignmentSpec
                {
                    RuleId = AidBloodyBondage,
                    StageIndex = (byte)(activeLp - 1),
                    Mode = SlotAssignmentMode.PriorityQueue,
                    SlotCount = 4,
                    Slots = slots,
                    ResolveAtSec = _towers[0].EndSec,
                    AllowedPartyMask = allowedMask,
                    IsSingleSoakerTowerSet = true
                });

                var selfLp = GetLightParty(world.Player.PartyPosition);
                var selfSoaked = selfSlot >= 0 && effectiveSoaked.Has(selfSlot);

                if (selfSoaked || (selfLp > 0 && selfLp != activeLp))
                {
                    for (var i = 0; i < _towerCount; i++)
                    {
                        ref readonly var t = ref _towers[i];
                        var hazStart = MathF.Max(world.NowSec, t.EndSec - 0.35f);
                        var avoid = HazardSpec.Circle(t.PosXZ, 4f, hazStart, t.EndSec, targetPartyMask: selfMask, id: AidBloodyBondage ^ unchecked((uint)t.CasterId), dangerWeight: 2f, actionId: AidBloodyBondage);
                        sink.SubmitHazard(in avoid);
                    }
                }
                return;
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
                        AllowedPositions = activeLpPosMask,
                        ForbiddenPartyMask = forbiddenMask,
                        IsVitalSlot = true,
                        MinSoakers = 1,
                        MaxSoakers = 1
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
                    AllowedPartyMask = allowedMask,
                    IsSingleSoakerTowerSet = true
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
            var jailedMask = ResolveCurrentlyJailedMask(in world);
            var outsideMask = PartyBitMask.All8 & ~jailedMask;
            var selfJailed = (world.PlayerSlot >= 0 && jailedMask.Has(world.PlayerSlot)) || HasCellJailStatus(in world, selfId);

            for (var i = 0; i < _baitCount; i++)
            {
                ref readonly var b = ref _baits[i];
                if (!world.TryFindActor(b.SourceId, out var src))
                    continue;
                if (!world.TryFindActor(b.TargetId, out var tgt) || tgt.IsDead)
                    continue;

                var facing = MechanicsMath.FacingBetween(src.PosXZ, tgt.PosXZ);
                var id = b.ActionId ^ unchecked((uint)b.TargetId);

                if (b.ActionId == AidUltrasonicAmp)
                {
                    // Ultrasonic Amp is a 4-man shared stack cone for the outside group.
                    // Anchor outside players into the widest Charnel Cell gap so the 50-deg cone never cleaves cells.
                    if (selfJailed)
                    {
                        var hazStart = MathF.Max(world.NowSec, b.EndSec - 0.35f);
                        var jailedHazard = HazardSpec.Cone(
                            src.PosXZ,
                            facing,
                            40f,
                            b.HalfAngle,
                            hazStart,
                            b.EndSec,
                            HazardCertainty.AllyOwnedDynamic,
                            b.TargetId,
                            id,
                            dangerWeight: 2f,
                            targetPartyMask: jailedMask,
                            actionId: b.ActionId);
                        sink.SubmitHazard(in jailedHazard);
                    }
                    else if (TryFindSafeGapBaitSpot(in world, src.PosXZ, b.HalfAngle, out var ampGapPos))
                    {
                        var anchor = b.TargetId != selfId && IsConeDirectionClearOfCells(in world, src.PosXZ, tgt.PosXZ, b.HalfAngle)
                            ? tgt.PosXZ
                            : ampGapPos;
                        var useEntity = b.TargetId != selfId && anchor == tgt.PosXZ ? b.TargetId : 0UL;
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = useEntity != 0UL ? GoalHintKind.StackOnAlly : GoalHintKind.PointAnchor,
                            TargetXZ = anchor,
                            TargetEntityId = useEntity,
                            RadiusYalms = 3f,
                            TargetPartyMask = outsideMask,
                            Weight = 5f,
                            StartSec = b.StartSec,
                            EndSec = b.EndSec,
                            IsMandatory = true
                        });
                    }
                    else if (b.TargetId != selfId)
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = tgt.PosXZ,
                            TargetEntityId = b.TargetId,
                            RadiusYalms = 3.5f,
                            TargetPartyMask = outsideMask,
                            Weight = 5f,
                            StartSec = b.StartSec,
                            EndSec = b.EndSec,
                            IsMandatory = true
                        });
                    }
                    else if (StackGatherHelper.TryResolveSelfGatherTarget(
                        in world,
                        5f,
                        jailedMask,
                        default,
                        out var gatherCenter,
                        out var gatherRadius))
                    {
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.StackOnAlly,
                            TargetXZ = gatherCenter,
                            TargetEntityId = 0UL,
                            RadiusYalms = gatherRadius,
                            TargetPartyMask = outsideMask,
                            Weight = 4f,
                            StartSec = b.StartSec,
                            EndSec = b.EndSec,
                            IsMandatory = false
                        });
                    }
                    continue;
                }

                if (b.TargetId == selfId)
                {
                    if (!selfJailed && TryFindSafeGapBaitSpot(in world, src.PosXZ, b.HalfAngle, out var gapPos))
                    {
                        var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : outsideMask;
                        sink.SubmitGoal(new GoalHintSpec
                        {
                            Kind = GoalHintKind.PointAnchor,
                            TargetXZ = gapPos,
                            RadiusYalms = 2f,
                            TargetPartyMask = selfMask,
                            Weight = 3f,
                            StartSec = b.StartSec,
                            EndSec = b.EndSec,
                            IsMandatory = false
                        });
                    }
                    continue;
                }

                var spreadHazStart = MathF.Max(world.NowSec, b.EndSec - 0.35f);
                var hazard = HazardSpec.Cone(
                    src.PosXZ,
                    facing,
                    40f,
                    b.HalfAngle,
                    spreadHazStart,
                    b.EndSec,
                    HazardCertainty.AllyOwnedDynamic,
                    b.TargetId,
                    id,
                    dangerWeight: 2f,
                    actionId: b.ActionId);
                sink.SubmitHazard(in hazard);
            }
        }

        private static bool IsConeDirectionClearOfCells(in EncounterWorldView world, Vector2 srcPos, Vector2 tgtPos, float halfAngle)
        {
            var d = tgtPos - srcPos;
            var len = d.Length();
            if (len < 3f)
                return false;
            var unit = d / len;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.IsDead)
                    continue;
                if (a.DataId != OidCharnelCell && a.DataId != OidCharnelCell1 && a.DataId != OidCharnelCell2)
                    continue;
                var cd = a.PosXZ - srcPos;
                var clen = cd.Length();
                if (clen <= 0.5f)
                    continue;
                var angle = MathF.Acos(Math.Clamp(Vector2.Dot(unit, cd / clen), -1f, 1f));
                if (angle <= halfAngle + 0.08f)
                    return false;
            }
            return true;
        }

        private bool TryFindSafeGapBaitSpot(in EncounterWorldView world, Vector2 srcPos, float halfAngle, out Vector2 bestPos)
        {
            Span<Vector2> cellDirs = stackalloc Vector2[8];
            var cellCount = 0;
            for (var i = 0; i < world.Actors.Length && cellCount < 8; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.IsDead)
                    continue;
                if (a.DataId != OidCharnelCell && a.DataId != OidCharnelCell1 && a.DataId != OidCharnelCell2)
                    continue;
                var d = a.PosXZ - srcPos;
                var len = d.Length();
                if (len > 0.5f)
                    cellDirs[cellCount++] = d / len;
            }

            if (cellCount == 0)
            {
                bestPos = default;
                return false;
            }

            var bestScore = -1f;
            bestPos = default;
            var selfDir = world.Player.PosXZ - srcPos;
            var selfLen = selfDir.Length();
            var selfUnit = selfLen > 0.5f ? selfDir / selfLen : new Vector2(0f, 1f);

            for (var s = 0; s < 16; s++)
            {
                var ang = (s * (MathF.PI * 2f / 16f)) - MathF.PI;
                var dir = MechanicsMath.DirectionFromFacing(ang);
                var minCellDot = 1f;
                for (var c = 0; c < cellCount; c++)
                {
                    var dot = Vector2.Dot(dir, cellDirs[c]);
                    if (dot > 1f - 1e-4f)
                        dot = 1f;
                    if (c == 0 || dot > minCellDot)
                        minCellDot = dot;
                }
                // Lower max dot with any cell means wider angular separation from all cells.
                var clearance = MathF.Acos(Math.Clamp(minCellDot, -1f, 1f)) - halfAngle;
                var proximityBonus = 0.25f * Vector2.Dot(dir, selfUnit);
                var score = clearance + proximityBonus;
                if (score > bestScore)
                {
                    bestScore = score;
                    bestPos = srcPos + (dir * 9f);
                }
            }

            return bestScore > -0.15f;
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

        private static SlotCandidateSpec MakeTowerSlot(byte idx, Vector2 pos, PartyPosition preferred, PartyPositionMask allowed, PartyBitMask forbidden) =>
            new()
            {
                SlotIndex = idx,
                AnchorXZ = pos,
                CoreRadiusYalms = 4f,
                PreferredPosition = preferred,
                AllowedPositions = allowed,
                ForbiddenPartyMask = forbidden,
                IsVitalSlot = true,
                MinSoakers = 1,
                MaxSoakers = 1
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

        private void RemoveBaitByActionAndTarget(uint actionId, ulong targetId)
        {
            if (targetId == 0UL)
            {
                RemoveBaitsByAction(actionId);
                return;
            }

            for (var i = _baitCount - 1; i >= 0; i--)
            {
                if (_baits[i].ActionId == actionId && _baits[i].TargetId == targetId)
                {
                    RemoveBaitAt(i);
                    return;
                }
            }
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

    private sealed class UndeadDeathmatchTowerComponent : EncounterComponent
    {
        private struct TowerEntry
        {
            public ulong CasterId;
            public Vector2 PosXZ;
            public float StartSec;
            public float EndSec;
        }

        private readonly ArenaChangesComponent _arena;
        private readonly TowerEntry[] _towers = new TowerEntry[4];
        private int _count;

        public UndeadDeathmatchTowerComponent(EncounterModule module, ArenaChangesComponent arena) : base(module)
        {
            _arena = arena;
        }

        public override void Reset()
        {
            Array.Clear(_towers, 0, _count);
            _count = 0;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidBloodyBondageUndeadDeathmatch);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidBloodyBondageUndeadDeathmatch || _count >= _towers.Length)
                return;

            var pos = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            for (var i = 0; i < _count; i++)
            {
                if (_towers[i].CasterId == caster.EntityId)
                {
                    _towers[i].PosXZ = pos;
                    _towers[i].StartSec = nowSec;
                    _towers[i].EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f;
                    return;
                }
            }

            _towers[_count++] = new TowerEntry
            {
                CasterId = caster.EntityId,
                PosXZ = pos,
                StartSec = nowSec,
                EndSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5f
            };
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId != AidBloodyBondageUndeadDeathmatch)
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
                if (world.NowSec > _towers[i].EndSec + 0.5f)
                    RemoveAt(i);
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_count == 0)
                return;

            if (_count == 1)
            {
                ref readonly var t = ref _towers[0];
                sink.SubmitGoal(new GoalHintSpec
                {
                    Kind = GoalHintKind.SoakDisk,
                    TargetXZ = t.PosXZ,
                    RadiusYalms = 6f,
                    TargetPartyMask = PartyBitMask.All8,
                    Weight = 7f,
                    StartSec = t.StartSec,
                    EndSec = t.EndSec,
                    IsMandatory = true
                });
                return;
            }

            // Deterministically sort first 2 towers: NW/West = Group 1 (LP1), SE/East = Group 2 (LP2).
            var idx0 = 0;
            var idx1 = 1;
            if (_count == 2)
            {
                var rel0 = _towers[0].PosXZ - _arena.Center;
                var rel1 = _towers[1].PosXZ - _arena.Center;
                var t1MoreNw = (rel1.X + rel1.Y) < (rel0.X + rel0.Y) - 0.5f;
                if (t1MoreNw)
                {
                    idx0 = 1;
                    idx1 = 0;
                }
            }

            var opt = Module.ActiveStrategy.GetOption("p4.bloody_bondage", "std_clock");
            var useRoleSplit = string.Equals(opt, "jp_role_split", StringComparison.OrdinalIgnoreCase);
            var useCnLpSplit = string.Equals(opt, "cn_lp_split", StringComparison.OrdinalIgnoreCase);
            var group0 = useRoleSplit ? PartyGroupHelper.SupportsMask
                : useCnLpSplit ? ChoreographyParsing.Group1Mask
                : ChoreographyParsing.Group1Mask;
            var group1 = useRoleSplit ? PartyGroupHelper.DpsMask
                : useCnLpSplit ? ChoreographyParsing.Group2Mask
                : ChoreographyParsing.Group2Mask;

            var slots = default(SlotCandidateBuffer8);
            var n = _count < 8 ? _count : 8;
            var earliestEnd = float.PositiveInfinity;
            for (var i = 0; i < n; i++)
            {
                var srcIdx = _count == 2 ? (i == 0 ? idx0 : idx1) : i;
                ref readonly var t = ref _towers[srcIdx];
                if (t.EndSec < earliestEnd)
                    earliestEnd = t.EndSec;

                var allowed = _count == 2 ? (i == 0 ? group0 : group1) : PartyPositionMask.All;
                slots[i] = new SlotCandidateSpec
                {
                    SlotIndex = (byte)i,
                    AnchorXZ = t.PosXZ,
                    CoreRadiusYalms = 6f,
                    AllowedPositions = allowed,
                    IsVitalSlot = true,
                    MinSoakers = 4,
                    MaxSoakers = 4
                };
            }

            sink.SubmitSlotAssignment(new SlotAssignmentSpec
            {
                RuleId = AidBloodyBondageUndeadDeathmatch,
                StageIndex = 0,
                Mode = SlotAssignmentMode.RoleBalancedPairStack,
                SlotCount = (byte)n,
                Slots = slots,
                ResolveAtSec = earliestEnd,
                AllowedPartyMask = PartyBitMask.All8
            });

            if (_count == 2 && world.Player.PartyPosition != PartyPosition.None)
            {
                var selfBit = world.Player.PartyPosition.ToMask();
                var oppIdx = (group0 & selfBit) != PartyPositionMask.None ? idx1
                    : ((group1 & selfBit) != PartyPositionMask.None ? idx0 : -1);
                if (oppIdx >= 0)
                {
                    ref readonly var opp = ref _towers[oppIdx];
                    var selfMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8;
                    var avoid = HazardSpec.Circle(
                        opp.PosXZ,
                        6f,
                        MathF.Max(world.NowSec, opp.EndSec - 0.35f),
                        opp.EndSec,
                        HazardCertainty.DeterministicStatic,
                        opp.CasterId,
                        AidBloodyBondageUndeadDeathmatch ^ unchecked((uint)opp.CasterId),
                        dangerWeight: 2.5f,
                        targetPartyMask: selfMask,
                        actionId: AidBloodyBondageUndeadDeathmatch);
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
            if (cast.ActionId != AidSanguineScratchFirst)
                return;

            // Round-2 stale guard: clear leftover Round-1 cones if an EventCast was missed.
            if (_count > 0 && nowSec > _cones[0].EndSec - 1f)
            {
                Array.Clear(_cones, 0, _count);
                _count = 0;
                _numCasts = 0;
            }
            if (_count >= _cones.Length)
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
            var hasNextWave = (_numCasts % 40) < 32;
            for (var i = 0; i < _count; i++)
            {
                ref readonly var c = ref _cones[i];
                var id = 0x905900u + (uint)i;
                var actionId = _numCasts < 8 ? AidSanguineScratchFirst : AidSanguineScratchRest;
                var hazStart = MathF.Max(world.NowSec, c.EndSec - 0.35f);
                var hazard = HazardSpec.Cone(c.OriginXZ, c.FacingRad, 40f, HalfAngle, hazStart, c.EndSec, id: id, dangerWeight: 2.5f, actionId: actionId);
                sink.SubmitHazard(in hazard);

                if (hasNextWave)
                {
                    var nextEnd = c.EndSec + 2.4f;
                    var nextStart = MathF.Max(world.NowSec, nextEnd - 0.35f);
                    var next = HazardSpec.Cone(c.OriginXZ, c.FacingRad + StepRad, 40f, HalfAngle, nextStart, nextEnd, id: 0x905940u + (uint)i, dangerWeight: 1f, actionId: AidSanguineScratchRest);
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
            public uint ActionId;
            public Vector2 OriginXZ;
            public bool IsDonut;
            public float StartSec;
            public float EndSec;
        }

        private struct TetherPair
        {
            public ulong SourceId;
            public ulong TargetId;
        }

        private readonly ArenaChangesComponent _arena;
        private readonly BatEntry[] _bats = new BatEntry[8];
        private int _batCount;
        private readonly BlastEntry[] _blasts = new BlastEntry[8];
        private int _blastCount;
        private readonly TetherPair[] _tethers = new TetherPair[8];
        private int _tetherCount;
        private int _numCasts;

        public BreakdownWingComponent(EncounterModule module, ArenaChangesComponent arena) : base(module)
        {
            _arena = arena;
        }

        public override void Reset()
        {
            Array.Clear(_bats, 0, _batCount);
            Array.Clear(_blasts, 0, _blastCount);
            Array.Clear(_tethers, 0, _tetherCount);
            _batCount = 0;
            _blastCount = 0;
            _tetherCount = 0;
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
                var start = actor.PosXZ;
                var end = _arena.Center - (start - _arena.Center);
                for (var i = 0; i < _batCount; i++)
                {
                    if (_bats[i].EntityId == actor.EntityId)
                    {
                        _bats[i].StartPos = start;
                        _bats[i].EndPos = end;
                        return;
                    }
                }
                if (_batCount < _bats.Length)
                    _bats[_batCount++] = new BatEntry { EntityId = actor.EntityId, StartPos = start, EndPos = end };
                return;
            }

            if (status.StatusId == SidVampettePattern && (status.ExtraParam == 0x426u || status.ExtraParam == 0x427u))
            {
                for (var i = 0; i < _batCount; i++)
                {
                    if (_bats[i].EntityId != actor.EntityId)
                        continue;

                    var isDonut = status.ExtraParam == 0x427u;
                    var origin = _numCasts == 0 ? _bats[i].EndPos : _bats[i].StartPos;
                    var actionId = isDonut
                        ? (_numCasts == 0 ? AidBreakwingBeat1 : AidBreakwingBeat2)
                        : (_numCasts == 0 ? AidBreakdownDrop1 : AidBreakdownDrop2);
                    UpsertBlast(actor.EntityId, actionId, origin, isDonut, nowSec, nowSec + 5.1f);
                    return;
                }
            }
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (AidBreakdownDrop1 or AidBreakdownDrop2 or AidBreakwingBeat1 or AidBreakwingBeat2))
                return;

            var isDonut = cast.ActionId is AidBreakwingBeat1 or AidBreakwingBeat2;
            var origin = cast.HasLocation ? cast.LocationXZ : caster.PosXZ;
            var endSec = cast.EndSec > nowSec ? cast.EndSec : nowSec + 1.0f;
            UpsertBlast(caster.EntityId, cast.ActionId, origin, isDonut, nowSec, endSec);
        }

        public override void OnTethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != TetherChains && tether.TetherId != TetherChainsStretched)
                return;
            if (source.EntityId == 0UL || tether.TargetEntityId == 0UL)
                return;
            // Reject Hell in a Cell Charnel Cell tethers (same TetherId 353).
            if (source.DataId is OidCharnelCell or OidCharnelCell1 or OidCharnelCell2)
                return;
            var isBatSource = source.DataId == OidVampetteFatale;
            var isPlayerSource = source.PartySlot >= 0 || source.IsPlayer;
            if (!isBatSource && !isPlayerSource)
                return;

            for (var i = 0; i < _tetherCount; i++)
            {
                if (_tethers[i].SourceId == source.EntityId && _tethers[i].TargetId == tether.TargetEntityId)
                    return;
            }
            if (_tetherCount < _tethers.Length)
                _tethers[_tetherCount++] = new TetherPair { SourceId = source.EntityId, TargetId = tether.TargetEntityId };
        }

        public override void OnUntethered(in EncounterActor source, in ActorTetherEvent tether, float nowSec)
        {
            if (tether.TetherId != 0u && tether.TetherId != TetherChains && tether.TetherId != TetherChainsStretched)
                return;
            for (var i = _tetherCount - 1; i >= 0; i--)
            {
                var match = tether.TargetEntityId != 0UL
                    ? (_tethers[i].SourceId == source.EntityId && _tethers[i].TargetId == tether.TargetEntityId)
                    : (_tethers[i].SourceId == source.EntityId || _tethers[i].TargetId == source.EntityId);
                if (match)
                {
                    var rem = _tetherCount - i - 1;
                    if (rem > 0)
                        Array.Copy(_tethers, i + 1, _tethers, i, rem);
                    _tethers[--_tetherCount] = default;
                }
            }
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is AidBreakdownDrop1 or AidBreakdownDrop2 or AidBreakwingBeat1 or AidBreakwingBeat2)
            {
                var removed = false;
                for (var i = _blastCount - 1; i >= 0; i--)
                {
                    if (_blasts[i].BatId == caster.EntityId)
                    {
                        var remaining = _blastCount - i - 1;
                        if (remaining > 0)
                            Array.Copy(_blasts, i + 1, _blasts, i, remaining);
                        _blasts[--_blastCount] = default;
                        removed = true;
                    }
                }
                if (removed && _blastCount == 0)
                    _numCasts++;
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
                var aid = b.ActionId != 0u ? b.ActionId : (b.IsDonut ? AidBreakwingBeat1 : AidBreakdownDrop1);
                var id = aid ^ unchecked((uint)b.BatId);
                var hazStart = MathF.Max(world.NowSec, b.EndSec - 0.35f);
                var hazard = b.IsDonut
                    ? HazardSpec.Donut(b.OriginXZ, 4f, 15f, hazStart, b.EndSec, ownerEntityId: b.BatId, id: id, dangerWeight: 2.5f, actionId: aid)
                    : HazardSpec.Circle(b.OriginXZ, 7f, hazStart, b.EndSec, ownerEntityId: b.BatId, id: id, dangerWeight: 2.5f, actionId: aid);
                sink.SubmitHazard(in hazard);
            }

            var selfId = world.Player.EntityId;
            var batId = 0UL;
            for (var i = 0; i < _tetherCount; i++)
            {
                ulong candidate = 0UL;
                if (_tethers[i].SourceId == selfId)
                    candidate = _tethers[i].TargetId;
                else if (_tethers[i].TargetId == selfId)
                    candidate = _tethers[i].SourceId;
                if (candidate != 0UL && world.TryFindActor(candidate, out var candActor) && candActor.DataId == OidVampetteFatale)
                {
                    batId = candidate;
                    break;
                }
            }
            if (batId == 0UL || !world.TryFindActor(batId, out var bat))
                return;

            sink.SubmitCoupledBand(new CoupledBandSpec
            {
                RuleId = TetherChains,
                Kind = CoupledBandKind.PairDistanceBand,
                PartnerEntityId = batId,
                AnchorXZ = bat.PosXZ,
                MinDistanceYalms = 0f,
                MaxDistanceYalms = TetherLeashRadius,
                StartSec = world.NowSec,
                EndSec = world.NowSec + 1.0f,
                Weight = 4.5f,
                ActionId = TetherChains,
                IsContinuous = true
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

        private void UpsertBlast(ulong batId, uint actionId, Vector2 originXZ, bool isDonut, float startSec, float endSec)
        {
            for (var i = 0; i < _blastCount; i++)
            {
                if (_blasts[i].BatId == batId)
                {
                    _blasts[i].ActionId = actionId;
                    _blasts[i].OriginXZ = originXZ;
                    _blasts[i].IsDonut = isDonut;
                    _blasts[i].StartSec = startSec;
                    _blasts[i].EndSec = endSec;
                    return;
                }
            }
            if (_blastCount < _blasts.Length)
            {
                _blasts[_blastCount++] = new BlastEntry
                {
                    BatId = batId,
                    ActionId = actionId,
                    OriginXZ = originXZ,
                    IsDonut = isDonut,
                    StartSec = startSec,
                    EndSec = endSec
                };
            }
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
