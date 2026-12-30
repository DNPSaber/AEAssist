using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.TW1fa1045;

/// <summary>
/// Encounter script for The Bowl of Embers (4p MSQ Ifrit Normal), duty 't_w1fa_1045' (Territory 1045, CFC 56).
/// Verified against read-only flow.json (Circle(0,0,19.5)), T1045 bg.lgb envlocation (0,0),
/// CN Lumina block (453-465, 733-734), and BMR CFC 56.
/// Strictly excludes 8p t05ifrith (0xD1, 1353-1359) and EX4 ex4ifrit (0xD3, 1528-1536, 1677).
/// </summary>
public sealed class TW1fa1045EncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "t_w1fa_1045";
    public const uint MapTerritoryId = 1045u;

    private const uint OidIfritNormal = 0xCFu;
    private const uint OidInfernalNail = 0xD0u;

    private const uint AidIncinerate = 453u;
    private const uint AidVulcanBurst = 454u;
    private const uint AidEruptionShell = 455u;
    private const uint AidRadiantPlumeShell = 456u;
    private const uint AidCrimsonCyclone = 457u;
    private const uint AidHellfire = 458u;
    private const uint AidEruption = 733u;
    private const uint AidRadiantPlume = 734u;

    // Matches read-only data/packs/_official/duties/t_w1fa_1045/flow.json (boss_1, DataId 207).
    private static readonly ArenaBoundsSpec IfritNormalArena =
        ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 19.5f);

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public TW1fa1045EncounterScript()
        : base(IfritNormalArena)
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidInfernalNail], priority: 20, reasonCode: "infernal_nail"));
        ActivatePersistentComponent(new NailEnrageHintComponent(this));

        // Eruption / Radiant Plume: ct=2, ER=8, targetArea=true, castSec=3.0 (omen=6/7).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidEruption,
            HazardShape.Circle,
            8f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidRadiantPlume,
            HazardShape.Circle,
            8f,
            originSource: AoeOriginSource.CastLocation,
            defaultDurationSec: 3.0f));

        // Crimson Cyclone (Omen=0 blind spot): ct=4, ER=38 (+5y hitbox = 43f), xAxis=12 (halfWidth=6f), castSec=3.0.
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidCrimsonCyclone,
            HazardShape.Rect,
            43f,
            6f,
            originSource: AoeOriginSource.SourceActor,
            defaultDurationSec: 3.0f));

        // Incinerate: ct=3, ER=10 (+6y hitbox/margin = 16f), castSec=0, omen=0 (instant cleave; must NOT gate on IsCasting).
        ActivatePersistentComponent(new CleaveComponent(
            this,
            AidIncinerate,
            HazardShape.Cone,
            16f,
            1.047f,
            activeOnlyDuringCast: false,
            enemyOids: [OidIfritNormal],
            originAtTarget: false));

        ActivatePersistentComponent(new CombatHintsComponent(
            this,
            [
                new CombatHintRule
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionId = AidVulcanBurst,
                    Severity = 3,
                    HintCode = "vulcan_burst"
                },
                new CombatHintRule
                {
                    Kind = CombatHintKind.Raidwide,
                    ActionId = AidHellfire,
                    Severity = 5,
                    HintCode = "hellfire"
                }
            ]));

        ActivatePersistentComponent(new IfritNormalOwnershipComponent(this));
    }

    private sealed class IfritNormalOwnershipComponent(EncounterModule module) : EncounterComponent(module)
    {
        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Verified cast-bar shells in the 453-458 MSQ Ifrit block.
            sink.RegisterOwnedActionId(AidEruptionShell);
            sink.RegisterOwnedActionId(AidRadiantPlumeShell);
        }
    }

    /// <summary>Emits a soft raidwide/enrage hint countdown when the Infernal Nail becomes targetable.</summary>
    private sealed class NailEnrageHintComponent(EncounterModule module) : EncounterComponent(module)
    {
        private float _enrageAtSec;

        public override void Reset() => _enrageAtSec = 0f;

        public override void Update(in EncounterWorldView world)
        {
            var alive = false;
            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var a = ref world.Actors[i];
                if (a.DataId == OidInfernalNail && a.IsTargetable && !a.IsDead)
                {
                    alive = true;
                    break;
                }
            }

            if (alive && _enrageAtSec <= 0f)
                _enrageAtSec = world.NowSec + 35f;
            else if (!alive)
                _enrageAtSec = 0f;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (_enrageAtSec <= 0f)
                return;
            sink.SubmitCombatHint(new CombatHintSpec
            {
                Kind = CombatHintKind.Raidwide,
                ActionOrStatusId = AidHellfire,
                TriggerAtSec = _enrageAtSec,
                Severity = 5,
                HintCode = "nail_enrage"
            });
        }
    }
}
