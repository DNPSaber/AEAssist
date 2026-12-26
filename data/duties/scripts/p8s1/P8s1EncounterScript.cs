using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P8s1;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 884 for duty 'p8s1' (Territory 1088).
/// </summary>
public sealed class P8s1EncounterScript : MultiBossEncounterScript
{
    public const string Key = "p8s1";
    public const uint MapTerritoryId = 1088u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P8s1EncounterScript()
    {
        RegisterBoss(new P8S1Module(), [0x3AC9u]);
        RegisterBoss(new P8S2Module(), [0x3AE5u]);
    }

    private sealed class P8S1Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public P8S1Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Savage/P8S1Hephaistos/P8S1.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
            b.Oid(0x3AC9u, 10, isBoss: true);
            b.SimpleAoe(31015u, HazardShape.Rect, 10f, 5f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30995u, HazardShape.Rect, 14f, 21f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(30994u, HazardShape.Rect, 42f, 14f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31059u, HazardShape.Rect, 14f, 42f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31058u, HazardShape.Rect, 42f, 7f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31060u, HazardShape.Circle, 15f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // Sunforge and Conceptual Flare telegraph cues
            b.CombatHint(CombatHintKind.Raidwide, actionId: 30992u, severity: 2, hintCode: "sunforge_center");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 30993u, severity: 2, hintCode: "sunforge_sides");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 30996u, severity: 2, hintCode: "conceptual_octaflare");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 30997u, severity: 2, hintCode: "conceptual_tetraflare");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 30998u, severity: 2, hintCode: "conceptual_tetraflare_centaur");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 30999u, severity: 2, hintCode: "conceptual_diflare");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 31005u, severity: 2, hintCode: "octaflare");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 31006u, severity: 2, hintCode: "tetraflare");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 31007u, severity: 2, hintCode: "nest_of_flamevipers");
            // Rearing Rampage multi-hit raidwide
            b.CombatHint(CombatHintKind.Raidwide, actionId: 31028u, severity: 4, hintCode: "rearing_rampage_second");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 31061u, severity: 4, hintCode: "rearing_rampage_last");
            // Cthonic Vent AoEs and movement cues (range 23 circle)
            b.CombatHint(CombatHintKind.Raidwide, actionId: 31011u, severity: 2, hintCode: "cthonic_vent_diag");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 31012u, severity: 2, hintCode: "cthonic_vent_near");
            b.SimpleAoe(31013u, HazardShape.Circle, 23f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 5f);
            b.SimpleAoe(31054u, HazardShape.Circle, 23f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
            b.SimpleAoe(31014u, HazardShape.Circle, 23f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
            // Snaking Kick (range 10 circle) and Gorgospit (range 60 width 10 rect)
            b.SimpleAoe(31017u, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 2f);
            b.SimpleAoe(31026u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 6f);
            // Quadrupedal Impact/Crush and Blazing Footfalls telegraphs
            b.CombatHint(CombatHintKind.Raidwide, actionId: 31236u, severity: 3, hintCode: "quadrupedal_impact");
            b.CombatHint(CombatHintKind.Raidwide, actionId: 31237u, severity: 3, hintCode: "quadrupedal_crush");
            b.SimpleAoe(28933u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 0.8f);
            b.SimpleAoe(31036u, HazardShape.Circle, 60f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 2f);
            b.SimpleAoe(31037u, HazardShape.Circle, 30f, 0f, 0f, AoeOriginSource.CastLocation, defaultDurationSec: 2f);
            // Gorgon gaze and stack debuffs
            b.Status(3327u, 1327); // BreathOfTheGorgon
            b.Status(3351u, 1351); // EyeOfTheGorgon (cone gaze)
            b.Status(3352u, 1352); // CrownOfTheGorgon (circle gaze)
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 2.5f, actionId: 31045u, isTankBuster: true, defaultDurationSec: 5f));
            ActivatePersistentComponent(new BaitAwayComponent(this, HazardShape.Rect, 60f, 2.5f, actionId: 31046u, isTankBuster: true, defaultDurationSec: 3.4f));
            ActivatePersistentComponent(new KnockbackComponent(this, 28937u, 20f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 28932u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 28934u, 30f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 28935u, 35f, isRadial: true, ignoreImmunity: false, isDrawIn: false));
            ActivatePersistentComponent(new KnockbackComponent(this, 31038u, 10f, isRadial: false, ignoreImmunity: false, isDrawIn: false, isSplitLeftRight: true));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 29390u, 6f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 31029u, 6f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 31003u, 6f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 31031u, 6f));
        }
    }

    private sealed class P8S2Module : EcsEncounterModule
    {
        public override string DutyKey => Key;
        public override uint TerritoryId => MapTerritoryId;

        public P8S2Module()
            : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
        {
            RegisterComponents();
        }

        protected override void BuildBlueprint(DutyEcsBuilder b)
        {
            // Source: Endwalker/Savage/P8S2Hephaistos/P8S2.cs
            b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
            b.Oid(0x3AE5u, 10, isBoss: true);
            b.SimpleAoe(31370u, HazardShape.Circle, 6f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
            b.SimpleAoe(31368u, HazardShape.Circle, 8f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);

            // Ashing Blaze left/right half-arena cleaves (range 46 width 21 -> halfWidth 10.5)
            b.SimpleAoe(31191u, HazardShape.Rect, 46f, 10.5f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 6f);
            b.SimpleAoe(31192u, HazardShape.Rect, 46f, 10.5f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 6f);
            // End of Days lane rect AoEs (range 60 width 10 -> halfWidth 5)
            b.SimpleAoe(31371u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 6f);
            b.SimpleAoe(31161u, HazardShape.Rect, 60f, 5f, 0f, AoeOriginSource.SourceActor, defaultDurationSec: 6f);
            // Tyrant's Unholy Darkness tankbuster
            b.CombatHint(CombatHintKind.TankBuster, actionId: 31198u, severity: 5, hintCode: "tyrants_unholy_darkness");
            // Natural Alignment / High Concept / InEvent statuses
            b.Status(2552u, 2552); // NaturalAlignmentMechanic
            b.Status(2999u, 2999); // InEvent
            b.Status(3349u, 3349); // InverseMagicks
        }

        protected override void OnInitializeComponents()
        {
            base.OnInitializeComponents();
            RegisterComponents();
        }

        private void RegisterComponents()
        {
            ActivatePersistentComponent(new StackWithCastComponent(this, 31165u, 6f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 31166u, 5f));
            ActivatePersistentComponent(new StackWithCastComponent(this, 31167u, 6f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 31168u, 6f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 30192u, 6f));
            ActivatePersistentComponent(new SpreadFromCastComponent(this, 31195u, 6f));
            ActivatePersistentComponent(new TowerComponent(this, 31189u, defaultRadiusYalms: 4f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
            ActivatePersistentComponent(new TowerComponent(this, 31196u, defaultRadiusYalms: 3f, defaultMinSoakers: 1, defaultMaxSoakers: 1));
        }
    }
}
