using System.Numerics;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Mechanics;

namespace AEAssist4.DutyScripts.Quest;

/// <summary>
/// Generated from BossModReborn CFC 1045 for duty 'quest' (Territory 1298).
/// </summary>
public sealed class QuestEncounterScript : EncounterModule, IEncounterScript
{
    public const string Key = "quest";
    public const uint MapTerritoryId = 1298u;

    public string DutyKey => Key;
    public uint TerritoryId => MapTerritoryId;

    public QuestEncounterScript()
        : base(ArenaBoundsSpec.Circle(new Vector2(0f, 0f), 45f))
    {
        RegisterComponents();
    }

    public void ApplyStrategy(DutyStrategySelection? selection) => ApplyStrategySelection(selection);
    public new void ResetRun() => base.ResetRun();
    protected override void OnInitializeComponents() => RegisterComponents();

    private void RegisterComponents()
    {
        // Source: Dawntrail/Quest/TheIcingOnTheCake.cs
        // Arena is a fixed radius-45 circle centered at (0, 0).
        // Note: BMR marks mammets PriorityForbidden; IMechanicSink does not yet expose a forbidden-target priority kind.
        ActivatePersistentComponent(new DecorateCakeComponent(this));
        ActivatePersistentComponent(new SimpleAoeComponent(this, 44036u, HazardShape.Cone, 15f, MathF.PI * 0.25f, 0f, AoeOriginSource.SourceActor, isChargeRect: false));
    }

    private sealed class DecorateCakeComponent : EncounterComponent
    {
        private const uint OidCakeStand = 0x1EBE61u;
        private const uint OidWhippedCreamFrosting = 0x1EBE4Du;
        private const uint SidTransporting = 404u;
        private const byte MinIngredientIndex = 0x56;
        private const byte MaxIngredientIndex = 0x6A;
        private const int MaxIngredients = 21;

        private readonly uint[] _activeIngredientOids = new uint[MaxIngredients];
        private int _count;

        public DecorateCakeComponent(EncounterModule module) : base(module) { }

        public override void Reset()
        {
            Array.Clear(_activeIngredientOids, 0, _count);
            _count = 0;
        }

        public override void OnMapEffect(in MapEffectEvent mapEffect)
        {
            if (mapEffect.Index is < MinIngredientIndex or > MaxIngredientIndex)
                return;

            var oid = unchecked(OidWhippedCreamFrosting + (uint)(mapEffect.Index - 0x57));
            if (mapEffect.State == 0x00020001u)
            {
                for (var i = _count - 1; i >= 0; i--)
                {
                    if (_activeIngredientOids[i] != oid)
                        continue;
                    var remaining = _count - i - 1;
                    if (remaining > 0)
                        Array.Copy(_activeIngredientOids, i + 1, _activeIngredientOids, i, remaining);
                    _activeIngredientOids[--_count] = 0u;
                }
            }
            else if (mapEffect.State == 0x00080004u)
            {
                for (var i = 0; i < _count; i++)
                {
                    if (_activeIngredientOids[i] == oid)
                        return;
                }
                if (_count < MaxIngredients)
                    _activeIngredientOids[_count++] = oid;
            }
        }

        public override void Emit(in EncounterWorldView world, IMechanicSink sink)
        {
            if (!world.HasStatus(world.Player.EntityId, SidTransporting))
            {
                if (_count == 0)
                    return;

                var bestIndex = -1;
                var bestDistSq = float.MaxValue;
                for (var i = 0; i < world.Actors.Length; i++)
                {
                    ref readonly var actor = ref world.Actors[i];
                    if (!IsActiveIngredient(actor.DataId))
                        continue;

                    var dSq = Vector2.DistanceSquared(world.Player.PosXZ, actor.PosXZ);
                    if (dSq < bestDistSq)
                    {
                        bestDistSq = dSq;
                        bestIndex = i;
                    }
                }

                if (bestIndex >= 0)
                {
                    ref readonly var target = ref world.Actors[bestIndex];
                    EmitInteractTarget(sink, in target, world.NowSec, 1u);
                }
                return;
            }

            for (var i = 0; i < world.Actors.Length; i++)
            {
                ref readonly var actor = ref world.Actors[i];
                if (actor.DataId == OidCakeStand && actor.IsTargetable)
                {
                    EmitInteractTarget(sink, in actor, world.NowSec, 2u);
                    return;
                }
            }
        }

        private bool IsActiveIngredient(uint dataId)
        {
            for (var i = 0; i < _count; i++)
            {
                if (_activeIngredientOids[i] == dataId)
                    return true;
            }
            return false;
        }

        private static void EmitInteractTarget(IMechanicSink sink, in EncounterActor target, float nowSec, uint id)
        {
            sink.SubmitAffordance(new AffordanceSpec
            {
                Id = id,
                TriggerKind = AffordanceTriggerKind.InteractActor,
                TargetEntityId = target.EntityId,
                TargetDataId = target.DataId,
                TriggerXZ = target.PosXZ,
                TriggerRadiusYalms = MathF.Max(2.5f, target.HitboxRadius + 2f),
                ValidFromSec = nowSec,
                ValidUntilSec = nowSec + 1.5f
            });
            sink.SubmitGoal(new GoalHintSpec
            {
                Kind = GoalHintKind.PointAnchor,
                TargetXZ = target.PosXZ,
                RadiusYalms = MathF.Max(2f, target.HitboxRadius + 1f),
                Weight = 6f,
                StartSec = nowSec,
                EndSec = nowSec + 1.5f,
                DeadbandYalms = 0.8f,
                IsMandatory = false
            });
        }
    }
}
