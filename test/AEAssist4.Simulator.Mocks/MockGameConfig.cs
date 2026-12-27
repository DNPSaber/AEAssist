using System.Reflection;
using Dalamud.Game.Config;
using Dalamud.Plugin.Services;

namespace AEAssist4.Simulator.Mocks;

// 模拟活动控制配置中移动模式的读取，未设置时按读取失败处理。
public sealed class MockGameConfig
{
    public MockGameConfig()
    {
        Service = DispatchProxy.Create<IGameConfig, MoveModeProxy>();
        ((MoveModeProxy)Service).Config = this;
    }

    public IGameConfig Service { get; }
    public uint? MoveMode { get; set; }

    // DispatchProxy 需要可以派生并公开构造的类型。其余配置 API 未模拟。
    public class MoveModeProxy : DispatchProxy
    {
        private static readonly MethodInfo TryGetUiControlUInt = typeof(IGameConfig).GetMethod(
            nameof(IGameConfig.TryGet), [typeof(UiControlOption), typeof(uint).MakeByRefType()])!;

        internal MockGameConfig Config { get; set; } = null!;

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod == TryGetUiControlUInt && args is [UiControlOption.MoveMode, _])
            {
                args[1] = Config.MoveMode.GetValueOrDefault();
                return Config.MoveMode.HasValue;
            }

            throw new NotSupportedException();
        }
    }
}
