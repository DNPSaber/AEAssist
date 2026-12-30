using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.O3nhalicarnassus;

/// <summary>
/// Verified encounter script for Deltascape V3.0 Normal ('o3nhalicarnassus', T693 / CFC 254).
/// Built from local Lumina geometry, planmap.lgb, and 3 independent FFLogs v2 normal kill logs (diff=100).
/// Fixes buggy 9327u (cast shell) -> 9328u (Sword Dance cone), adds HM 100/101 (Spellblade Holy),
/// Mindjack forced march (9319-9322u / Status 1257), explicit Lumina durations, Great Dragon add priority,
/// and verified shell ownership. Strictly isolated from O3S savage-only IDs.
/// </summary>
public sealed class O3nhalicarnassusEncounterScript : EcsEncounterModule
{
    public const string Key = "o3nhalicarnassus";
    public const uint MapTerritoryId = 693u;

    // Verified O3N OIDs (3/3 FFLogs pulls: Vg7h6ACknPdrRTm3#3, kAz1jTZF4gd28Vc9#7, FpRzaGK6Nn4JPdZk#6).
    public const uint OidBoss = 0x1E14u;          // 7700 Halicarnassus
    public const uint OidSoulReaper = 0x1E15u;    // 7701 Soul Reaper (untargetable Cross Reaper caster)
    public const uint OidGreatDragon = 0x1E16u;   // 7702 Great Dragon (targetable add)
    public const uint OidAetherialTear = 0x1E17u; // 7703 Aetherial Tear

    // Verified O3N core AoE actions with exact Lumina durations and geometry.
    public const uint AidSpellbladeFire = 9312u;  // 3.0s, Donut 15/4, Omen 143
    public const uint AidSpellbladeIce = 9313u;   // 3.0s, Circle 9 (ER=6 + hitbox 3), Omen 1
    public const uint AidSpellbladeBolt = 9314u;  // 2.5s, Rect 60x3, Omen 2
    public const uint AidHolyEdge = 9315u;        // 0.0s, Spread resolve ER=6 (HM 101, 30/30 across 3 pulls)
    public const uint AidHolyBlur = 9316u;        // 0.0s, Stack resolve ER=6 (HM 100, 3/3 across 3 pulls)
    public const uint AidRibbit = 9318u;          // 4.0s, Cone 19.5x1.309, Omen 0
    public const uint AidMindjackFwd = 9319u;     // 4.0s, Forced march forward (Status 1257)
    public const uint AidMindjackBack = 9320u;    // 4.0s, Forced march backward (Status 1257)
    public const uint AidMindjackLeft = 9321u;    // 4.0s, Forced march left (Status 1257)
    public const uint AidMindjackRight = 9322u;   // 4.0s, Forced march right (Status 1257)
    public const uint AidCrossReaper = 9323u;     // 8.5s, Circle 10 (ER=8 + hitbox 2), Omen 1
    public const uint AidTheGame = 9325u;         // 5.0s, Raidwide/phase check (ER=80)
    public const uint AidQueensWaltzShell = 9327u; // 3.0s, CT=1 cast shell paired with 9328u (was wrongly mapped as Cone!)
    public const uint AidSwordDance = 9328u;      // 3.0s, Cone 34x0.175, Omen 146 (24/24 across 3 pulls)

    // Verified Headmarkers & Status (3/3 FFLogs pulls).
    public const uint IconHolyBlurStack = 100u;   // 0x0064 -> 9316u (8.1s marker-to-hit)
    public const uint IconHolyEdgeSpread = 101u;  // 0x0065 -> 9315u (8.1s marker-to-hit)
    public const uint StatusForcedMarch = 1257u;  // Mindjack forced movement

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public O3nhalicarnassusEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Verified chessboard arena centered at (0,0), 40x40 (hw=20, hl=20):
        // planmap.lgb LVD_maprange_01 (0,0) hw=20 hl=20; FFLogs 3/3 pulls center near (0,0) with hw=16.16..17.27, hl=15.28..18.25.
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(0f, 0f), 20f, 20f));
        b.Oid(OidBoss, 10, isBoss: true);
        b.Oid(OidSoulReaper, 4, isBoss: false);
        b.Oid(OidAetherialTear, 3, isBoss: false);

        // Explicit Lumina durations; fixed 9327u (shell) -> 9328u (real Sword Dance cone, Omen 146).
        b.SimpleAoe(AidSwordDance, HazardShape.Cone, 34f, 0.175f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidCrossReaper, HazardShape.Circle, 10f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 8.5f);
        b.SimpleAoe(AidSpellbladeFire, HazardShape.Donut, 15f, 4f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidSpellbladeIce, HazardShape.Circle, 9f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 3.0f);
        b.SimpleAoe(AidSpellbladeBolt, HazardShape.Rect, 60f, 3f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 2.5f);
        b.SimpleAoe(AidRibbit, HazardShape.Cone, 19.5f, 1.309f, 0f, AoeOriginSource.CastLocation, isCharge: false, defaultDurationSec: 4.0f);

        // Raidwide hint for The Game (9325u, 5.0s, ER=80).
        b.CombatHint(CombatHintKind.Raidwide, actionId: AidTheGame, statusId: 0u, severity: 3, hintCode: "raidwide");
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        // Spellblade Holy stack (HM 100 -> 9316u) & spread (HM 101 -> 9315u); 8.1s observed marker-to-hit.
        ActivatePersistentComponent(new StackWithIconComponent(this, IconHolyBlurStack, AidHolyBlur, 6f, durationSec: 8.5f));
        ActivatePersistentComponent(new SpreadFromIconComponent(this, IconHolyEdgeSpread, 6f, durationSec: 8.5f, clearActionId: AidHolyEdge));

        // Great Dragon add focus priority.
        ActivatePersistentComponent(new AddsPriorityComponent(this, [OidGreatDragon], priority: 10));

        // Mindjack forced march (casts 9319-9322u set direction; Status 1257 triggers movement).
        ActivatePersistentComponent(new MindjackForcedMarchComponent(this));

        // Verified non-hazard CT=1 shells and instant helper resolves (incl. fixed 9327u shell).
        ActivatePersistentComponent(new HalicarnassusOwnershipComponent(this));
    }

    /// <summary>
    /// Tracks O3N Mindjack casts (9319-9322u) paired with single StatusId 1257 (Forced March).
    /// Direction offset is determined from the cast action ID (or Status ExtraParam fallback 1-4).
    /// </summary>
    private sealed class MindjackForcedMarchComponent : EncounterComponent
    {
        private const float DefaultMarchDistanceYalms = 12f;
        private const float PendingWindowGraceSec = 10f;

        private bool _hasPendingDirection;
        private float _pendingDirOffsetRad;
        private float _pendingExpirySec;

        private bool _marchActive;
        private float _marchDirOffsetRad;
        private float _marchStartSec;
        private float _marchEndSec;

        public MindjackForcedMarchComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void Reset()
        {
            _hasPendingDirection = false;
            _pendingDirOffsetRad = 0f;
            _pendingExpirySec = 0f;
            _marchActive = false;
            _marchDirOffsetRad = 0f;
            _marchStartSec = 0f;
            _marchEndSec = 0f;
        }

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            sink.RegisterOwnedActionId(AidMindjackFwd);
            sink.RegisterOwnedActionId(AidMindjackBack);
            sink.RegisterOwnedActionId(AidMindjackLeft);
            sink.RegisterOwnedActionId(AidMindjackRight);
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (!TryGetDirectionOffset(cast.ActionId, out var offset))
                return;
            _hasPendingDirection = true;
            _pendingDirOffsetRad = offset;
            _pendingExpirySec = (cast.EndSec > nowSec ? cast.EndSec : nowSec + 4.0f) + PendingWindowGraceSec;
        }

        public override void OnStatusGain(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (!actor.IsLocalPlayer || status.StatusId != StatusForcedMarch)
                return;

            var dirOffset = _hasPendingDirection
                ? _pendingDirOffsetRad
                : status.ExtraParam switch
                {
                    1 => 0f,
                    2 => MathF.PI,
                    3 => MathF.PI * 0.5f,
                    4 => -MathF.PI * 0.5f,
                    _ => 0f
                };

            _marchActive = true;
            _marchDirOffsetRad = dirOffset;
            _marchStartSec = nowSec;
            _marchEndSec = nowSec + (status.RemainingSec > 0.1f ? status.RemainingSec : 4.0f);
        }

        public override void OnStatusLose(in EncounterActor actor, in ActorStatusEvent status, float nowSec)
        {
            if (actor.IsLocalPlayer && status.StatusId == StatusForcedMarch)
            {
                _marchActive = false;
                _hasPendingDirection = false;
            }
        }

        public override void OnActorDeath(in EncounterActor actor, float nowSec)
        {
            if (actor.IsLocalPlayer)
                Reset();
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_hasPendingDirection && world.NowSec > _pendingExpirySec)
                _hasPendingDirection = false;
            if (_marchActive && world.NowSec > _marchEndSec + 0.25f)
                _marchActive = false;
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!_marchActive)
                return;

            sink.SubmitKinematicsOverride(new KinematicsSpec
            {
                Kind = KinematicsKind.ForcedMarch,
                OriginXZ = world.Player.PosXZ,
                DirectionRad = MechanicsMath.NormalizeSignedAngle(world.Player.FacingRad + _marchDirOffsetRad),
                DistanceYalms = DefaultMarchDistanceYalms,
                StartSec = _marchStartSec,
                EndSec = _marchEndSec,
                StopAtWall = false,
                StopAfterWall = false,
                TargetPartyMask = world.PlayerSlot >= 0 ? PartyBitMask.FromSlot(world.PlayerSlot) : PartyBitMask.All8
            });
        }

        private static bool TryGetDirectionOffset(uint actionId, out float offsetRad)
        {
            switch (actionId)
            {
                case AidMindjackFwd: offsetRad = 0f; return true;
                case AidMindjackBack: offsetRad = MathF.PI; return true;
                case AidMindjackLeft: offsetRad = MathF.PI * 0.5f; return true;
                case AidMindjackRight: offsetRad = -MathF.PI * 0.5f; return true;
                default: offsetRad = 0f; return false;
            }
        }
    }

    /// <summary>
    /// Explicitly owns verified O3N CT=1 cast shells and instant phase/helper resolves
    /// (incl. 9327u shell, 8943-8972u, 9329-9334u) across 3/3 FFLogs normal kills.
    /// </summary>
    private sealed class HalicarnassusOwnershipComponent : EncounterComponent
    {
        public HalicarnassusOwnershipComponent(EncounterModule module) : base(module) { }

        public override ComponentLifetime Lifetime => ComponentLifetime.ModulePersistent;

        public override void RegisterOwnedIds(IMechanicSink sink)
        {
            // Verified CT=1 cast/phase shells across 3/3 O3N pulls.
            sink.RegisterOwnedActionId(8943u);            // Spellblade Holy boss shell (3.0s -> HM 100/101 + 9315/9316u)
            sink.RegisterOwnedActionId(8955u);            // Place Token (Great Dragon) shell (3.0s)
            sink.RegisterOwnedActionId(8956u);            // Place Dark Token (Soul Reaper) shell (3.0s)
            sink.RegisterOwnedActionId(8960u);            // The Playing Field shell (3.0s)
            sink.RegisterOwnedActionId(8964u);            // Panel Swap shell (3.0s)
            sink.RegisterOwnedActionId(8965u);            // Instant phase helper
            sink.RegisterOwnedActionId(8972u);            // Instant arena tile helper (0/132)
            sink.RegisterOwnedActionId(AidQueensWaltzShell); // 9327u Queen's Waltz shell (3.0s -> 9328u)
            sink.RegisterOwnedActionId(9329u);            // Queen's Waltz (Earth) shell (5.0s -> 9330/9331u)
            sink.RegisterOwnedActionId(9330u);            // Earth Dance instant resolve (ER=80)
            sink.RegisterOwnedActionId(9331u);            // Uplift instant resolve (ER=80)
            sink.RegisterOwnedActionId(9332u);            // Dimensional Tear shell (3.0s)
            sink.RegisterOwnedActionId(9333u);            // Draw-in instant resolve (Aetherial Tear, pending combat-log-v1)
            sink.RegisterOwnedActionId(9334u);            // Frost Breath instant cone (Great Dragon, pending combat-log-v1)
        }
    }
}
