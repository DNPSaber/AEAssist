using System.Numerics;
using AEAssist4.Framework.Di;
using AEAssist4.Framework.Diagnostics;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Control;
using FFXIVClientStructs.FFXIV.Client.Graphics.Kernel;

namespace AEAssist4.Framework.MemApi;

// 框架线程按需读取当前相机，不保留跨帧的原生指针。
[Service(typeof(IMemApiWorldProjection))]
internal sealed unsafe class MemApiWorldProjection(IObjectTable objects, IFramework framework) : IMemApiWorldProjection
{
    private long _cachedFrameTicks;
    private WorldProjection _cachedProjection;

    public bool TryGetProjection(out WorldProjection projection)
    {
        var frameTicks = framework.LastUpdateUTC.Ticks;
        if (frameTicks != 0 && frameTicks == _cachedFrameTicks)
        {
            projection = _cachedProjection;
            return true;
        }

        projection = default;
        try
        {
            if (!framework.IsInFrameworkUpdateThread || objects.LocalPlayer is not { Address: not 0 }
                || Control.StaticAddressPointers.pInstance == null
                || Device.StaticAddressPointers.ppInstance == null
                || CameraManager.MemberFunctionPointers.GetActiveCamera == null)
                return false;

            var cameras = CameraManager.Instance();
            var camera = cameras != null ? cameras->GetActiveCamera() : null;
            var device = Device.Instance();
            if (camera == null || camera->SceneCamera.RenderCamera == null || device == null
                || device->Width == 0 || device->Height == 0)
                return false;

            // Scene.Camera.WorldToScreen 使用行向量，顺序为视图矩阵乘投影矩阵。
            var viewProjection = (Matrix4x4)camera->SceneCamera.ViewMatrix
                * (Matrix4x4)camera->SceneCamera.RenderCamera->ProjectionMatrix;
            projection = new WorldProjection(viewProjection, new Vector2(device->Width, device->Height));
            if (frameTicks != 0)
            {
                _cachedFrameTicks = frameTicks;
                _cachedProjection = projection;
            }
            return true;
        }
        catch (InvalidOperationException boundaryError)
        {
            BoundaryDiagnostics.Record(boundaryError);
            // 原生地址不可用时跳过绘制，避免中断战斗调度。
            return false;
        }
    }
}
