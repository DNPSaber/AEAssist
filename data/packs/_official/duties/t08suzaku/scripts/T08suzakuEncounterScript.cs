using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T08suzaku;

/// <summary>
/// Encounter script for Hells' Kier Normal ('t08suzaku', Territory 810, CFC 596).
/// Verified against Lumina sqpack, planmap.lgb (outer Cylinder center=(100,100) r=20.2),
/// and cross-checked against ex7suzaku (zero Extreme-only IDs).
/// Clean Omen 2 line 12839u is intentionally left to AutoHazardSensor.
/// </summary>
public sealed class T08suzakuEncounterScript : EcsEncounterModule
{
    public const string Key = "t08suzaku";
    public const uint MapTerritoryId = 810u;

    private const uint OidSuzaku = 0x2459u;

    private const uint AidCremateRaidwide = 12831u;
    private const uint AidCremateTb = 12832u;
    private const uint AidScreamsOfTheDamned = 12833u;
    private const uint AidScarletFever = 12834u;
    private const uint AidWingedSlash = 12835u;
    private const uint AidRebirthCircle = 12837u;
    private const uint AidRuthlessRefrainRaidwide = 12844u;
    private const uint AidMesmerizingDrawIn = 12847u;
    private const uint AidRuthlessKnockback = 12848u;
    private const uint AidPhantomFlurryTb = 12849u;
    private const uint AidPhantomFlurryCone = 12851u;
    private const uint AidSouthronStar = 12852u;
    private const uint AidFlameSpread = 12853u;
    private const uint AidWellOfFlame = 12854u;
    private const uint AidPhoenixRush = 12859u;
    private const uint AidIncandescentDiveA = 12864u;
    private const uint AidIncandescentDiveB = 12865u;

    private const uint IconFlameSpread = 139u;

    // Verified Normal cast wrappers and instant/non-telegraphed resolves (zero Extreme IDs).
    private static readonly uint[] OwnedShellActionIds =
    [
        12836u, 12840u, 12845u, 12850u, 12855u, 12860u, 12861u, 12862u
    ];

    public T08suzakuEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Verified against planmap.lgb outer Cylinder (100,100) r=20.2.
        b.BaseArena(ArenaBoundsSpec.Circle(new Vector2(100f, 100f), 20f));
        b.Oid(OidSuzaku, 10, isBoss: true);

        // Explicit Lumina cast durations (fixes 4.0s defaults: 12837=15s, 12851=6s, 12835/12859=3s).
        b.SimpleAoe(AidRebirthCircle, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 15f);
        b.SimpleAoe(AidWellOfFlame, HazardShape.Rect, 41f, 10f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4f);
        b.SimpleAoe(AidPhoenixRush, HazardShape.Rect, 55f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3f);
        b.SimpleAoe(AidWingedSlash, HazardShape.Cone, 40f, 0.785f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3f);
        b.SimpleAoe(AidPhantomFlurryCone, HazardShape.Cone, 41f, 1.571f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 6f);

        // No-Omen dive rects (Lumina CT=4, ER=40, XA=20 -> hw=10, cast=4.5s, omen=0).
        b.SimpleAoe(AidIncandescentDiveA, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.SourceActor, isCharge: false, defaultDurationSec: 4.5f);
        b.SimpleAoe(AidIncandescentDiveB, HazardShape.Rect, 40f, 10f, 0f, AoeOriginSource.SourceActor, isCharge: false, defaultDurationSec: 4.5f);

        b.CombatHint(CombatHintKind.TankBuster, actionId: AidPhantomFlurryTb, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.TankBuster, actionId: AidCremateTb, statusId: 0u, severity: 4, hintCode: "tankbuster");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidRuthlessRefrainRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidCremateRaidwide, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidSouthronStar, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidScreamsOfTheDamned, statusId: 0u, severity: 3, hintCode: "raidwide");
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidScarletFever, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        ActivatePersistentComponent(new SuzakuOwnershipComponent(this, OwnedShellActionIds));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x245Bu], priority: 10));
        ActivatePersistentComponent(new AddsPriorityComponent(this, [0x245Au], priority: 10));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconFlameSpread, 6f, durationSec: 5.1f, clearActionId: AidFlameSpread));
        // Paired draw-in (12847, VFX=76) and knockback (12848, VFX=75).
        ActivatePersistentComponent(new KnockbackComponent(this, AidRuthlessKnockback, 8f, isRadial: true, ignoreImmunity: false, isDrawIn: false, stopAfterWall: true));
        ActivatePersistentComponent(new KnockbackComponent(this, AidMesmerizingDrawIn, 8f, isRadial: true, ignoreImmunity: false, isDrawIn: true, stopAfterWall: true));
    }

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    private sealed class SuzakuOwnershipComponent : EncounterComponent
    {
        private readonly uint[] _actionIds;

        public SuzakuOwnershipComponent(EncounterModule module, uint[] actionIds)
            : base(module)
        {
            _actionIds = actionIds;
        }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < _actionIds.Length; i++)
                sink.RegisterOwnedActionId(_actionIds[i]);
        }
    }
}
