using System.Reflection;
using Dalamud.Plugin.Services;

namespace AEAssist4.Simulator.Mocks;

// 模拟签名扫描服务：离线模拟器与无头测试默认无匹配结果，确保宿主注入链路可用且安全降级。
public sealed class MockSigScanner
{
    public MockSigScanner()
    {
        Service = DispatchProxy.Create<ISigScanner, SigScannerProxy>();
    }

    public ISigScanner Service { get; }

    // DispatchProxy 代理类：所有扫描方法安全返回空数组或未找到。
    public class SigScannerProxy : DispatchProxy
    {
        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            if (targetMethod is null)
                return null;

            var ret = targetMethod.ReturnType;
            if (ret == typeof(nint[]))
                return Array.Empty<nint>();
            if (ret == typeof(bool))
            {
                if (args is { Length: >= 2 } && targetMethod.GetParameters()[1].IsOut)
                    args[1] = nint.Zero;
                return false;
            }
            if (ret == typeof(nint))
                return nint.Zero;
            if (ret == typeof(int))
                return 0;
            if (ret == typeof(void))
                return null;
            return ret.IsValueType ? Activator.CreateInstance(ret) : null;
        }
    }
}
