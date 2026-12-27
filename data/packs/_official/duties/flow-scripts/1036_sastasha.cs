using System;
using System.Numerics;
using AEAssist4.DutyFlow;

namespace AEAssist4.DutyFlow.Scripts;

/// <summary>Sastasha (1036) flow script: reads the bloody memo before boss 1, activates the matching coral, and triggers the hidden switch.</summary>
public sealed class SastashaCoralScript : IDutyFlowScript
{
    private const uint BloodyMemoBlue = 2000212u;
    private const uint BloodyMemoRed = 2001548u;
    private const uint BloodyMemoGreen = 2001549u;

    private const uint CoralBlue = 2000213u;
    private const uint CoralRed = 2000214u;
    private const uint CoralGreen = 2000215u;
    private const uint InconspicuousSwitch = 2000216u;

    private static readonly Vector3 CoralBluePos = new(75.87f, 35.101f, -32.537f);
    private static readonly Vector3 CoralRedPos = new(88.769f, 31.136f, -40.87f);
    private static readonly Vector3 CoralGreenPos = new(64.988f, 33.673f, -56.691f);
    private static readonly Vector3 SwitchPos = new(62.908f, 33.97f, -31.172f);

    private uint _coralDataId;
    private Vector3 _coralPos;
    private bool _coralDone;
    private bool _switchDone;

    /// <inheritdoc />
    public string ScriptKey => "1036_sastasha";

    /// <inheritdoc />
    public void Reset()
    {
        _coralDataId = 0u;
        _coralPos = Vector3.Zero;
        _coralDone = false;
        _switchDone = false;
    }

    /// <inheritdoc />
    public DutyFlowScriptResult TickStep(in DutyFlowScriptContext ctx)
    {
        switch (ctx.StepKey)
        {
            case "read_memo":
            {
                if (_coralDataId != 0u)
                    return DutyFlowScriptResult.Complete();

                var actors = ctx.Flow.NearbyActors.Span;
                for (var i = 0; i < actors.Length; i++)
                {
                    var actor = actors[i];
                    if (!actor.IsInteractable)
                        continue;

                    switch (actor.DataId)
                    {
                        case BloodyMemoBlue:
                            _coralDataId = CoralBlue;
                            _coralPos = CoralBluePos;
                            return DutyFlowScriptResult.Complete();

                        case BloodyMemoRed:
                            _coralDataId = CoralRed;
                            _coralPos = CoralRedPos;
                            return DutyFlowScriptResult.Complete();

                        case BloodyMemoGreen:
                            _coralDataId = CoralGreen;
                            _coralPos = CoralGreenPos;
                            return DutyFlowScriptResult.Complete();
                    }
                }

                if (ctx.ElapsedSec >= 3.5f)
                    return DutyFlowScriptResult.Complete();

                return DutyFlowScriptResult.Wait(allowCombat: false);
            }

            case "coral_and_switch":
            {
                if (_coralDataId != 0u && !_coralDone)
                {
                    if (ctx.LastCompletedInteractDataId == _coralDataId)
                    {
                        _coralDone = true;
                    }
                    else
                    {
                        return DutyFlowScriptResult.Interact(
                            _coralDataId,
                            DutyInteractableKind.Generic,
                            requiresYesNo: true,
                            searchRadiusYalms: 30f,
                            maxInteractDistanceYalms: 3.5f,
                            fallbackPosition: _coralPos);
                    }
                }

                if (!_switchDone)
                {
                    if (ctx.LastCompletedInteractDataId == InconspicuousSwitch)
                    {
                        _switchDone = true;
                        return DutyFlowScriptResult.Complete();
                    }

                    return DutyFlowScriptResult.Interact(
                        InconspicuousSwitch,
                        DutyInteractableKind.Lever,
                        requiresYesNo: false,
                        searchRadiusYalms: 30f,
                        maxInteractDistanceYalms: 3.5f,
                        fallbackPosition: SwitchPos);
                }

                return DutyFlowScriptResult.Complete();
            }

            default:
                return DutyFlowScriptResult.Fail($"Unknown Sastasha step '{ctx.StepKey}'.");
        }
    }
}
