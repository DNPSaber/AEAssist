using AEAssist4.Framework.MemApi;
using AEAssist4.Simulator.Mocks;
using Dalamud.Plugin;
using Dalamud.Plugin.Ipc;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Hosting;

/// <summary>验证真实副本控制网关只临时管理自己启用的 DR 模块。</summary>
public sealed class DailyRoutinesCutsceneTests
{
    private bool _installed = true;
    private bool? _enabled = false;
    private bool _throwOnQuery;
    private bool _acceptLoad = true;
    private int _unloadFailures;
    private int _scans;
    private int _queries;
    private readonly List<object?[]> _changes = [];

    [Fact]
    public void OnlyOwnedModuleIsRestoredOnceWithoutChangingConfiguration()
    {
        using var control = CreateControl();
        control.SetAutoCutsceneSkipModuleLease(true);
        control.SetAutoCutsceneSkipModuleLease(true);
        Assert.Equal(1, _scans);
        Assert.Equal(1, _queries);
        Assert.Equal(new object?[] { "m_166f835b", false }, Assert.Single(_changes));
        control.SetAutoCutsceneSkipModuleLease(false);
        control.SetAutoCutsceneSkipModuleLease(false);
        Assert.Equal(new object?[] { "m_166f835b", false, false }, _changes[1]);
        control.SetAutoCutsceneSkipModuleLease(true);
        control.Dispose();
        control.Dispose();
        Assert.Equal(4, _changes.Count);
        Assert.Equal(_changes[1], _changes[3]);
    }

    [Fact]
    public void UserCanDisablePreviouslyEnabledModuleWithoutItBeingReopened()
    {
        _enabled = true;
        using var control = CreateControl();
        control.SetAutoCutsceneSkipModuleLease(true);
        _enabled = false;
        control.SetAutoCutsceneSkipModuleLease(true);
        control.SetAutoCutsceneSkipModuleLease(false);
        Assert.Equal(1, _scans);
        Assert.Equal(1, _queries);
        Assert.Empty(_changes);
    }

    [Fact]
    public void FailedRestoreRetainsOwnershipAndRetriesAfterBackoff()
    {
        _unloadFailures = 1;
        using var control = CreateControl();
        control.SetAutoCutsceneSkipModuleLease(true);
        control.SetAutoCutsceneSkipModuleLease(false);
        Assert.Equal(2, _changes.Count);

        for (var i = 0; i < 60; i++)
            control.SetAutoCutsceneSkipModuleLease(false);
        Assert.Equal(2, _changes.Count);

        control.SetAutoCutsceneSkipModuleLease(false);
        Assert.Equal(3, _changes.Count);
        Assert.Equal(new object?[] { "m_166f835b", false, false }, _changes[2]);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(null)]
    public void DisabledOrMissingModuleEndsLeaseWithoutTouchingLaterManualActivation(bool? enabled)
    {
        using var control = CreateControl();
        control.SetAutoCutsceneSkipModuleLease(true);
        _enabled = enabled;
        control.SetAutoCutsceneSkipModuleLease(false);
        _enabled = true;
        for (var i = 0; i < 300; i++)
            control.SetAutoCutsceneSkipModuleLease(false);

        Assert.Single(_changes);
        Assert.Equal(2, _scans);
        Assert.Equal(2, _queries);
    }

    [Fact]
    public void PersistentFailureStopsAfterThreeRetriesAndLeavesNextLeaseUsable()
    {
        _unloadFailures = int.MaxValue;
        using var control = CreateControl();
        control.SetAutoCutsceneSkipModuleLease(true);
        for (var i = 0; i < 600; i++)
            control.SetAutoCutsceneSkipModuleLease(false);

        Assert.Equal(5, _changes.Count); // 一次加载、一次卸载和三次重试。
        Assert.Equal(5, _scans);
        _enabled = false;
        _unloadFailures = 0;
        control.SetAutoCutsceneSkipModuleLease(true);
        control.SetAutoCutsceneSkipModuleLease(false);
        Assert.Equal(7, _changes.Count);
        Assert.False(_enabled);
    }

    [Fact]
    public void ResumeDuringBackoffAllowsImmediateReleaseWithoutReloading()
    {
        _unloadFailures = 1;
        using var control = CreateControl();
        control.SetAutoCutsceneSkipModuleLease(true);
        control.SetAutoCutsceneSkipModuleLease(false);
        control.SetAutoCutsceneSkipModuleLease(true);
        control.SetAutoCutsceneSkipModuleLease(false);
        Assert.Equal(3, _changes.Count);
        Assert.False(_enabled);
    }

    [Theory]
    [InlineData(false, false, false, 0)]
    [InlineData(true, null, false, 0)]
    [InlineData(true, false, true, 0)]
    [InlineData(true, false, false, 1)]
    public void UnavailableOrRejectedModuleIsNotPolledOrUnloaded(
        bool installed, bool? enabled, bool throwOnQuery, int attempts)
    {
        _installed = installed;
        _enabled = enabled;
        _throwOnQuery = throwOnQuery;
        _acceptLoad = false;
        using var control = CreateControl();
        control.SetAutoCutsceneSkipModuleLease(true);
        control.SetAutoCutsceneSkipModuleLease(true);
        control.SetAutoCutsceneSkipModuleLease(false);
        Assert.Equal(1, _scans);
        Assert.Equal(installed ? 1 : 0, _queries);
        Assert.Equal(attempts, _changes.Count);
    }

    private MemApiDutyControl CreateControl()
    {
        var plugins = DispatchProxyStub.Create<IDalamudPluginInterface>((method, args) =>
        {
            if (method.Name == "get_InstalledPlugins")
            {
                _scans++;
                return _installed ? new IExposedPlugin[] { new MockExposedPlugin("DailyRoutines") } : Array.Empty<IExposedPlugin>();
            }

            return args?[0] switch
            {
                "DailyRoutines.IsModuleEnabled" => Gate<ICallGateSubscriber<string, bool?>>(_ =>
                {
                    _queries++;
                    return _throwOnQuery ? throw new InvalidOperationException() : _enabled;
                }),
                "DailyRoutines.LoadModule" => Gate<ICallGateSubscriber<string, bool, bool>>(a =>
                {
                    _changes.Add(a);
                    if (_acceptLoad)
                        _enabled = true;
                    return _acceptLoad;
                }),
                "DailyRoutines.UnloadModule" => Gate<ICallGateSubscriber<string, bool, bool, bool>>(a =>
                {
                    _changes.Add(a);
                    if (_unloadFailures > 0)
                    {
                        _unloadFailures--;
                        return false;
                    }
                    _enabled = false;
                    return true;
                }),
                _ => throw new InvalidOperationException()
            };
        });
        return new MemApiDutyControl(null!, null!, null!, null!, plugins);
    }

    private static T Gate<T>(Func<object?[], object?> invoke) where T : class =>
        DispatchProxyStub.Create<T>((method, args) => method.Name switch
        {
            "get_HasFunction" => true,
            "InvokeFunc" => invoke(args!),
            _ => throw new InvalidOperationException()
        });
}
