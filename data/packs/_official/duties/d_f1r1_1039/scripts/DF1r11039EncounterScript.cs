using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.DF1r11039;

/// <summary>
/// Encounter script for 'd_f1r1_1039' (The Thousand Maws of Toto-Rak, Territory 1039, CFC 1).
/// Covers all 3 boss encounters (Coeurl O' Nine Tails x2 and Graffias) with 6.1 reworked arenas.
/// </summary>
public sealed class DF1r11039EncounterScript : MultiBossEncounterScript
{
    public const string Key = "d_f1r1_1039";
    public const uint MapTerritoryId = 1039u;

    // Verified Boss/Add DataIds (BNpcBase) from GarlandTools zone 61, XIVAPI v2, flow.json, and BMR D053Graffias.
    public const uint OidCoeurl = 0x10Eu;          // 270: Coeurl O' Nine Tails (Boss 1 & Boss 2, BNpcName 442)
    public const uint OidWardensWhip = 0x10Fu;     // 271: Warden's Whip (Boss 2 add, BNpcName 441)
    public const uint OidWardensWhipAlt = 0x54Bu;  // 1355: Warden's Whip variant (Boss 2 add, BNpcName 441)

    public const uint OidGraffias = 0x103u;        // 259: Graffias (Boss 3, matches flow.json primaryBossDataId=259)
    public const uint OidComesmite = 0x104u;       // 260: Comesmite (Boss 3 add, BNpcName 443)
    public const uint OidGraffiasTail = 0x10Au;    // 266: Graffias's tail (Boss 3 add, BNpcName 440)
    public const uint OidFleshyPod = 0x23Cu;       // 572: Fleshy Pod (Boss 3, BMR D053Graffias)
    public const uint OidPollenZone = 2000404u;    // 0x1E8614: Pollen voidzone EObj (sgvf_w_lvd_b0098.sgb)

    // Verified Graffias ActionIds from CN Lumina and BMR D053Graffias.cs.
    public const uint AidRealmShaker = 697u;       // ct=5, er=6, cast=0, omen=0 (instant ~9y around boss)
    public const uint AidStickyWeb = 698u;         // ct=1, r=30, cast=1.5, omen=0 (spawns Fleshy Pod at target)
    public const uint AidSilkscreen = 701u;        // ct=4, er=15, xAxis=4, cast=2.5, omen=2 (18x4 line from boss)
    public const uint AidDeadlyThrust = 702u;      // ct=2, er=60, cast=2.0, omen=0 (spawns PollenZone voidzone)
    public const uint AidTailMolt = 704u;          // ct=1, cast=0, omen=0 (visual: spawns Graffias's tail)
    public const uint AidPodBurst = 730u;          // ct=5, er=6, cast=3.0, omen=1 (7.05y circle from Fleshy Pod)

    // 6.1 reworked arenas verified against flow.json (read-only) and planmap.lgb.
    public static readonly ArenaBoundsSpec Boss1Arena = ArenaBoundsSpec.Circle(new Vector2(-112.565f, 111.973f), 13.3f);
    public static readonly ArenaBoundsSpec Boss2Arena = ArenaBoundsSpec.Circle(new Vector2(-79.708f, -47.811f), 11.2f);
    public static readonly ArenaBoundsSpec Boss3Arena = ArenaBoundsSpec.Circle(new Vector2(222.593f, -143.524f), 15.6f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public DF1r11039EncounterScript()
    {
        // Both Boss 1 and Boss 2 spawn the exact same BNpcBase DataId (0x10E).
        // Registering two separate 0x10E stages would lock Boss 2 into Boss 1's arena inside
        // MultiBossEncounterScript.FindStageByBossDataId, so a single module manages both arenas
        // via SetArenaModifier based on boss/player position.
        RegisterBoss(new D051D052CoeurlModule(), [OidCoeurl], Boss1Arena);
        RegisterBoss(new D053GraffiasModule(), [OidGraffias], Boss3Arena);
    }

    private sealed class D051D052CoeurlModule : EncounterModule
    {
        private const ushort ModIdBoss2Arena = 0x1039;
        private const short ModPrioBoss2Arena = 20;

        public D051D052CoeurlModule()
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
            // Boss 1 & Boss 2 action IDs (e.g. Acid Mist) have no verified runtime anchor in Lumina/FFLogs/BMR;
            // keep action buckets empty to avoid fabricating IDs and let AutoHazardSensor handle omen AoEs.
            ActivatePersistentComponent(new CoeurlArenaSelectorComponent(this, ModIdBoss2Arena, ModPrioBoss2Arena));
            ActivatePersistentComponent(new AddsPriorityComponent(
                this,
                [OidWardensWhip, OidWardensWhipAlt],
                priority: 10,
                kind: PriorityTargetKind.FocusAdd,
                reasonCode: "focus_wardens_whip"));
        }

        /// <summary>Switches between Boss 1 and Boss 2 calibrated arenas while preserving clean Reset().</summary>
        private sealed class CoeurlArenaSelectorComponent(
            EncounterModule module,
            ushort boss2ModifierId,
            short boss2Priority) : EncounterComponent(module)
        {
            private const float SwitchRangeSq = 45f * 45f;
            private bool _usingBoss2Arena;

            public override void Reset()
            {
                _usingBoss2Arena = false;
                Module.ClearArenaModifier(boss2ModifierId);
            }

            public override void Update(in EncounterWorldView world)
            {
                var refPos = world.Player.PosXZ;
                var hasRef = world.Player.EntityId != 0UL && float.IsFinite(refPos.X) && float.IsFinite(refPos.Y);

                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.DataId != OidCoeurl || a.IsDead || !a.IsHostile)
                        continue;
                    refPos = a.PosXZ;
                    hasRef = float.IsFinite(refPos.X) && float.IsFinite(refPos.Y);
                    break;
                }

                if (!hasRef)
                    return;

                var d1 = Vector2.DistanceSquared(refPos, Boss1Arena.CenterXZ);
                var d2 = Vector2.DistanceSquared(refPos, Boss2Arena.CenterXZ);

                if (d2 < d1 && d2 <= SwitchRangeSq)
                {
                    if (!_usingBoss2Arena)
                    {
                        var bounds = Boss2Arena;
                        Module.SetArenaModifier(boss2ModifierId, boss2Priority, ArenaModifierOp.ReplaceOuter, in bounds);
                        _usingBoss2Arena = true;
                    }
                }
                else if (d1 <= SwitchRangeSq && _usingBoss2Arena)
                {
                    Module.ClearArenaModifier(boss2ModifierId);
                    _usingBoss2Arena = false;
                }
            }
        }
    }

    private sealed class D053GraffiasModule : EncounterModule
    {
        public D053GraffiasModule()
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
            // Source: RealmReborn/Dungeon/D05Totorak/D053Graffias.cs cross-checked with CN Lumina and flow.json.
            // CastType=5 (PodBurst) and CastType=4 (Silkscreen) originate from SourceActor, not CastLocation.
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidPodBurst,
                HazardShape.Circle,
                7.05f,
                originSource: AoeOriginSource.SourceActor,
                defaultDurationSec: 3.0f));
            ActivatePersistentComponent(new SimpleAoeComponent(
                this,
                AidSilkscreen,
                HazardShape.Rect,
                18f,
                2f,
                originSource: AoeOriginSource.SourceActor,
                defaultDurationSec: 2.5f));
            ActivatePersistentComponent(new CombatHintsComponent(this, [
                new CombatHintRule { Kind = CombatHintKind.Mitigation, ActionId = AidDeadlyThrust, StatusId = 0u, Severity = 3, HintCode = "mitigation" },
                new CombatHintRule { Kind = CombatHintKind.Mitigation, ActionId = AidStickyWeb, StatusId = 0u, Severity = 3, HintCode = "mitigation" },
            ]));
            ActivatePersistentComponent(new GraffiasVisualOwnershipComponent(this));
            ActivatePersistentComponent(new VoidzoneComponent(this, 10f, entityDataId: OidPollenZone, dropActionId: 0u));
            ActivatePersistentComponent(new GraffiasAddsPriorityComponent(this));
        }

        /// <summary>Manually registers non-AoE / Mitigation / instant Graffias action IDs omitted by CombatHintsComponent.</summary>
        private sealed class GraffiasVisualOwnershipComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void RegisterOwnedIds(IMechanicSink sink)
            {
                sink.RegisterOwnedActionId(AidRealmShaker);
                sink.RegisterOwnedActionId(AidStickyWeb);
                sink.RegisterOwnedActionId(AidDeadlyThrust);
                sink.RegisterOwnedActionId(AidTailMolt);
            }
        }

        /// <summary>Matches BMR D053Graffias priority: tail=20, comesmite=20 while tail is alive else 10.</summary>
        private sealed class GraffiasAddsPriorityComponent(EncounterModule module) : EncounterComponent(module)
        {
            public override void Emit(in EncounterWorldView world, IMechanicSink sink)
            {
                var haveTail = false;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (!a.IsDead && a.IsTargetable && a.IsHostile && a.DataId == OidGraffiasTail)
                    {
                        haveTail = true;
                        break;
                    }
                }

                var comesmitePriority = haveTail ? 20 : 10;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var a = ref world.Actors[i];
                    if (a.IsDead || !a.IsTargetable || !a.IsHostile)
                        continue;

                    if (a.DataId == OidGraffiasTail)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = a.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = 20,
                            ReasonCode = "focus_graffias_tail"
                        });
                    }
                    else if (a.DataId == OidComesmite)
                    {
                        sink.SubmitPriorityTarget(new PriorityTargetSpec
                        {
                            EntityId = a.EntityId,
                            DataId = a.DataId,
                            Kind = PriorityTargetKind.FocusAdd,
                            Priority = comesmitePriority,
                            ReasonCode = "focus_comesmite"
                        });
                    }
                }
            }
        }
    }
}
