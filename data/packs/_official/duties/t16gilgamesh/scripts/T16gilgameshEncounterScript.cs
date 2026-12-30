using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.T16gilgamesh;

/// <summary>
/// Encounter script for Battle on the Big Bridge (t16gilgamesh, Territory 366, CFC 76).
/// Replaces legacy ArenaBoundsSpec.Unbounded() with planmap.lgb LVD_maprange_01 bounds spanning
/// both combat platforms and the connecting bridge. Cross-checked against CN client Lumina block
/// (2108..2119, 2159), BMR CFC 76 stub, and blacklists for t17bigkeep (T396) and t05yojimbo (T806).
/// </summary>
public sealed class T16gilgameshEncounterScript : EcsEncounterModule
{
    public const string Key = "t16gilgamesh";
    public const uint MapTerritoryId = 366u;

    // Actor OID (preserved from BMR CFC 76; t17bigkeep 0xE24/0xE25 and t05yojimbo 0x25FD/0x25FF strictly excluded).
    public const uint OidGilgamesh = 0xB07u;

    // Action IDs (verified CN Lumina block 2108..2119 plus 2159; t17bigkeep and t05yojimbo strictly excluded).
    public const uint AidWhirlwindCast = 2109u;      // 3.0s, CT=5, er=6, Omen=1
    public const uint AidBitterEndCleave = 2110u;    // 0.0s, CT=3, er=8, Omen=0 (boss cleave)
    public const uint AidBitterEndCast = 2111u;      // 3.0s, CT=3, er=8, Omen=4
    public const uint AidKneelAndApologize = 2117u;  // 17.0s, CT=2, r=100, er=8, Omen=0
    public const uint AidBombExplosion = 2119u;      // 3.0s, CT=2, r=3, er=8, Omen=1
    public const uint AidPradamanteCast = 2159u;     // 3.0s, CT=2, r=100, er=6, Omen=1

    // Voidzone DataId preserved from BMR CFC 76 stub.
    public const uint VoidzoneDataId = 2930u;

    // Verified from planmap.lgb LVD_maprange_01:
    //   West platform  (4635051): center (-55.29, 0.29), hw=24.15, hl=29.05 -> X[-79.44, -31.14]
    //   East platform  (4635052): center (126.71, 0.29), hw=24.15, hl=29.05 -> X[102.56, 150.86]
    // Combined bounding rectangle covers both platforms and the entire connecting bridge without Unbounded().
    private static readonly ArenaBoundsSpec BaseBounds = ArenaBoundsSpec.Rect(new Vector2(35.7f, 0.3f), 115f, 29f);

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public T16gilgameshEncounterScript()
        : base(BaseBounds)
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        b.BaseArena(BaseBounds);
        b.Oid(OidGilgamesh, 10, isBoss: true);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Explicit SimpleAoeComponent fixes legacy b.SimpleAoe default 4.0s durations, origins, and radii (Lumina verified).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidBombExplosion,
            HazardShape.Circle,
            8f,
            0f,
            0f,
            AoeOriginSource.SourceActor,
            isChargeRect: false,
            defaultDurationSec: 3.0f));
        // Kneel and Apologize (2117u): Lumina castSec = 17.0s (legacy default 4.0s truncated 13.0s early).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidKneelAndApologize,
            HazardShape.Circle,
            8f,
            0f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 17.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidPradamanteCast,
            HazardShape.Circle,
            6f,
            0f,
            0f,
            AoeOriginSource.CastLocation,
            isChargeRect: false,
            defaultDurationSec: 3.0f));
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidBitterEndCast,
            HazardShape.Cone,
            10f,
            0.785f,
            0f,
            AoeOriginSource.SourceActor,
            isChargeRect: false,
            defaultDurationSec: 3.0f));
        // Whirlwind (2109u): Lumina ER=6 (was 8f), CT=5 SourceActor, castSec=3.0s (was 4.0s).
        ActivatePersistentComponent(new SimpleAoeComponent(
            this,
            AidWhirlwindCast,
            HazardShape.Circle,
            6f,
            0f,
            0f,
            AoeOriginSource.SourceActor,
            isChargeRect: false,
            defaultDurationSec: 3.0f));

        ActivatePersistentComponent(new VoidzoneComponent(this, 6f, entityDataId: VoidzoneDataId, dropActionId: 0u));
        // Scope Bitter End (2110u) cleave to OidGilgamesh so adds/Enkidu do not emit fake 10y cones.
        ActivatePersistentComponent(new CleaveComponent(
            this,
            AidBitterEndCleave,
            HazardShape.Cone,
            10f,
            0.785f,
            activeOnlyDuringCast: false,
            enemyOids: [OidGilgamesh],
            originAtTarget: false));
        ActivatePersistentComponent(new GilgameshOwnershipComponent(this));
    }

    /// <summary>
    /// Owns verified instant Gilgamesh (T366) actions from CN Lumina block 2108..2118.
    /// </summary>
    private sealed class GilgameshOwnershipComponent : EncounterComponent
    {
        private static readonly uint[] OwnedActionIds =
        [
            2108u, 2112u, 2113u, 2114u, 2115u, 2116u, 2118u
        ];

        public GilgameshOwnershipComponent(EncounterModule module)
            : base(module)
        {
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            for (var i = 0; i < OwnedActionIds.Length; i++)
                sink.RegisterOwnedActionId(OwnedActionIds[i]);
        }
    }
}
