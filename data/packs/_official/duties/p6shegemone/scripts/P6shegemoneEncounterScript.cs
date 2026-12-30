using System;
using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.P6shegemone;

/// <summary>
/// Generated ECS encounter script from BossModReborn CFC 881 for duty 'p6shegemone' (Territory 1084).
/// </summary>
public sealed class P6shegemoneEncounterScript : EcsEncounterModule
{
    public const string Key = "p6shegemone";
    public const uint MapTerritoryId = 1084u;

    public override string DutyKey => Key;
    public override uint TerritoryId => MapTerritoryId;

    public P6shegemoneEncounterScript()
        : base(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f))
    {
        RegisterComponents();
    }

    protected override void BuildBlueprint(DutyEcsBuilder b)
    {
        // Source: Endwalker/Savage/P6SHegemone/P6S.cs
        b.BaseArena(ArenaBoundsSpec.Rect(new Vector2(100f, 100f), 20f, 20f));
        b.Oid(0x3A37u, 10, isBoss: true);
        b.SimpleAoe(30860u, HazardShape.Circle, 5f, 0f, 0f, AoeOriginSource.CastLocation, isCharge: false);
    }

    protected override void OnInitializeComponents()
    {
        base.OnInitializeComponents();
        RegisterComponents();
    }

    private void RegisterComponents()
    {
        var lpStack = new StackWithCastComponent(this, 30866u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, minSize: 4, maxSize: 4, groupingMode: PartyGroupingMode.LightParty);
        var pairOrLpStack = new StackWithCastComponent(this, 30847u, 6f, isDonutStack: false, donutInnerRadiusYalms: 0f, minSize: 2, maxSize: 4, groupingMode: PartyGroupingMode.Auto);
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30862u, 6f));
        ActivatePersistentComponent(lpStack);
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30864u, 10f));
        ActivatePersistentComponent(pairOrLpStack);
        ActivatePersistentComponent(new SpreadFromCastComponent(this, 30848u, 10f));
        ActivatePersistentComponent(new SpreadStackExclusionComponent(this, lpStack, pairOrLpStack));
    }

    private sealed class SpreadStackExclusionComponent : EncounterComponent
    {
        private readonly StackWithCastComponent _stackA;
        private readonly StackWithCastComponent _stackB;
        private readonly ulong[] _pendingSpreadIds = new ulong[8];
        private int _pendingSpreadCount;
        private PartyBitMask _spreadMask;
        private float _endSec;

        public SpreadStackExclusionComponent(EncounterModule module, StackWithCastComponent stackA, StackWithCastComponent stackB)
            : base(module)
        {
            _stackA = stackA;
            _stackB = stackB;
        }

        public override void Reset()
        {
            _pendingSpreadCount = 0;
            _spreadMask = PartyBitMask.Empty;
            _endSec = 0f;
            _stackA.ClearDynamicForbiddenPlayers();
            _stackB.ClearDynamicForbiddenPlayers();
        }

        public override void OnCastStarted(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is not (30862u or 30864u or 30848u))
                return;
            var targetId = cast.TargetEntityId != 0UL ? cast.TargetEntityId : caster.CastTargetId;
            if (targetId != 0UL && _pendingSpreadCount < _pendingSpreadIds.Length)
                _pendingSpreadIds[_pendingSpreadCount++] = targetId;
            var end = cast.EndSec > nowSec ? cast.EndSec : nowSec + 5.5f;
            if (end > _endSec) _endSec = end;
        }

        public override void OnCastFinished(in EncounterActor caster, in ActorCastInfo cast, float nowSec)
        {
            if (cast.ActionId is 30862u or 30864u or 30848u)
            {
                _spreadMask = PartyBitMask.Empty;
                _pendingSpreadCount = 0;
                _stackA.ClearDynamicForbiddenPlayers();
                _stackB.ClearDynamicForbiddenPlayers();
            }
        }

        public override void Update(in EncounterWorldView world)
        {
            if (_endSec > 0f && world.NowSec > _endSec + 0.3f)
            {
                _spreadMask = PartyBitMask.Empty;
                _pendingSpreadCount = 0;
                _endSec = 0f;
                _stackA.ClearDynamicForbiddenPlayers();
                _stackB.ClearDynamicForbiddenPlayers();
                return;
            }
            for (var i = _pendingSpreadCount - 1; i >= 0; i--)
            {
                if (world.TryFindPartySlot(_pendingSpreadIds[i], out var slot) && (uint)slot < 8u)
                {
                    _spreadMask = _spreadMask.With(slot);
                    _pendingSpreadIds[i] = _pendingSpreadIds[--_pendingSpreadCount];
                }
            }
            if (_spreadMask.Bits != 0UL)
            {
                _stackA.SetForbiddenPlayers(_spreadMask);
                _stackB.SetForbiddenPlayers(_spreadMask);
            }
        }
    }
}
