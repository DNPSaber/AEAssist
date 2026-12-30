using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T15hydra;

/// <summary>
/// Encounter script for A Relic Reborn: the Hydra, duty 't15hydra' (Territory 369, CFC 75).
/// Verified against CN Lumina Excel (683-689, 1277-1281), T369 planmap.lgb MapRange 4600174, and BMR CFC 75.
/// Strictly excludes neighboring dungeon/Chimera IDs (<=681, 690+, 1282-1285).
/// </summary>
public sealed class T15hydraEncounterScript : EcsEncounterModule
{
    public const string Key = "t15hydra";
    public const uint MapTerritoryId = 369u;

    private const uint OidHydra = 0x6A1u;
    private const uint OidWyvern = 0x6A2u;

    private const uint AidWhiteBreath = 683u;
    private const uint AidHeadRegrow = 684u;
    private const uint AidFireball = 685u;
    private const uint AidFireballAlt = 686u;
    private const uint AidIceball = 687u;
    private const uint AidIceballAlt = 688u;
    private const uint AidRadiantBreath = 689u;
    private const uint AidSearingLine = 1277u;
    private const uint AidTriumvirate = 1278u;
    private const uint AidBalancedStrike = 1279u;
    private const uint AidFearItself = 1280u;
    private const uint AidBravery = 1281u;

    // Inside planmap.lgb MapRange 4600174 cylinder (center=(-258.86, 19.43), r=39).
    private static readonly ArenaBoundsSpec HydraArena =
        ArenaBoundsSpec.Circle(new Vector2(-257.04f, 17.44f), 30f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T15hydraEncounterScript()
        : base(HydraArena)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(HydraArena);
        b.Oid(OidHydra, 10, isBoss: true);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Fear Itself (donut): ct=5, ER=54 (+4y hitbox = 58f outer, 6f inner), castSec=6.0, omen=0.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidFearItself,
            HazardShape.Donut,
            58f,
            6f,
            originSource: AoeOriginSource.SourceActor,
            defaultDurationSec: 6.0f));

        // Radiant Breath / Starlight Breath (donut): ct=2, ER=20, inner=6f, castSec=3.0, omen=0.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidRadiantBreath,
            HazardShape.Donut,
            20f,
            6f,
            originSource: AoeOriginSource.SourceActor,
            defaultDurationSec: 3.0f));

        // Fireball / Iceball: ct=2, ER=6, targetArea=true, castSec=3.0, omen=1.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidFireball,
            HazardShape.Circle,
            6f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidIceball,
            HazardShape.Circle,
            6f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 3.0f));

        // Balanced Strike: ct=3, ER=6 (+4y hitbox = 10f), halfAngle=1.047 (120 deg), castSec=2.0, omen=5.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidBalancedStrike,
            HazardShape.Cone,
            10f,
            1.047f,
            originSource: AoeOriginSource.SourceActor,
            defaultDurationSec: 2.0f));

        // White Breath: ct=3, ER=10 (+4y hitbox = 14f), halfAngle=1.047 (120 deg), castSec=2.5, omen=5.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidWhiteBreath,
            HazardShape.Cone,
            14f,
            1.047f,
            originSource: AoeOriginSource.SourceActor,
            defaultDurationSec: 2.5f));

        // Add (0x6A2) instant line cleave: ct=4, ER=15 (+2.88f = 17.88f), xAxis=11 (halfWidth=5.5f), castSec=0, omen=0.
        ActivatePersistentComponent(new CleaveComponent(
            this,
            AidSearingLine,
            HazardShape.Rect,
            17.88f,
            5.5f,
            activeOnlyDuringCast: false,
            enemyOids: [OidWyvern],
            originAtTarget: false));

        // Triumvirate: ct=3, ER=9 (+4y hitbox = 13f), castSec=0.5, omen=0 (scoped to Hydra 0x6A1).
        ActivatePersistentComponent(new CleaveComponent(
            this,
            AidTriumvirate,
            HazardShape.Cone,
            13f,
            0.873f,
            activeOnlyDuringCast: false,
            enemyOids: [OidHydra],
            originAtTarget: false));

        ActivatePersistentComponent(new KnockbackComponent(
            this,
            AidBalancedStrike,
            10f,
            isRadial: true,
            ignoreImmunity: false,
            isDrawIn: false));

        ActivatePersistentComponent(new CombatHintsComponent(
            this,
            [
                new CombatHintRule
                {
                    Kind = CombatHintKind.Interrupt,
                    ActionId = AidBravery,
                    Severity = 4,
                    HintCode = "interrupt"
                }
            ]));

        ActivatePersistentComponent(new HydraOwnershipComponent(this));
    }

    private sealed class HydraOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Verified non-telegraphed helper / transition casts in the Hydra 683-689 block.
            sink.RegisterOwnedActionId(AidHeadRegrow);
            sink.RegisterOwnedActionId(AidFireballAlt);
            sink.RegisterOwnedActionId(AidIceballAlt);
        }
    }
}
