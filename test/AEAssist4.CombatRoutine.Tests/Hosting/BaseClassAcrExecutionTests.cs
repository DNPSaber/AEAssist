using System.Runtime.CompilerServices;
using AEAssist4.CombatRoutine.Contracts;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// 基础职业只执行显式声明该基础职业的 rotation；映射选中的特职 ACR 只用于界面与偏好记忆。
public sealed class BaseClassAcrExecutionTests
{
    [Fact]
    public void JobOnlyRotationIsBlockedOnBaseClassAndResumesOnJob()
    {
        var gcd = GcdResult();
        using var proxy = CreateProxy([JobId.Monk], gcd, out var updates);

        var pugilist = Frame(JobId.Pugilist);
        Assert.Equal(ResolverResult.NoDecision, proxy.Resolve(pugilist, "gcd", 0));
        proxy.OnUpdate(pugilist, 0);
        Assert.Equal(0, updates.Value);

        var monk = Frame(JobId.Monk);
        Assert.Equal(gcd, proxy.Resolve(monk, "gcd", 0));
        proxy.OnUpdate(monk, 0);
        Assert.Equal(1, updates.Value);
    }

    [Fact]
    public void ExplicitBaseClassRotationExecutesOnBaseClassFrame()
    {
        var gcd = GcdResult();
        using var proxy = CreateProxy([JobId.Pugilist], gcd, out var updates);

        var pugilist = Frame(JobId.Pugilist);
        Assert.Equal(gcd, proxy.Resolve(pugilist, "gcd", 0));
        proxy.OnUpdate(pugilist, 0);
        Assert.Equal(1, updates.Value);
    }

    private static FrameView Frame(JobId job)
    {
        var frame = new CombatFrame { Player = new() { JobId = job } };
        var view = new FrameView();
        view.Update(in frame);
        return view;
    }

    private static ResolverResult GcdResult()
        => ResolverResult.Execute(new(new("bootshine"), ActionKind.Gcd, ActionLane.Gcd, ActionTarget.Self, Source: "test"));

    private static PackageRotationProxy CreateProxy(JobId[] supportedJobs, ResolverResult gcd, out StrongBox<int> updates)
    {
        var registry = new PackageInvocationRegistry();
        var session = PackageSessionKey.Create("base-class-exec");
        registry.RegisterSession(session, () => { });
        var identity = new RotationIdentity(new PackageId("test"), new RotationId("monk"));
        var metadata = new RotationMetadata(identity, "Monk", "Test", supportedJobs, 1, 100, "Combat");
        ResolverCallback resolver = (_, _) => gcd;
        var resolverId = registry.Register(session, PackageCallbackKind.Resolve, resolver);
        var counter = new StrongBox<int>();
        var updateId = registry.Register(session, PackageCallbackKind.Update, (LifecycleUpdateCallback)((_, _) => counter.Value++));
        var callbacks = new PackageCallbackMap
        {
            Resolvers = new() { ["gcd"] = resolverId },
            Commands = [],
            Plans = [],
            Update = updateId,
        };
        updates = counter;
        return new PackageRotationProxy(registry, session, metadata, callbacks,
            new RotationFactStore([], new TimelineInterpreter()));
    }
}
