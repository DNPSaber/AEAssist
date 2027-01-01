using System.Numerics;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using AEAssist4.Framework.Log;
using Dalamud.Game.ClientState.Objects.Enums;
using Dalamud.Game.ClientState.Objects.Types;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;
using NativeGameObject = FFXIVClientStructs.FFXIV.Client.Game.Object.GameObject;
using ObjectHighlightColor = FFXIVClientStructs.FFXIV.Client.Game.Object.ObjectHighlightColor;

namespace AEAssist4.Framework.MemApi;

// 只在客户端的活动对象上调用游戏原生描边；记录地址用于比对，从不解引用上一帧的地址。
[Service(typeof(IMemApiTargetOutline))]
internal sealed unsafe class MemApiTargetOutline(IObjectTable objects, IFramework framework) : IMemApiTargetOutline, IDisposable
{
    private const ObjectHighlightColor Color = ObjectHighlightColor.Yellow;
    private ((ulong ObjectId, uint DataId) Target, nint Address, nint DrawAddress)? _applied;

    public Vector2? MarkerPosition { get; private set; }

    public void Update((ulong ObjectId, uint DataId)? target)
    {
        MarkerPosition = null;
        if (_applied is { } previous && previous.Target != target)
            Clear();

        if (target is not { } identity || Find(identity) is not { IsDead: false, IsTargetable: true, CurrentHp: > 0 } actor)
        {
            Clear();
            return;
        }

        var native = (NativeGameObject*)actor.Address;
        var draw = native->DrawObject;
        if (draw == null || !draw->IsVisible)
            return;

        MarkerPosition = ProjectMarker(actor.Position, native->Height);

        var model = (identity, actor.Address, (nint)draw);
        // 原生或其他插件已在用该描边槽时保持现有颜色，清理也只撤回自己写入的颜色。
        if (draw->OutlineColor == ObjectHighlightColor.None)
        {
            native->Highlight(Color, includeMount: false);
            if (draw->OutlineColor == Color)
                _applied = model;
        }
        else if (_applied != model || draw->OutlineColor != Color)
            _applied = null;
    }

    private static Vector2? ProjectMarker(Vector3 position, float height)
    {
        // 用模型高度放在目标上方；坐标、相机和视口都从这一帧取得。
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z)
            || !float.IsFinite(height)
            || Control.StaticAddressPointers.pInstance == null
            || Device.StaticAddressPointers.ppInstance == null
            || CameraManager.MemberFunctionPointers.GetActiveCamera == null)
            return null;

        try
        {
            var cameras = CameraManager.Instance();
            var camera = cameras != null ? cameras->GetActiveCamera() : null;
            if (camera == null || camera->SceneCamera.RenderCamera == null || Device.Instance() == null)
                return null;

            position.Y += Math.Max(height, 0.5f) + 0.25f;
            return camera->SceneCamera.WorldToScreen(position, out var screen)
                ? new Vector2(screen.X, screen.Y) : null;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            return null;
        }
    }

    private void Clear()
    {
        if (_applied is not { } previous)
            return;
        _applied = null;
        if (Find(previous.Target) is not { } actor || actor.Address != previous.Address)
            return;

        var native = (NativeGameObject*)actor.Address;
        var draw = native->DrawObject;
        if (draw != null && (nint)draw == previous.DrawAddress && draw->OutlineColor == Color)
            native->Highlight(ObjectHighlightColor.None, includeMount: false);
    }

    private IBattleChara? Find((ulong ObjectId, uint DataId) target) =>
        target.ObjectId is > 0 and <= uint.MaxValue
        && objects.SearchByEntityId((uint)target.ObjectId) is IBattleChara { ObjectKind: ObjectKind.BattleNpc } actor
        && actor.EntityId == target.ObjectId && actor.BaseId == target.DataId && actor.Address != 0 && actor.IsValid()
            ? actor : null;

    public void Dispose()
    {
        MarkerPosition = null;
        if (_applied is null)
            return;
        if (framework.IsInFrameworkUpdateThread)
            Clear();
        else
            _ = framework.RunOnFrameworkThread(() =>
            {
                try
                {
                    Clear();
                }
                catch (Exception ex)
                {
                    CoreLogger.Debug($"Target outline cleanup failed on framework thread: {ex.Message}");
                }
            });
    }
}
