using AEAssist4.CombatRoutine.Contracts;

using AEAssist4.Config;
using AEAssist4.Framework.Lifecycle;
using AEAssist4.Framework.Localization;
using AEAssist4.Framework.Log;
using AEAssist4.Framework.MemApi;
using AEAssist4.Framework.Services;
using Dalamud.Plugin;
using Dalamud.Plugin.Services;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using AEAssist4.CombatRoutine.Ui;
using AEAssist4.Framework.Windows;
using AEAssist4.Jobs;

namespace AEAssist4.CombatRoutine.Tests;

// 生产验收：经 `RotationManager` 的重载链装载真实包、替换进程级的 `CoreLogger` Dalamud 双写目标，
// 两件事都动进程静态，所以归 `CoreLoggerSinkCollection`（`DisableParallelization = true`）——并行时
// `JobCatalog` 会在 `ProcScriptDerivationTests` 的重放中途被换掉，读数从 5349 变成 5343。
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class ProductionAcceptanceTests
{
    // 日志门面（`CombatRoutineHostAbilitiesFacade`）要求容器里有 `IClock`（限流窗口靠它）；两个手搭容器的
    // 夹具不注册任何东西，不补这一项门面构造当场抛。`Clock` 是 `internal`，靠本程序集的 `InternalsVisibleTo` 拿到。
    private static IServiceProvider HostServices() =>
        new ServiceCollection().AddSingleton<IClock>(new Clock()).BuildServiceProvider();

    [Fact]
    public void BuiltAiPackageRunsThroughProductionCoordinatorAndCollectsAfterClose()
    {
        var result = RunBuiltAiProductionPath();
        CollectUntilUnloaded(result.Context);

        Assert.False(result.Context.IsAlive, "collectible AI package context remained alive after the production session closed");
    }

    // 全职业生产包（诗人/机工/白魔/战士）可回收 ALC 装载、运行、热重载与卸载回收防泄漏门禁。
    [Theory]
    [InlineData("BardAI", "AEAssist.ACR.BardAI", "ai.bard", JobId.Bard)]
    [InlineData("PictomancerAI", "AEAssist.ACR.PictomancerAI", "ai.pct", JobId.Pictomancer)]
    [InlineData("MachinistAI", "AEAssist.ACR.MachinistAI", "ai.mch", JobId.Machinist)]
    [InlineData("WhiteMageAI", "AEAssist.ACR.WhiteMageAI", "ai.whm", JobId.WhiteMage)]
    [InlineData("WarriorAI", "AEAssist.ACR.WarriorAI", "ai.war", JobId.Warrior)]
    [InlineData("PaladinAI", "AEAssist.ACR.PaladinAI", "ai.pld", JobId.Paladin)]
    [InlineData("DarkKnightAI", "AEAssist.ACR.DarkKnightAI", "ai.drk", JobId.DarkKnight)]
    [InlineData("GunbreakerAI", "AEAssist.ACR.GunbreakerAI", "ai.gnb", JobId.Gunbreaker)]
    [InlineData("ScholarAI", "AEAssist.ACR.ScholarAI", "ai.sch", JobId.Scholar)]
    [InlineData("AstrologianAI", "AEAssist.ACR.AstrologianAI", "ai.ast", JobId.Astrologian)]
    [InlineData("SageAI", "AEAssist.ACR.SageAI", "ai.sge", JobId.Sage)]
    [InlineData("DancerAI", "AEAssist.ACR.DancerAI", "ai.dnc", JobId.Dancer)]
    [InlineData("BlackMageAI", "AEAssist.ACR.BlackMageAI", "ai.blm", JobId.BlackMage)]
    [InlineData("SummonerAI", "AEAssist.ACR.SummonerAI", "ai.smn", JobId.Summoner)]
    [InlineData("RedMageAI", "AEAssist.ACR.RedMageAI", "ai.rdm", JobId.RedMage)]
    [InlineData("BlueMageAI", "AEAssist.ACR.BlueMageAI", "ai.blu", JobId.BlueMage)]
    [InlineData("BeastmasterAI", "AEAssist.ACR.BeastmasterAI", "ai.bst", JobId.Beastmaster)]
    [InlineData("MonkAI", "AEAssist.ACR.MonkAI", "ai.mnk", JobId.Monk)]
    [InlineData("DragoonAI", "AEAssist.ACR.DragoonAI", "ai.drg", JobId.Dragoon)]
    [InlineData("NinjaAI", "AEAssist.ACR.NinjaAI", "ai.nin", JobId.Ninja)]
    [InlineData("SamuraiAI", "AEAssist.ACR.SamuraiAI", "ai.sam", JobId.Samurai)]
    [InlineData("ReaperAI", "AEAssist.ACR.ReaperAI", "ai.rpr", JobId.Reaper)]
    [InlineData("ViperAI", "AEAssist.ACR.ViperAI", "ai.vpr", JobId.Viper)]
    [InlineData("BaseClassAI", "AEAssist.ACR.BaseClassAI", "ai.gla", JobId.Gladiator)]
    [InlineData("BaseClassAI", "AEAssist.ACR.BaseClassAI", "ai.pgl", JobId.Pugilist)]
    [InlineData("BaseClassAI", "AEAssist.ACR.BaseClassAI", "ai.mrd", JobId.Marauder)]
    [InlineData("BaseClassAI", "AEAssist.ACR.BaseClassAI", "ai.lnc", JobId.Lancer)]
    [InlineData("BaseClassAI", "AEAssist.ACR.BaseClassAI", "ai.arc", JobId.Archer)]
    [InlineData("BaseClassAI", "AEAssist.ACR.BaseClassAI", "ai.cnj", JobId.Conjurer)]
    [InlineData("BaseClassAI", "AEAssist.ACR.BaseClassAI", "ai.thm", JobId.Thaumaturge)]
    [InlineData("BaseClassAI", "AEAssist.ACR.BaseClassAI", "ai.acn", JobId.Arcanist)]
    [InlineData("BaseClassAI", "AEAssist.ACR.BaseClassAI", "ai.rog", JobId.Rogue)]
    public void EveryProductionPackageRunsThroughCoordinatorReloadsAndCollectsAfterClose(
        string folder,
        string expectedPackageId,
        string expectedRotationId,
        JobId job)
    {
        var (initialContext, reloadedContext) = RunAndReloadProductionPackage(
            folder, expectedPackageId, expectedRotationId, job);

        CollectUntilUnloaded(initialContext);
        CollectUntilUnloaded(reloadedContext);

        Assert.False(initialContext.IsAlive, $"collectible ALC for '{folder}' (before reload) remained alive after unload");
        Assert.False(reloadedContext.IsAlive, $"collectible ALC for '{folder}' (after reload) remained alive after close");
    }

    [Fact]
    public void ProfileDrivenAiLoadReloadCloseAndUnload()
    {
        var cycles = ReadCycles();
        var unloadedContexts = new List<WeakReference>(cycles);

        for (var cycle = 0; cycle < cycles; cycle++)
            unloadedContexts.Add(LoadReloadAndCloseAiPackage());

        foreach (var context in unloadedContexts)
        {
            CollectUntilUnloaded(context);
            Assert.False(context.IsAlive, "collectible AI package context remained alive after close and reload");
        }
    }

    [Fact]
    public void RotationManagerReloadKeepsCurrentPackageOnFailureSwitchesAndClosesSessions()
    {
        using var fixture = new RotationManagerFixture();
        fixture.InstallPackage("first");
        fixture.Manager.ReloadAll();
        LoadedRotation? first = fixture.Manager.Snapshot.CurrentRotation;
        Assert.NotNull(first);
        var initialKey = first.SessionKey;

        fixture.Manager.Reload("first");
        first = fixture.Manager.Snapshot.CurrentRotation;
        Assert.NotNull(first);
        Assert.Equal("first", first.FolderName);
        Assert.NotEqual(initialKey, first.SessionKey);
        var firstKey = first.SessionKey;

        Directory.CreateDirectory(Path.Combine(fixture.Manager.AcrRootDirectory, "broken"));
        fixture.Manager.Reload("broken");
        Assert.Same(first, fixture.Manager.Snapshot.CurrentRotation);
        Assert.Contains(fixture.Manager.Snapshot.Records, record => record.FolderName == "broken" && record.State == RotationLoadState.Failed);

        fixture.InstallPackage("second");
        fixture.Manager.Reload("second");
        var secondCandidate = Assert.Single(fixture.Manager.Snapshot.LoadedRotations, rotation => rotation.FolderName == "second" && rotation.Identity.RotationId == first.Identity.RotationId);
        Assert.True(fixture.Manager.SelectRotation(rotation => ReferenceEquals(rotation, secondCandidate)));
        var second = fixture.Manager.Snapshot.CurrentRotation;
        Assert.NotNull(second);
        Assert.Equal("second", second.FolderName);
        Assert.NotEqual(firstKey, second.SessionKey);

        first = null;
        second = null;
        secondCandidate = null!;
        fixture.Manager.Dispose();
        Assert.Null(fixture.Manager.Snapshot.CurrentRotation);
        Assert.Equal(0, fixture.Manager.Snapshot.LoadedFolderCount);
    }

    [Fact]
    public void ReloadingOneFolderPreservesBuiltInJobs()
    {
        using var fixture = new RotationManagerFixture();
        var bard = JobCatalog.For(JobId.Bard);
        Assert.NotNull(bard);
        fixture.InstallPackage("first");
        fixture.Manager.Reload("first");
        Assert.NotNull(fixture.Manager.Snapshot.CurrentRotation);
        Assert.Same(bard, JobCatalog.For(JobId.Bard));
        Assert.Null(JobCatalog.For(JobId.Pugilist));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingPlayerDefersSelectionUntilJobIsAvailable(bool loggedIn)
    {
        using var fixture = new RotationManagerFixture { IsLoggedIn = loggedIn, CurrentJob = null };
        fixture.InstallPackage("first");
        fixture.Manager.ReloadAll();
        var key = Assert.Single(fixture.Manager.Snapshot.LoadedRotations).Key;
        Assert.Null(fixture.Manager.Snapshot.CurrentRotation);
        Assert.Null(fixture.Ui.Current);
        Assert.False(fixture.Manager.SelectRotationByKey(key));

        fixture.Configuration.CombatRoutine.SelectedRotationKey = key;
        fixture.Manager.Reload("first");
        fixture.Manager.ProcessFrameRequests();
        Assert.Null(fixture.Manager.Snapshot.CurrentRotation);
        Assert.Null(fixture.Ui.Current);

        fixture.IsLoggedIn = true;
        fixture.CurrentJob = JobId.Bard;
        fixture.Manager.ProcessFrameRequests();
        var rotation = Assert.Single(fixture.Manager.Snapshot.LoadedRotations);
        Assert.Same(rotation, fixture.Manager.Snapshot.CurrentRotation);
        Assert.NotNull(fixture.Ui.Current);
        Assert.Same(rotation.Ui, fixture.Ui.Current);

        fixture.IsLoggedIn = false;
        fixture.CurrentJob = null;
        fixture.Manager.ProcessFrameRequests();
        Assert.Null(fixture.Manager.Snapshot.CurrentRotation);
        Assert.Null(fixture.Ui.Current);
        Assert.Equal(key, fixture.Configuration.CombatRoutine.SelectedRotationKey);

        fixture.IsLoggedIn = true;
        fixture.CurrentJob = JobId.Bard;
        fixture.Manager.ProcessFrameRequests();
        Assert.Same(rotation, fixture.Manager.Snapshot.CurrentRotation);
        Assert.Same(rotation.Ui, fixture.Ui.Current);
    }

    [Fact]
    public void JobMismatchBlocksSelectionAndRestoreFiltersCandidates()
    {
        using var fixture = new RotationManagerFixture { CurrentJob = JobId.Warrior };
        fixture.InstallPackage("first");
        fixture.Manager.ReloadAll();
        // 恢复/回退只在支持当前职业的候选里挑：WAR 与 BRD 包不匹配 → 不激活任何 rotation（包照常加载）。
        Assert.Null(fixture.Manager.Snapshot.CurrentRotation);
        Assert.Single(fixture.Manager.Snapshot.LoadedRotations);

        fixture.CurrentJob = JobId.Bard;
        Assert.True(fixture.Manager.SelectRotationByKey(fixture.Manager.Snapshot.LoadedRotations[0].Key));
        Assert.NotNull(fixture.Manager.Snapshot.CurrentRotation);

        // 职业已知且不匹配时：tick 观察先退出当前 rotation，随后的显式选择被拒绝。
        fixture.CurrentJob = JobId.Warrior;
        fixture.Manager.ProcessFrameRequests();
        Assert.Null(fixture.Manager.Snapshot.CurrentRotation);
        Assert.False(fixture.Manager.SelectRotationByKey(fixture.Manager.Snapshot.LoadedRotations[0].Key));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void ReturningFromAnUnsupportedJobReactivatesTheLoadedRotation(bool logOutBeforeReturning)
    {
        using var fixture = new RotationManagerFixture { CurrentJob = JobId.Bard };
        fixture.InstallPackage("first");
        fixture.Manager.ReloadAll();
        var current = fixture.Manager.Snapshot.CurrentRotation;
        Assert.NotNull(current);

        // 职业切到不受支持的 job：下一次 ProcessFrameRequests（先于帧发布）退出当前 rotation。
        fixture.CurrentJob = JobId.Warrior;
        fixture.Manager.ProcessFrameRequests();
        Assert.Null(fixture.Manager.Snapshot.CurrentRotation);

        if (logOutBeforeReturning)
        {
            fixture.CurrentJob = null;
            fixture.Manager.ProcessFrameRequests();
            Assert.Null(fixture.Manager.Snapshot.CurrentRotation);
        }

        // 切回有已加载 ACR 的职业时，无需手选或重载，下一帧自动恢复原来的循环。
        fixture.CurrentJob = JobId.Bard;
        fixture.Manager.ProcessFrameRequests();
        Assert.Same(current, fixture.Manager.Snapshot.CurrentRotation);

        // 切图时保留当前循环，但不展示职业窗口，职业恢复后重新绑定同一个 UI。
        fixture.CurrentJob = null;
        fixture.Manager.ProcessFrameRequests();
        Assert.Same(current, fixture.Manager.Snapshot.CurrentRotation);
        Assert.Null(fixture.Ui.Current);
        Assert.False(fixture.Manager.SelectRotationByKey(current.Key));
        fixture.CurrentJob = JobId.Bard;
        fixture.Manager.ProcessFrameRequests();
        Assert.Same(current, fixture.Manager.Snapshot.CurrentRotation);
        Assert.Same(current.Ui, fixture.Ui.Current);
    }

    // 作者的 `OnEnter` 抛异常必须使 selection 失败并补一次 Exit（`combat-routine-rotation-loading` 规格），且必须留下日志。
    // 三层串起来才保证这一点：`PackageInvocationRegistry.Invoke` 把异常转成 `CallbackFailed` 吞掉、
    // `PackageRotationProxy.Observe` 只对 `SettingFault` 有反应，于是 `SelectRotation` 里的 `catch` 成了死代码——
    // rotation 照常被选中并持久化，唯一痕迹是 `_diagnostics` 里一个没有生产读取方的字符串。
    [Fact]
    public void AThrowingOnEnterFailsSelectionAndAttemptsOneExit()
    {
        var log = new RecordingPluginLog();
        CoreLogger.SetDalamudLog(log.Log);

        using var fixture = new RotationManagerFixture();
        var marker = Path.Combine(fixture.Root, "lifecycle.log");
        using var modes = new FaultModeScope(LifecycleFaultPackage.ThrowMode, null, marker);
        fixture.Configuration.CombatRoutine.SelectedRotationKeysByJob[JobId.Bard] = "previous::bard";
        fixture.InstallLifecycleFaultPackage("faults");

        fixture.Manager.ReloadAll();

        // 加载本身不受影响：包照常加载、rotation 照常出现在列表里——失败的是 selection。
        var loaded = Assert.Single(fixture.Manager.Snapshot.LoadedRotations, rotation => rotation.FolderName == "faults");
        // 全量重载末尾的恢复/回退也会试着选中它，同样必须失败（"自动选中一个进不去的 rotation"是最常见的无声形态）。
        Assert.Null(fixture.Manager.Snapshot.CurrentRotation);

        // 显式选择必须被拒——`CombatRoutineModule` 的下拉框走的就是这个方法。
        var before = ReadMarker(marker);
        Assert.False(fixture.Manager.SelectRotationByKey(loaded.Key));
        Assert.Null(fixture.Manager.Snapshot.CurrentRotation);
        // 未持久化：选择失败不许把 key 写进配置，否则重启之后它会自己回来。
        Assert.Equal(string.Empty, fixture.Configuration.CombatRoutine.SelectedRotationKey);
        Assert.Equal(new KeyValuePair<JobId, string>(JobId.Bard, "previous::bard"),
            Assert.Single(fixture.Configuration.CombatRoutine.SelectedRotationKeysByJob));
        Assert.Equal(0, fixture.Plugin.SaveCount);
        // 清理义务：失败的 Enter 之后恰好一次 Exit——不能一次不补（作者的资源泄漏），也不能补两次。
        Assert.Equal([.. before, "enter", "exit"], ReadMarker(marker));

        // 日志点三样：selection 失败、包目录名、作者异常类型。少了任何一样，作者都只能看到"点了没反应"。
        Assert.Contains(log.Messages, message => message.Contains("ACR rotation selection failed", StringComparison.Ordinal)
            && message.Contains("folder=faults", StringComparison.Ordinal)
            && message.Contains(nameof(LifecycleFaultPackage.EnterFaultException), StringComparison.Ordinal));
        // 两次失败的 selection（全量重载末尾的恢复 + 显式这一次）各一条：证明上面那条断言不是碰巧匹配到别的行。
        Assert.Equal(2, log.Messages.Count(message => message.Contains("ACR rotation selection failed", StringComparison.Ordinal)));
        // 注册表那层也要响：异常隔离 ≠ 静默（`_diagnostics` 那个环形缓冲没有生产读取方，日志是唯一出口）。
        Assert.Contains(log.Messages, message => message.Contains("is isolated at the invocation boundary", StringComparison.Ordinal)
            && message.Contains(nameof(LifecycleFaultPackage.EnterFaultException), StringComparison.Ordinal));
    }

    // `OnExit` 自己的 fault 同样不许静默。这条把「清理用的那次 Exit 也炸了」和原始 fault 放在一起跑：
    // 规格要求 Exit fault 继续 stop/close（不许抛出去打断清理顺序），可观测路径只剩日志——而清理的失败
    // 不许顶掉或盖住原始 fault。
    [Fact]
    public void AThrowingOnExitIsLogged()
    {
        var log = new RecordingPluginLog();
        CoreLogger.SetDalamudLog(log.Log);

        using var fixture = new RotationManagerFixture();
        var marker = Path.Combine(fixture.Root, "lifecycle.log");
        using var modes = new FaultModeScope(LifecycleFaultPackage.ThrowMode, LifecycleFaultPackage.ThrowMode, marker);
        fixture.InstallLifecycleFaultPackage("faults");

        fixture.Manager.ReloadAll();

        var loaded = Assert.Single(fixture.Manager.Snapshot.LoadedRotations, rotation => rotation.FolderName == "faults");
        Assert.False(fixture.Manager.SelectRotationByKey(loaded.Key));
        Assert.Null(fixture.Manager.Snapshot.CurrentRotation);
        Assert.Equal(string.Empty, fixture.Configuration.CombatRoutine.SelectedRotationKey);

        // 两条都在：原始 fault（Enter）仍然是"selection 为什么失败"的答案，清理 fault（Exit）另记一条。
        Assert.Contains(log.Messages, message => message.Contains("ACR rotation selection failed", StringComparison.Ordinal)
            && message.Contains(nameof(LifecycleFaultPackage.EnterFaultException), StringComparison.Ordinal));
        Assert.Contains(log.Messages, message => message.Contains("Rotation lifecycle callback failed (Exit)", StringComparison.Ordinal)
            && message.Contains(nameof(LifecycleFaultPackage.ExitFaultException), StringComparison.Ordinal));
        // 两次失败的 selection（全量重载末尾的恢复 + 显式那一次）各补一次 Exit，两次 Exit 都炸、各留一条 Warning。
        Assert.Equal(2, log.Messages.Count(message => message.Contains("Rotation lifecycle callback failed (Exit)", StringComparison.Ordinal)));
        // 顺序也要对：先 Enter 的失败，再清理那次的 Exit 失败（反过来说明 Exit 是被别的东西触发的）。
        Assert.True(
            Array.FindIndex(log.Messages, message => message.Contains(nameof(LifecycleFaultPackage.EnterFaultException), StringComparison.Ordinal))
            < Array.FindIndex(log.Messages, message => message.Contains(nameof(LifecycleFaultPackage.ExitFaultException), StringComparison.Ordinal)),
            "Exit 的 fault 出现在 Enter 之前，说明它不是失败选择的清理动作。");
        // Exit 是"投递了、然后炸了"，不是"没投递"：两次失败的 Enter 之后各是一次 Exit，顺序也逐字钉住。
        Assert.Equal(["enter", "exit", "enter", "exit"], ReadMarker(marker));
    }

    // `LifecycleFaultPackage` 经流加载运行在独立的可回收包 ALC 中，与测试运行器 Default ALC 不是同一程序集实例，
    // 静态字段互不可见，因此测试模式须经环境变量传入、观测结果须经标记文件传出。
    [Fact]
    public void TheLifecycleFaultPackageRunsInACollectiblePackageAlcCopy()
    {
        using var fixture = new RotationManagerFixture();
        fixture.InstallLifecycleFaultPackage("faults");
        fixture.Manager.ReloadAll();

        var loaded = Assert.Single(fixture.Manager.Snapshot.LoadedRotations, rotation => rotation.FolderName == "faults");
        var packageAssembly = fixture.GetCallbackAssembly(loaded.SessionKey);

        Assert.Same(typeof(IRoutinePackage).Assembly, packageAssembly.GetReferencedAssemblies()
            .Select(Assembly.Load).Single(assembly => assembly.GetName().Name == typeof(IRoutinePackage).Assembly.GetName().Name));
        // 包 ALC 里的那一份，与测试运行器加载的那一份不是同一个程序集实例（静态字段因此不共享）。
        Assert.False(ReferenceEquals(packageAssembly, typeof(LifecycleFaultPackage).Assembly));
        Assert.Equal(typeof(LifecycleFaultPackage).Assembly.GetName().Name, packageAssembly.GetName().Name);
        var context = Assert.IsType<PackageAssemblyLoadContext>(AssemblyLoadContext.GetLoadContext(packageAssembly));
        Assert.True(context.IsCollectible);
        Assert.StartsWith("AEAssist4.ACR.", context.Name);
    }

    // `OnEnter` 抛出 `SettingAccessException` 时，`Observe` 将 rotation 置为 `Faulted`；
    // 补偿 `OnExit` 是一次性清理义务，仍须投递恰好一次（不受后续 faulted 短路跳过影响），通过标记文件观测。
    [Fact]
    public void ASettingFaultedOnEnterStillAttemptsTheCompensatingExit()
    {
        var log = new RecordingPluginLog();
        CoreLogger.SetDalamudLog(log.Log);

        using var fixture = new RotationManagerFixture();
        var marker = Path.Combine(fixture.Root, "lifecycle.log");
        using var modes = new FaultModeScope(LifecycleFaultPackage.ThrowMode, null, marker, LifecycleFaultPackage.SettingFaultMode);
        fixture.InstallLifecycleFaultPackage("faults");

        fixture.Manager.ReloadAll();

        // 加载成功、selection 失败——失败原因是作者的回调，不是这个包不合法。
        var loaded = Assert.Single(fixture.Manager.Snapshot.LoadedRotations, rotation => rotation.FolderName == "faults");
        // 读设置写错之后这个 rotation 被停用（后续回调一律短路），停用要等重载才恢复。
        Assert.True(loaded.Rotation.Faulted);
        Assert.Null(fixture.Manager.Snapshot.CurrentRotation);
        // 停用的 rotation 禁止再选中：第二次显式选中在触碰作者代码前即被拒绝，标记文件里 `enter`/`exit` 各仅一条。
        Assert.False(fixture.Manager.SelectRotationByKey(loaded.Key));
        Assert.Equal(string.Empty, fixture.Configuration.CombatRoutine.SelectedRotationKey);

        // 清理义务：失败的 Enter 之后恰好一次被投递的 Exit——这就是 spec 的 "attempt one Exit"。
        Assert.Equal(["enter", "exit"], ReadMarker(marker));

        // selection 失败那条日志要报出真实的异常类型（`SettingAccessException` 是"为什么没进去"的答案）。
        Assert.Contains(log.Messages, message => message.Contains("ACR rotation selection failed", StringComparison.Ordinal)
            && message.Contains("folder=faults", StringComparison.Ordinal)
            && message.Contains(nameof(SettingAccessException), StringComparison.Ordinal));
    }

    // 模式经环境变量进、观测出文件（包代码跑在包 ALC 里的另一份程序集拷贝里）。环境变量是进程级的，
    // 用完立刻清掉；本类测试顺序跑，别的类不铺这个包。
    private sealed class FaultModeScope : IDisposable
    {
        public FaultModeScope(string? enter, string? exit, string marker, string? enterFaultKind = null)
        {
            Environment.SetEnvironmentVariable(LifecycleFaultPackage.EnterModeVariable, enter);
            Environment.SetEnvironmentVariable(LifecycleFaultPackage.ExitModeVariable, exit);
            Environment.SetEnvironmentVariable(LifecycleFaultPackage.MarkerVariable, marker);
            Environment.SetEnvironmentVariable(LifecycleFaultPackage.EnterFaultVariable, enterFaultKind);
        }

        public void Dispose()
        {
            Environment.SetEnvironmentVariable(LifecycleFaultPackage.EnterModeVariable, null);
            Environment.SetEnvironmentVariable(LifecycleFaultPackage.ExitModeVariable, null);
            Environment.SetEnvironmentVariable(LifecycleFaultPackage.MarkerVariable, null);
            Environment.SetEnvironmentVariable(LifecycleFaultPackage.EnterFaultVariable, null);
        }
    }

    private static string[] ReadMarker(string path) => File.Exists(path) ? File.ReadAllLines(path) : [];

    // 全量重载的成功候选也要留下加载记录。
    [Fact]
    public void BulkReloadRetainsLoadedRecords()
    {
        using var fixture = new RotationManagerFixture();
        fixture.InstallPackage("ai");
        fixture.Manager.ReloadAll();

        // 规格要的是「保留 candidate 的 outcome」，成功也是 outcome：`AddRecord` 的成功分支只写在
        // `ReloadFolder` 里时，走全量路径（启动加载、「重载全部 ACR」按钮）之后 ACR 面板的「加载记录」是空的。
        Assert.Contains(fixture.Manager.Snapshot.Records, record => record.FolderName == "ai" && record.State == RotationLoadState.Loaded);
    }

    [Fact]
    public async Task ReloadAllCommitsOneCompleteSnapshotAndDropsMissingOrFailedFolders()
    {
        using var fixture = new RotationManagerFixture();
        fixture.InstallPackage("retained");
        fixture.InstallPackage("deleted");
        fixture.Manager.ReloadAll();

        fixture.InstallPackage("added");
        Directory.CreateDirectory(Path.Combine(fixture.Manager.AcrRootDirectory, "failed-new"));
        var failedRetained = Path.Combine(fixture.Manager.AcrRootDirectory, "other", "retained");

        var observed = new List<string[]>();
        using var stop = new CancellationTokenSource();
        var reader = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
                observed.Add(fixture.Manager.Snapshot.LoadedRotations.Select(item => item.FolderName).Distinct().Order().ToArray());
        }, TestContext.Current.CancellationToken);
        fixture.Manager.ReloadAll([
            failedRetained,
            Path.Combine(fixture.Manager.AcrRootDirectory, "added"),
            Path.Combine(fixture.Manager.AcrRootDirectory, "failed-new")]);
        stop.Cancel();
        await reader;

        // 严格 break-before-make：先关掉全部旧会话再逐个读磁盘。retained 这次指向的目录没有 DLL，
        // 加载失败就缺席——不再保留旧加载（与 make-before-break 的语义分界）。
        var final = fixture.Manager.Snapshot;
        Assert.Equal(["added"], final.LoadedRotations.Select(item => item.FolderName).Distinct().Order());
        Assert.DoesNotContain(final.LoadedRotations, item => item.FolderName is "retained" or "deleted" or "failed-new");
        Assert.Contains(final.Records, record => record.FolderName == "retained" && record.State == RotationLoadState.Failed);
        // 读者只可能看到三种状态：完整旧快照 / 摘空窗口 / 完整新快照。空窗口是 break-before-make 的
        // 必然代价（这段期间没有 ACR），不是缺陷。
        Assert.All(observed, value => Assert.True(
            value.SequenceEqual(["deleted", "retained"]) || value.Length == 0 || value.SequenceEqual(["added"])));
    }

    // 并发读 Snapshot 时所有分区（含诊断记录列表）都必须保持自洽且不抛异常，不允许出现写侧变更导致的中间态或越界拷贝。
    [Fact]
    public async Task ConcurrentSnapshotReadsNeverThrowDuringReloads()
    {
        using var fixture = new RotationManagerFixture();
        fixture.InstallPackage("ai");

        // 候选目录要够多：`AddRecord` 每个候选写一次，只有一两个候选时窗口几乎永远撞不上，压不到等于没有门禁。
        // 空目录是最便宜的失败候选：扫到目录、发现没有 `<folder>.dll`、记一条 Failed 就结束，不建 ALC。
        for (var candidate = 0; candidate < FailCandidates; candidate++)
            Directory.CreateDirectory(Path.Combine(fixture.Manager.AcrRootDirectory, $"empty-{candidate:D2}"));

        fixture.Manager.ReloadAll();

        var failures = new List<Exception>();
        using var stop = new CancellationTokenSource();
        var reader = Task.Run(() =>
        {
            while (!stop.IsCancellationRequested)
            {
                try
                {
                    var snapshot = fixture.Manager.Snapshot;
                    if (snapshot.Records is null)
                        failures.Add(new InvalidOperationException("Records is null"));
                    else if (snapshot.Records.Count > 200)
                        failures.Add(new InvalidOperationException($"Records 超过了 200 条上限：{snapshot.Records.Count}"));
                }
                catch (Exception exception)
                {
                    failures.Add(exception);
                }
            }
        }, TestContext.Current.CancellationToken);

        for (var round = 0; round < ReloadRounds; round++)
            fixture.Manager.ReloadAll();

        stop.Cancel();
        await reader;

        Assert.Empty(failures);
    }

    private const int FailCandidates = 20;
    private const int ReloadRounds = 30;

    // 严格 break-before-make 的核心分界：一个已经加载过的目录，这轮候选加载不出来时它就是缺席，
    // 不会保留旧加载继续跑（make-before-break 会 retain 旧会话）。
    //
    // 不能直接删/覆盖已加载目录的 DLL——ALC 把文件映射住了，Windows 会拒绝写。所以让扫描集里的 "ai"
    // 指向另一个没有 DLL 的同名目录，效果等价：旧会话先被关掉，新候选又加载不出来。
    [Fact]
    public void ReloadAllDropsPreviouslyLoadedFolderWhenItsCandidateNoLongerLoads()
    {
        using var fixture = new RotationManagerFixture();
        fixture.InstallPackage("ai");
        fixture.Manager.ReloadAll();
        Assert.NotNull(fixture.Manager.Snapshot.CurrentRotation);

        var missing = Path.Combine(fixture.Manager.AcrRootDirectory, "other", "ai");
        fixture.Manager.ReloadAll([missing]);

        Assert.Null(fixture.Manager.Snapshot.CurrentRotation);
        Assert.Empty(fixture.Manager.Snapshot.LoadedRotations);
        Assert.Contains(fixture.Manager.Snapshot.Records, record => record.FolderName == "ai" && record.State == RotationLoadState.Failed);
    }

    // 失败候选的清理必须一个不漏：它已经 RegisterSession + RegisterTranslations 过了，之后才在入口校验上
    // 抛 InvalidEntry——会话槽、翻译表、UI session、ALC 必须全部回收。
    [Fact]
    public void FailedCandidateRollsBackItsRegistrationsAndCollects()
    {
        var context = ReloadFolderWithBrokenDll();
        CollectUntilUnloaded(context);
        Assert.False(context.IsAlive, "失败候选的 ALC 仍未被回收");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference ReloadFolderWithBrokenDll()
    {
        using var fixture = new RotationManagerFixture();
        var folder = Path.Combine(fixture.Manager.AcrRootDirectory, "broken");
        Directory.CreateDirectory(folder);
        // 拿 Contracts 自己当入口程序集：能加载，但里面没有 IRoutinePackage 实现 → InvalidEntry。
        File.Copy(typeof(IRoutinePackage).Assembly.Location, Path.Combine(folder, "broken.dll"));

        fixture.Manager.Reload("broken");

        Assert.Null(fixture.Manager.Snapshot.CurrentRotation);
        Assert.Empty(fixture.Manager.Snapshot.LoadedRotations);
        Assert.Contains(fixture.Manager.Snapshot.Records, record => record.FolderName == "broken" && record.State == RotationLoadState.Failed);
        return Assert.IsType<WeakReference>(fixture.Manager.LastFailedCandidateContext);
    }

    // 入口程序集是走 stream 读的，文件不会被映射住，所以能直接覆盖一个正在加载中的目录的 DLL——这就是作者
    // 「改坏了代码、重新编译、点重载」的形状。make-before-break 会让旧会话继续跑，严格 break-before-make 下直接缺席。
    [Fact]
    public void ReloadingCurrentFolderWithBrokenDllLeavesNoCurrentRotation()
    {
        using var fixture = new RotationManagerFixture { CurrentJob = JobId.Bard };
        fixture.InstallPackage("ai");
        fixture.InstallLifecycleFaultPackage("fallback");
        fixture.Manager.ReloadAll();
        Assert.Equal("ai", fixture.Manager.Snapshot.CurrentRotation?.FolderName);

        // 覆盖成无效程序集：能加载，但没有 IRoutinePackage 实现 → InvalidEntry。
        File.Copy(typeof(IRoutinePackage).Assembly.Location, Path.Combine(fixture.Manager.AcrRootDirectory, "ai", "ai.dll"), true);
        fixture.Manager.Reload("ai");
        fixture.Manager.ProcessFrameRequests();

        Assert.Null(fixture.Manager.Snapshot.CurrentRotation);
        Assert.DoesNotContain(fixture.Manager.Snapshot.LoadedRotations, item => item.FolderName == "ai");
        Assert.Contains(fixture.Manager.Snapshot.LoadedRotations, item => item.FolderName == "fallback");
        Assert.Contains(fixture.Manager.Snapshot.Records, record => record.FolderName == "ai" && record.State == RotationLoadState.Failed);
    }

    // 符号必须真的跟入口程序集一起读进去：包里的代码抛异常时，属于包的栈帧要能报到行号。
    // 没加载 pdb 的话 GetFileLineNumber() 返回 0，作者拿到一个只有方法名的堆栈，定位成本完全不同。
    [Fact]
    public void PackageSymbolsLetPackageStackFramesReportLineNumbers()
    {
        using var fixture = new RotationManagerFixture();
        fixture.InstallPackage("ai");
        fixture.Manager.ReloadAll();

        var rotation = Assert.Single(fixture.Manager.Snapshot.LoadedRotations, item => item.FolderName == "ai");
        var assembly = Assert.Single(fixture.CaptureLoadContext(rotation.SessionKey).Assemblies, item => item.GetName().Name == "BardAI");

        // 包入口对未知 rotationId 直接 throw；借它取一个来自包程序集的栈帧。
        var entryType = assembly.GetType("AEAssist.ACR.BardAI.BardAiPackageEntry");
        Assert.NotNull(entryType);
        var createRotation = entryType.GetMethod("CreateRotation");
        Assert.NotNull(createRotation);
        var thrown = Assert.Throws<TargetInvocationException>(() => createRotation.Invoke(Activator.CreateInstance(entryType), [new RotationId("no.such.rotation")]));
        var exception = Assert.IsType<ArgumentOutOfRangeException>(thrown.InnerException);

        var frame = new StackTrace(exception, true).GetFrames()
            .FirstOrDefault(item => item.GetMethod()?.DeclaringType?.Assembly == assembly);
        Assert.NotNull(frame);
        Assert.True(frame.GetFileLineNumber() > 0, "包程序集的栈帧没有行号，说明 pdb 没被加载。");
    }

    // 附属文件对不上不能把包加载搞挂。作者下次点重载时，目录里躺着的很可能是上次编译失败留下的
    // 旧 pdb——它是个合法的 portable pdb，只是不属于当前这个 dll。这时退回无符号加载，包照常可用。
    [Fact]
    public void StaleSymbolsBesideAPackageDoNotFailTheLoad()
    {
        using var fixture = new RotationManagerFixture();
        fixture.InstallPackage("ai");

        // 拿另一个程序集的 pdb 冒充"旧编译残留"：格式合法，但跟 ai.dll 对不上。
        var staleSymbols = Path.ChangeExtension(typeof(IRoutinePackage).Assembly.Location, ".pdb");
        Assert.True(File.Exists(staleSymbols), $"需要 {staleSymbols} 来构造不匹配的符号文件。");
        File.Copy(staleSymbols, Path.Combine(fixture.Manager.AcrRootDirectory, "ai", "ai.pdb"), true);

        fixture.Manager.Reload("ai");

        Assert.NotNull(fixture.Manager.Snapshot.CurrentRotation);
        Assert.Equal("ai", fixture.Manager.Snapshot.CurrentRotation.FolderName);
    }

    [Fact]
    public void FailedReplacementAndDeletedSessionsAreCollectibleUsingConfiguredRetries()
    {
        var contexts = ReplaceDeleteAndCloseSessions();
        CollectUntilUnloaded(contexts.Replaced);
        CollectUntilUnloaded(contexts.Deleted);
        Assert.False(contexts.Replaced.IsAlive);
        Assert.False(contexts.Deleted.IsAlive);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Replaced, WeakReference Deleted) ReplaceDeleteAndCloseSessions()
    {
        using var fixture = new RotationManagerFixture();
        fixture.InstallPackage("replace");
        fixture.InstallPackage("delete");
        fixture.Manager.ReloadAll();
        var replace = Assert.Single(fixture.Manager.Snapshot.LoadedRotations, item => item.FolderName == "replace");
        var delete = Assert.Single(fixture.Manager.Snapshot.LoadedRotations, item => item.FolderName == "delete");
        var replacedContext = fixture.CaptureContext(replace.SessionKey);
        var deletedContext = fixture.CaptureContext(delete.SessionKey);
        replace = null!;
        delete = null!;

        Directory.CreateDirectory(Path.Combine(fixture.Manager.AcrRootDirectory, "failed"));
        File.Copy(typeof(IRoutinePackage).Assembly.Location, Path.Combine(fixture.Manager.AcrRootDirectory, "failed", "failed.dll"));
        fixture.Manager.ReloadAll([
            Path.Combine(fixture.Manager.AcrRootDirectory, "replace"),
            Path.Combine(fixture.Manager.AcrRootDirectory, "failed")]);
        var failedContext = Assert.IsType<WeakReference>(fixture.Manager.LastFailedCandidateContext);
        fixture.Manager.Dispose();
        CollectUntilUnloaded(failedContext);
        Assert.False(failedContext.IsAlive);
        return (replacedContext, deletedContext);
    }

    // 释放闭包中任意步骤抛异常（如另一个包注册的坏 loc JSON 触发 `RebuildOverlay` 解析失败）均不得阻断 `context.Unload()`。
    // 以测试程序集的 `EmbeddedResource` 冒充另一包源的坏文案，并通过 `Unloading` 事件断言卸载确实被请求。
    [Fact]
    public void ABrokenLocalizationResourceDoesNotPinThePackageAlc()
    {
        // 这份资源是「故意坏的」：被人顺手补上收尾花括号之后，这条会静默退化成「一份合法翻译表不影响卸载」。
        AssertBrokenLocResourceIsActuallyInvalidJson();

        // `CoreLogger` 的 Dalamud 双写目标是唯一能在进程内看到日志原文的缝。它是静态字段
        // （全进程一份），所以断言只认这条消息独有的字面量。
        var log = new RecordingPluginLog();
        CoreLogger.SetDalamudLog(log.Log);

        var outcome = LoadPackageSwitchLanguageWithABrokenResourceAndReload();

        Assert.True(outcome.IsUnloading(), "带坏 loc JSON 的包关闭后 context.Unload() 没有执行——释放闭包在某一步抛出后跳过了它，该包的程序集不会被卸载。");

        // 坏文案必须是「响的」：作者要能从日志里认出是哪份资源、哪个包，否则他永远不知道文案为什么没生效。
        Assert.Contains(log.Messages, message => message.Contains(OtherBrokenPackage, StringComparison.Ordinal) && message.Contains(BrokenLocResourceSuffix, StringComparison.Ordinal));
        // 一份坏文案不许把语言切换和重载一起打断。
        Assert.Equal("zh-CN", outcome.Language);
        Assert.NotNull(outcome.CurrentRotationKey);
    }

    // 上一条走「坏文案」这条现实路径；这一条不经过任何 JSON，直接把释放闭包中间那一步钉死：注销翻译表
    // 永远抛时 `context.Unload()` 仍必须执行。两条互补：坏文案那条会被 `LocalizationService` 自己的容错
    // 修好（修好之后它不再抛，也就测不到闭包的不变式），这一条不受影响——它钉的是「卸载不是可选项」。
    [Fact]
    public void AThrowingReleaseStepNeverSkipsContextUnload()
    {
        var log = new RecordingPluginLog();
        CoreLogger.SetDalamudLog(log.Log);

        var localization = new ThrowingUnregisterLocalization();
        var outcome = UnloadPackageWhoseTranslationUnregisterThrows(localization);

        Assert.True(outcome.IsUnloading(), "释放闭包里的注销步骤抛出后 context.Unload() 没有执行——该包的程序集不会被卸载。");
        // 反证那一步真的跑过、真的抛了，否则这条测试会因为"根本没抛"而变成空测。
        Assert.Equal(1, localization.UnregisterCalls);
        // 吞掉不等于静默：这一步的失败必须留下一条带步骤名与目录名的 Error。
        Assert.Contains(log.Messages, message => message.Contains("translation unregister", StringComparison.Ordinal) && message.Contains("ai", StringComparison.Ordinal));
        // 闭包内部已经把每一步的失败接住了，不该再漏到注册表那层去（那层的记录没有生产读取方）。
        Assert.DoesNotContain(outcome.Diagnostics, entry => entry == "CloseReleaseFailed");
    }

    // 冒充"另一个 ACR 包"的 sourceId（真实用法里它就是 ACR 目录名），以及坏资源在清单里的后缀。
    private const string OtherBrokenPackage = "other-acr";
    private const string BrokenLocResourceSuffix = ".loc.zh-cn.json";

    // 观测结果：`Context` 是故意握住的强引用（判据是它的 `Unloading` 事件，不是能否被回收）；其余只带纯值——
    // 测试栈帧里留着 `LoadedRotation` 之类的宿主对象会让别的结论失真。
    private readonly record struct ReleaseOutcome(PackageAssemblyLoadContext Context, Func<bool> IsUnloading, string? CurrentRotationKey, string Language, IReadOnlyList<string> Diagnostics);

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ReleaseOutcome LoadPackageSwitchLanguageWithABrokenResourceAndReload()
    {
        using var fixture = new RotationManagerFixture(realLocalization: true);
        var localization = fixture.Localization!;
        // 另一个包在界面语言是英文时把翻译注册上了：它的 zh-cn.json 是坏的，但此刻不会被解析——
        // 正是「包已经加载起来、玩家随后把界面切成中文」的状态。
        localization.RegisterTranslations(OtherBrokenPackage, typeof(ProductionAcceptanceTests).Assembly);
        fixture.InstallPackage("ai");
        fixture.Manager.ReloadAll();
        var loaded = Assert.Single(fixture.Manager.Snapshot.LoadedRotations);
        var context = fixture.CaptureLoadContext(loaded.SessionKey);
        var unloading = false;
        context.Unloading += _ => unloading = true;
        loaded = null!;

        // 玩家把界面切成中文：这一步之后那份坏的 zh-cn 文案才会被解析。
        fixture.SwitchLanguage("zh-CN");
        // 关掉这个会话（重载的第二段会再建一个）：关闭路径要注销翻译表，而注销会重扫所有外部源。
        fixture.Manager.Reload("ai");

        return new(context, () => unloading, fixture.Manager.Snapshot.CurrentRotation?.Key, localization.CurrentLanguage, fixture.RegistryDiagnostics);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static ReleaseOutcome UnloadPackageWhoseTranslationUnregisterThrows(ThrowingUnregisterLocalization localization)
    {
        using var fixture = new RotationManagerFixture(localization);
        fixture.InstallPackage("ai");
        fixture.Manager.ReloadAll();
        var loaded = Assert.Single(fixture.Manager.Snapshot.LoadedRotations);
        var context = fixture.CaptureLoadContext(loaded.SessionKey);
        var unloading = false;
        context.Unloading += _ => unloading = true;
        loaded = null!;
        // 关闭会话 = 走释放闭包：`UnregisterTranslations` 在里面抛，`Unload()` 必须照跑。
        fixture.Manager.Dispose();
        return new(context, () => unloading, null, localization.CurrentLanguage, fixture.RegistryDiagnostics);
    }

    // 故意坏的那份 zh-cn 文案：解析它必须抛，否则上面两条会悄悄失去意义。
    private static void AssertBrokenLocResourceIsActuallyInvalidJson()
    {
        var assembly = typeof(ProductionAcceptanceTests).Assembly;
        var resourceName = Assert.Single(assembly.GetManifestResourceNames(), name => name.EndsWith(BrokenLocResourceSuffix, StringComparison.OrdinalIgnoreCase));
        using var stream = assembly.GetManifestResourceStream(resourceName);
        Assert.NotNull(stream);
        Assert.ThrowsAny<JsonException>(() => JsonDocument.Parse(stream));
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference LoadReloadAndCloseAiPackage()
    {
        using var fixture = new RotationManagerFixture();
        const string folder = "ai";
        fixture.InstallPackage(folder);
        fixture.Manager.ReloadAll();

        var initial = Assert.Single(fixture.Manager.Snapshot.LoadedRotations, rotation =>
            rotation.FolderName == folder && rotation.Identity.RotationId.Value == "ai.bard");
        Assert.True(fixture.Manager.SelectRotationByKey(initial.Key));
        Assert.NotNull(initial.Ui);

        // 生产 snapshot 不公开 ALC；只在测试中经 registry 的真实 callback 短暂取得它，且只保留弱引用。
        var unloadedContext = fixture.CaptureContext(initial.SessionKey);
        var initialKey = initial.SessionKey;
        initial = null!;

        fixture.Manager.Reload(folder);
        var replacement = fixture.Manager.Snapshot.CurrentRotation;
        Assert.NotNull(replacement);
        Assert.Equal(folder, replacement.FolderName);
        Assert.Equal("ai.bard", replacement.Identity.RotationId.Value);
        Assert.NotEqual(initialKey, replacement.SessionKey);
        replacement = null;

        fixture.Manager.Dispose();
        Assert.Null(fixture.Manager.Snapshot.CurrentRotation);
        Assert.Equal(0, fixture.Manager.Snapshot.LoadedFolderCount);
        return unloadedContext;
    }

    private static int ReadCycles()
    {
        var profilePath = Path.Combine(FindRepositoryRoot(), "test", "AEAssist4.CombatRoutine.AcrTests", "Assets", "benchmark-profile.json");
        Assert.True(File.Exists(profilePath));
        using var profile = System.Text.Json.JsonDocument.Parse(File.ReadAllText(profilePath));
        return profile.RootElement.GetProperty("alcCyclesPerFixture").GetInt32();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Initial, WeakReference Reloaded) RunAndReloadProductionPackage(
        string folder,
        string expectedPackageId,
        string expectedRotationId,
        JobId job)
    {
        using var fixture = new ProductionPackageFixture(job);
        fixture.InstallPackage(PackageFor(folder), folder);
        fixture.Manager.ReloadAll();

        var initial = Assert.Single(fixture.Manager.Snapshot.LoadedRotations,
            rotation => rotation.Identity.RotationId == new RotationId(expectedRotationId));
        Assert.Equal(new PackageId(expectedPackageId), initial.Identity.PackageId);
        Assert.Equal(new RotationId(expectedRotationId), initial.Identity.RotationId);
        Assert.Equal(initial.Rotation.Name, initial.DisplayName);
        Assert.True(fixture.Manager.SelectRotationByKey(initial.Key));

        AssertMitigationSupport(initial, job);
        var initialAssembly = fixture.GetCallbackAssembly(initial.SessionKey);
        var contractsName = typeof(IRoutinePackage).Assembly.GetName().Name;
        Assert.Same(typeof(IRoutinePackage).Assembly, Assembly.Load(
            initialAssembly.GetReferencedAssemblies().Single(assembly => assembly.Name == contractsName)));
        var initialContext = new WeakReference(AssemblyLoadContext.GetLoadContext(initialAssembly)!);
        var initialSessionKey = initial.SessionKey;

        fixture.Advance();
        Assert.True(fixture.Source.SampledActions > 0, $"the package catalog for '{folder}' was never sampled");

        initialAssembly = null!;
        initial = null!;

        fixture.Manager.Reload(folder);
        var reloaded = fixture.Manager.Snapshot.CurrentRotation;
        Assert.NotNull(reloaded);
        Assert.Equal(new PackageId(expectedPackageId), reloaded.Identity.PackageId);
        Assert.Equal(new RotationId(expectedRotationId), reloaded.Identity.RotationId);
        Assert.NotEqual(initialSessionKey, reloaded.SessionKey);
        AssertMitigationSupport(reloaded, job);

        var reloadedAssembly = fixture.GetCallbackAssembly(reloaded.SessionKey);
        var reloadedContext = new WeakReference(AssemblyLoadContext.GetLoadContext(reloadedAssembly)!);

        fixture.Advance();
        Assert.True(fixture.Source.SampledActions > 0, $"the reloaded package catalog for '{folder}' was never sampled");

        reloadedAssembly = null!;
        reloaded = null;
        fixture.Manager.Dispose();
        Assert.Null(fixture.Manager.Snapshot.CurrentRotation);
        Assert.Equal(0, fixture.Manager.Snapshot.LoadedFolderCount);
        return (initialContext, reloadedContext);
    }

    private static void AssertMitigationSupport(LoadedRotation loaded, JobId job)
    {
        Assert.True(loaded.Rotation.SupportsMitigation, loaded.FolderName);
        if (job is JobId.Paladin or JobId.Warrior or JobId.DarkKnight or JobId.Gunbreaker)
        {
            Assert.True(loaded.Rotation.SupportsTankBusterMitigation, loaded.FolderName);
            Assert.True(loaded.Rotation.IncludePartyTankBusterTargets, loaded.FolderName);
        }
    }

    private static PackageSessionTests.TestPackage PackageFor(string folder) => folder switch
    {
        "BardAI" => PackageSessionTests.TestPackage.FromAi(),
        "BaseClassAI" => PackageSessionTests.TestPackage.FromBaseClass(),
        "PictomancerAI" => PackageSessionTests.TestPackage.FromPictomancer(),
        "MachinistAI" => PackageSessionTests.TestPackage.FromMachinist(),
        "WhiteMageAI" => PackageSessionTests.TestPackage.FromWhiteMage(),
        "WarriorAI" => PackageSessionTests.TestPackage.FromWarrior(),
        "PaladinAI" => PackageSessionTests.TestPackage.FromPaladin(),
        "DarkKnightAI" => PackageSessionTests.TestPackage.FromDarkKnight(),
        "GunbreakerAI" => PackageSessionTests.TestPackage.FromGunbreaker(),
        "ScholarAI" => PackageSessionTests.TestPackage.FromScholar(),
        "AstrologianAI" => PackageSessionTests.TestPackage.FromAstrologian(),
        "SageAI" => PackageSessionTests.TestPackage.FromSage(),
        "DancerAI" => PackageSessionTests.TestPackage.FromDancer(),
        "BlackMageAI" => PackageSessionTests.TestPackage.FromBlackMage(),
        "SummonerAI" => PackageSessionTests.TestPackage.FromSummoner(),
        "RedMageAI" => PackageSessionTests.TestPackage.FromRedMage(),
        "BlueMageAI" => PackageSessionTests.TestPackage.FromBlueMage(),
        "BeastmasterAI" => PackageSessionTests.TestPackage.FromBeastmaster(),
        "MonkAI" => PackageSessionTests.TestPackage.FromMonk(),
        "DragoonAI" => PackageSessionTests.TestPackage.FromDragoon(),
        "NinjaAI" => PackageSessionTests.TestPackage.FromNinja(),
        "SamuraiAI" => PackageSessionTests.TestPackage.FromSamurai(),
        "ReaperAI" => PackageSessionTests.TestPackage.FromReaper(),
        "ViperAI" => PackageSessionTests.TestPackage.FromViper(),
        _ => throw new ArgumentOutOfRangeException(nameof(folder), folder, "Unknown production package folder."),
    };

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static (WeakReference Context, AttemptId Attempt) RunBuiltAiProductionPath()
    {
        using var fixture = new ProductionPackageFixture();
        fixture.InstallPackage();
        fixture.Manager.ReloadAll();
        var loaded = Assert.Single(fixture.Manager.Snapshot.LoadedRotations);
        Assert.Equal(new PackageId("AEAssist.ACR.BardAI"), loaded.Identity.PackageId);
        Assert.Equal(new RotationId("ai.bard"), loaded.Identity.RotationId);
        Assert.True(fixture.Manager.SelectRotationByKey(loaded.Key));

        var callbackTarget = fixture.GetCallbackTarget(loaded.SessionKey);
        Assert.Same(typeof(IRoutinePackage).Assembly, callbackTarget.GetType().Assembly.GetReferencedAssemblies()
            .Select(Assembly.Load).Single(assembly => assembly.GetName().Name == typeof(IRoutinePackage).Assembly.GetName().Name));
        var context = new WeakReference(AssemblyLoadContext.GetLoadContext(callbackTarget.GetType().Assembly)!);

        fixture.Advance();
        // 采样面真的按包 catalog 配起来了：这是「包通过生产边界跑过一帧」的直接证据。不断言「没有提交」——
        // AI 包在战斗中的第一帧就可能出手，那不是生命周期测试要管的事。
        Assert.True(fixture.Source.SampledActions > 0, "the package catalog was never sampled");

        var attempt = default(AttemptId);
        callbackTarget = null!;
        loaded = null!;
        fixture.Manager.Dispose();
        return (context, attempt);
    }

    private static void CollectUntilUnloaded(WeakReference context)
    {
        var retries = int.TryParse(Environment.GetEnvironmentVariable("AEASSIST_UNLOAD_GC_RETRIES"), out var configured) ? configured : 10;
        for (var attempt = 0; context.IsAlive && attempt < retries; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
    }

    private static string FindRepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "AEAssist.ACR.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException();
    }

    // 时间轴的端到端回归网：真磁盘 JSON → 真 EncounterTimelineLoader → 真 TimelineInterpreter →
    // 经 CombatRoutineService 派发给 AI rotation。它盖的是 `--bard-smoke` 盖不到的一段：那个场景直接调
    // `ApplyMutation` / `Dispatch`，配置目录里也没有时间轴文件，`ResolveActiveTimeline` 永远返回 null。
    [Theory]
    [InlineData(true, "burst.off")]
    [InlineData(false, "burst.on")]
    public void DiskTimelineLoadsPublishesAndDispatchesThroughTheHost(bool burstEnabled, string mutationKey)
    {
        using var fixture = new ProductionPackageFixture();
        fixture.InstallPackage();
        fixture.InstallTimeline("opener", mutationKey: mutationKey);
        fixture.Service.IsBurstEnabled = burstEnabled;
        SelectPackage(fixture);

        for (var frame = 0; frame < 20; frame++)
            fixture.Advance();

        // 加载与挑选：候选被发现、被选中、被发布。
        Assert.Contains("opener", fixture.Service.TimelineCandidates);
        var st = fixture.Service.TimelineStatus;
        Assert.True(
            fixture.Service.ActiveTimelineName == "opener",
            $"Expected ActiveTimelineName='opener', actual='{fixture.Service.ActiveTimelineName}', status={st}.");
        Assert.Equal(burstEnabled, fixture.Service.IsBurstEnabled);
        Assert.True(fixture.Service.Snapshot.LastFrame.BurstDisabled);
        // 执行：轴里拉的热键真的把绑定派发到了设置上。AI 包没有 plan 热键，这里用它真实声明的 DoT 开关
        // 热键（`ai.dot.off`，绑定 `dots.off`）。
        var hotkeyMutation = fixture.UiSession!.Definition.Mutations.Single(item => item.Key == "dots.off");
        Assert.Equal(hotkeyMutation.Value.Bool,
            fixture.UiSession.Snapshot.Settings.Read(hotkeyMutation.SettingKey, SettingValueKind.Bool).Value.Bool);
    }

    [Fact]
    public void BardSuppressionCommandTemporarilyHoldsFrameworkBurst()
    {
        using var fixture = new ProductionPackageFixture();
        fixture.InstallPackage();
        SelectPackage(fixture);
        fixture.Advance();

        Assert.True(fixture.Service.InvokeNamedCommand("SuppressBurst"));
        fixture.Advance();
        Assert.True(fixture.Service.Snapshot.LastFrame.BurstDisabled);
        Assert.True(fixture.Service.IsBurstEnabled);

        fixture.Source.NowMs += 60_000;
        fixture.Advance();
        Assert.False(fixture.Service.Snapshot.LastFrame.BurstDisabled);
    }

    [Fact]
    public void TimelineWithAnUndeclaredReferenceIsRejectedAndTheRotationKeepsRunning()
    {
        using var fixture = new ProductionPackageFixture();
        fixture.InstallPackage();
        fixture.InstallTimeline("broken", mutationKey: "no.such.mutation");
        SelectPackage(fixture);

        for (var frame = 0; frame < 5; frame++)
            fixture.Advance();

        // 文件被列为候选，但引用校验没过 → 不发布，当前无时间轴；职业循环照常跑。
        Assert.Contains("broken", fixture.Service.TimelineCandidates);
        Assert.Null(fixture.Service.ActiveTimelineName);
        Assert.NotEmpty(fixture.Service.Snapshot.Diagnostics);
    }

    [Fact]
    public void AnotherAcrTimelineInTheSameScenarioIsNotACandidate()
    {
        using var fixture = new ProductionPackageFixture();
        fixture.InstallPackage();
        fixture.InstallTimeline("someone-else", acrId: "someone.else", writeEncounter: false);
        SelectPackage(fixture);

        fixture.Advance();

        // acrId 指向别的 rotation 是正常用法，静默跳过——不报错、也不进候选。
        Assert.Empty(fixture.Service.TimelineCandidates);
        Assert.Null(fixture.Service.ActiveTimelineName);
    }

    // 装载并选中 AI rotation——时间轴只在"有当前 rotation"时才会被解析。
    private static void SelectPackage(ProductionPackageFixture fixture)
    {
        fixture.Manager.ReloadAll();
        var loaded = Assert.Single(fixture.Manager.Snapshot.LoadedRotations);
        Assert.True(fixture.Manager.SelectRotationByKey(loaded.Key));
    }

    // 走一条真实的双文件 schema v4 轴：起手设开关 → 拉真实声明过的 DoT 开关热键（`ai.dot.off`）。
    private static string BuildOpenerScript(string mutationKey) => $$"""
        using AEAssist4.CombatRoutine.Contracts;

        namespace TimelineScripts;

        public sealed class OpenerScript : ITimelineJobScript
        {
            public void Configure(ITimelineJobPlan plan)
            {
                plan.Phases("p1");
                plan.OnPhaseEnter("p1").ApplyMutation("{{mutationKey}}");
                plan.OnPhaseEnter("p1").UseHotkey("ai.dot.off");
            }
        }
        """;

    private sealed class ProductionPackageFixture : IDisposable
    {
        private readonly string _root;
        private readonly RotationUiService _ui = new();
        private readonly IFrameworkUpdate _coordinator;

        public ProductionPackageFixture(JobId currentJob = JobId.Bard)
        {
            _root = Path.Combine(Path.GetTempPath(), "AEAssist4.ProductionAi", Guid.NewGuid().ToString("N"));
            var assemblyDirectory = Path.Combine(_root, "bin", "plugin");
            Directory.CreateDirectory(assemblyDirectory);
            var plugin = PluginInterfaceProxy.Create(new FileInfo(Path.Combine(assemblyDirectory, "AEAssist4.dll")), Path.Combine(_root, "config"));
            var configuration = new Configuration();
            configuration.CombatRoutine.IsEnabled = true;
            // 生产验收不测探针：关掉它，免得每条用例都往进程级日志 sink 里写 WORLD 行。
            configuration.Probe.Enabled = false;
            Source = new ProductionSource(currentJob);
            var actions = ActionProxy.Create();
            Actions = (ActionProxy)(object)actions;
            var auras = DispatchProxyStub.Create<IMemApiAura>((method, _) => method.Name == "IsInCombat" ? true : method.Name == "IsBetweenAreas" ? false : DispatchProxyStub.Default(method.ReturnType));
            var client = DispatchProxyStub.Create<IMemApiClient>((method, _) => method.Name == "get_IsDead" ? false : method.Name == "get_CurrentJob" ? (JobId?)currentJob : DispatchProxyStub.Default(method.ReturnType));
            var commands = DispatchProxyStub.Create<ICommandManager>((method, _) => method.Name is "AddHandler" or "RemoveHandler" ? false : DispatchProxyStub.Default(method.ReturnType));
            var chatGui = DispatchProxyStub.Create<IChatGui>((method, _) => DispatchProxyStub.Default(method.ReturnType));
            var toastGui = DispatchProxyStub.Create<IToastGui>((method, _) => DispatchProxyStub.Default(method.ReturnType));
            var timeline = new TimelineInterpreter();
            Timeline = timeline;
            Service = new(actions, auras, client, Source, configuration, plugin, new EncounterTimelineLoader(), new CombatTimelineService(), new WorldProbe(configuration, actions, auras));
            var dispatcher = new BindingDispatcher(Service, _ui);
            Manager = new(Service, client, _ui, new StubLocalization(), plugin, commands, chatGui, toastGui, configuration, HostServices(), timeline);
            var hotkeys = new CombatRoutineHotkeys(_ui, dispatcher, new EmptyInput(), new HotkeyCapture());
            _coordinator = new CombatRoutineFrameCoordinator(Manager, hotkeys, Service, timeline, dispatcher);
        }

        public RotationManager Manager { get; }
        public CombatRoutineService Service { get; }
        public TimelineInterpreter Timeline { get; }
        public IRotationUiSession? UiSession => _ui.Current;
        public ProductionSource Source { get; }
        public ActionProxy Actions { get; private set; } = null!;

        public void InstallPackage()
        {
            // 铺法只有一份：`PackageSessionTests.TestPackage.InstallInto`（入口按目录名命名 + 连子目录复制）。
            // 只 `EnumerateFiles(Root)` 铺顶层会静默漏掉包的其余内容。
            InstallPackage(PackageSessionTests.TestPackage.FromAi(), "BardAI");
        }

        public void InstallPackage(PackageSessionTests.TestPackage package, string folder)
        {
            package.InstallInto(Manager.AcrRootDirectory, folder);
        }

        public void Advance() { Source.NowMs += 10; _coordinator.OnFrameworkUpdate(); }

        // 走真磁盘双文件布局 + 真加载器（schema v4 .encounter.json + .job.json + scripts/*.cs）。
        public void InstallTimeline(string name, string mutationKey = "burst.off", string acrId = "ai.bard", bool writeEncounter = true)
        {
            const string encounterJson = """
                {
                  "schemaVersion": 4,
                  "kind": "encounter",
                  "id": "opener-arena",
                  "title": "Opener Arena",
                  "schedule": {
                    "lengthMs": 60000,
                    "segments": [],
                    "targets": [],
                    "dotBlacklist": [],
                    "events": [],
                    "phaseGraph": { "initialPhaseId": "p1", "phases": [ { "id": "p1" } ] }
                  }
                }
                """;
            if (writeEncounter)
            {
                var encDir = Path.Combine(_root, "config", "Packs", "_official", "timeline", "encounters", "default");
                Directory.CreateDirectory(encDir);
                File.WriteAllText(Path.Combine(encDir, "opener-arena.encounter.json"), encounterJson);
            }

            using var encDoc = JsonDocument.Parse(encounterJson);
            var encHash = TimelineScheduleHash.Of(TimelineScheduleReader.Read(encDoc.RootElement.GetProperty("schedule"), "opener-arena.encounter.json"));

            var jobDir = Path.Combine(_root, "config", "Packs", "_official", "timeline", "jobs", "default", acrId);
            var scriptsDir = Path.Combine(jobDir, "scripts");
            Directory.CreateDirectory(scriptsDir);
            File.WriteAllText(Path.Combine(scriptsDir, "Opener.cs"), BuildOpenerScript(mutationKey));

            var jobJson = $$"""
                {
                  "schemaVersion": 4,
                  "kind": "job",
                  "id": "{{name}}-bard",
                  "acrId": "{{acrId}}",
                  "encounterId": "opener-arena",
                  "encounterHash": "{{encHash}}",
                  "scripts": ["scripts/Opener.cs"]
                }
                """;
            File.WriteAllText(Path.Combine(jobDir, name + ".job.json"), jobJson);
            TimelinePackTestFixture.EnsureIndex(Path.Combine(_root, "config"));
        }

        public Assembly GetCallbackAssembly(PackageSessionKey sessionKey)
        {
            var registry = typeof(RotationManager).GetField("_registry", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Manager)!;
            var callbacks = (System.Collections.IEnumerable)registry.GetType().GetField("_callbacks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(registry)!;
            foreach (var callback in callbacks)
            {
                var cell = callback!.GetType().GetProperty("Value")!.GetValue(callback)!;
                if (!Equals(cell.GetType().GetProperty("Owner")!.GetValue(cell), sessionKey))
                    continue;
                var packageCallback = (Delegate)cell.GetType().GetProperty("Callback")!.GetValue(cell)!;
                return packageCallback.Target?.GetType().Assembly ?? packageCallback.Method.DeclaringType!.Assembly;
            }
            throw new InvalidOperationException("The package did not register callbacks for its session.");
        }

        public object GetCallbackTarget(PackageSessionKey sessionKey)
        {
            var registry = typeof(RotationManager).GetField("_registry", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Manager)!;
            var callbacks = (System.Collections.IEnumerable)registry.GetType().GetField("_callbacks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(registry)!;
            foreach (var callback in callbacks)
            {
                var cell = callback!.GetType().GetProperty("Value")!.GetValue(callback)!;
                // 只按 session 取任意一条回调：AI 包不注册 `ExecutionEvent`（那是手写包的形状），但每条回调的
                // 委托目标都定义在包程序集里，拿它问 ALC 同样成立。
                if (Equals(cell.GetType().GetProperty("Owner")!.GetValue(cell), sessionKey))
                    return ((Delegate)cell.GetType().GetProperty("Callback")!.GetValue(cell)!).Target!;
            }
            throw new InvalidOperationException("The package did not register callbacks for its session.");
        }

        public void Dispose()
        {
            Manager.Dispose();
            try { Directory.Delete(_root, true); } catch (UnauthorizedAccessException) { }
        }
    }

    // 伪造的帧来源：一个战斗中、单目标、满级指定职业的静态世界。不按场景分叉——生产验收要验的是宿主边界
    // （catalog 采样 → resolver → 提交 → target 锁定），包的决策规则由各包自己的测试钉。
    private sealed class ProductionSource(JobId job = JobId.Bard) : ICombatFrameSnapshotSource
    {
        public int SampledActions { get; private set; }
        public long NowMs { get; set; } = 100;
        public List<CombatEvent> Events { get; } = [];
        public long MonotonicTimeMs => NowMs;
        public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, 1, 1);
        // 位置给真值而不是 default：`PositionYalms` 是可空的，传 default 得到的是 null（"位置读不到"）。
        public PlayerSnapshot? ReadPlayer() => new(1, job, 100, System.Numerics.Vector3.Zero, 0, 100u, 100, 10_000, 10_000, false, false, null, null, false, true, 7);
        public bool TryReadCurrentTarget(out CurrentTargetSnapshot target) { target = new(7); return true; }
        public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count)
        {
            destination[0] = new(1, 1, CombatEntityCategory.Friendly, System.Numerics.Vector3.Zero, 0, 0, null, null, null, null, true, false, false, null, null, null, null, null, null);
            // 目标放在玩家正前方 2.5 yalms，兼顾近战与远程攻击距离。玩家在原点、朝向 0（+Z），两者不能重合。
            destination[1] = Hostile(7, new(0, 0, 2.5f));
            count = 2;
            return true;
        }
        public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) { count = 0; return true; }
        public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count)
        {
            count = 0;
            destination[count++] = new(7, 1200, 1, 20_000, 0);
            destination[count++] = new(7, 1201, 1, 20_000, 0);
            return true;
        }
        public bool TryReadGauge(out JobGaugePayload gauge)
        {
            gauge = job switch
            {
                JobId.Machinist => new(JobGaugeKind.Machinist, 1, null) { Machinist = new(50, 50, false, false, 0, 0, 0) },
                JobId.WhiteMage => new(JobGaugeKind.WhiteMage, 1, null) { WhiteMage = new(2, 0, 10_000) },
                JobId.Warrior => new(JobGaugeKind.Warrior, 1, null) { Warrior = new(50) },
                _ => new(JobGaugeKind.Bard, 1, new BardGauge(BardSong.None, 0, 0, 0, BardCoda.None, BardCoda.None, BardCoda.None)),
            };
            return true;
        }
        public bool TryReadEncounter(out EncounterSnapshot encounter) { encounter = new(true, 10_000, null, 1, 1, DutyState.InProgress, 1, false, true, false, 100); return true; }
        public bool TryCopyActionStates(ReadOnlySpan<ActionSamplerEntry> entries, Span<ActionStateSnapshot> destination, out int count)
        {
            SampledActions = count = entries.Length;
            for (var index = 0; index < count; index++)
            {
                var entry = entries[index];
                destination[index] = new(entry.Key, Availability.Available, entry.CanonicalId, entry.CanonicalId, true, true, 0, 0, 1, 1, 0, 0, 0, 0, 25, (ActionTargetCompatibility)entry.TargetCompatibility);
            }
            return true;
        }
        public bool TryReadUserTargetObservation(out UserTargetObservation observation) { observation = new(TargetObservationOrigin.User, 7, CombatEntityCategory.Hostile, NowMs); return true; }
        public int CopyEvents(long startExclusiveMs, long endInclusiveMs, Span<CombatEvent> destination, out EventLoss loss) { loss = new(EventLossKind.Complete, null); Events.CopyTo(destination); var count = Events.Count; Events.Clear(); return count; }
        public bool TryReadLiveEntity(ulong objectId, out EntitySnapshot entity)
        {
            if (objectId == 1) { entity = new(1, 1, CombatEntityCategory.Friendly, default, 0, 0, null, null, null, null, true, false, false, null, null, null, null, null, null); return true; }
            entity = Hostile(7, default);
            return objectId == 7;
        }
        private static EntitySnapshot Hostile(ulong id, System.Numerics.Vector3? position) => new(id, 1, CombatEntityCategory.Hostile, position, 1, 0, null, null, null, null, true, true, false, null, null, null, null, null, null);
    }
    private sealed class EmptyInput : ICombatHotkeyInput { public HostInputState Capture(bool isPaused, bool inCombat) => new(true, false, isPaused, inCombat, new HashSet<int>(), false, false, false); }

    private class ActionProxy : DispatchProxy
    {
        public int Requests { get; private set; }
        public static IMemApiAction Create() => Create<IMemApiAction, ActionProxy>();
        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            "get_AnimationLock" => 0f,
            "GetRemainingGCDMs" => 0f,
            "GetGCDDurationMs" => 2500f,
            "CurrentCastingActionId" => 0u,
            // 显式列出而不是靠 Default 兜底：未列出成员会静默返回 default，测试照过但语义是假的。
            "GetCastTimeMs" => 0L,
            "GetNextChargeMs" => 0f,
            // 这个代理不模拟游戏的动作序号，所以来源整体不可用——照实说，不谎报"这帧没有动作"。
            "ReadActionSequence" => ActionSequenceRead.Unavailable,
            "CheckActionChange" => args![0],
            "IsUnlocked" or "IsLevelEnough" or "IsReady" or "IsActionOffCooldown" or "IsResourceSufficient" => true,
            "CheckActionRange" => AEAssist4.Framework.MemApi.ActionRangeCheck.Ok,
            "TryUseAction" => RecordRequest(),
            _ => DispatchProxyStub.Default(method.ReturnType)
        };
        private ActionUseResult RecordRequest() { Requests++; return ActionUseResult.Success; }
    }

    [Fact]
    public void ManualChoicesSurviveJobSwitchAndHostRestart()
    {
        using var original = new RotationManagerFixture { CurrentJob = JobId.Machinist };
        InstallMachinistAndReaperPackages(original);
        var machinistChoice = Assert.Single(original.Manager.Snapshot.LoadedRotations,
            rotation => rotation.FolderName == "Shared");
        var reaperChoice = Assert.Single(original.Manager.Snapshot.LoadedRotations,
            rotation => rotation.FolderName == "ReaperAI");
        Assert.Equal("MachinistAI", original.Manager.Snapshot.CurrentRotation?.FolderName);
        Assert.True(original.Manager.SelectRotationByKey(machinistChoice.Key));
        Assert.Equal(1, original.Plugin.SaveCount);

        original.CurrentJob = JobId.Reaper;
        original.Manager.ProcessFrameRequests();
        Assert.Equal(1, original.Plugin.SaveCount);
        Assert.True(original.Manager.SelectRotationByKey(reaperChoice.Key));
        Assert.Equal(reaperChoice.Key, original.Manager.Snapshot.CurrentRotation?.Key);
        Assert.Equal(2, original.Plugin.SaveCount);
        var saved = original.Plugin.SavedCombatRoutine;
        Assert.NotNull(saved);
        var wrongJob = Assert.Single(original.Manager.Snapshot.LoadedRotations,
            rotation => rotation.FolderName == "MachinistAI");
        Assert.False(original.Manager.SelectRotationByKey(wrongJob.Key));
        Assert.Equal(reaperChoice.Key, original.Manager.Snapshot.CurrentRotation?.Key);
        Assert.Equal(2, original.Plugin.SaveCount);

        original.CurrentJob = JobId.Machinist;
        original.Manager.ProcessFrameRequests();
        Assert.Equal(machinistChoice.Key, original.Manager.Snapshot.CurrentRotation?.Key);
        Assert.Equal(2, original.Plugin.SaveCount);
        original.Manager.Dispose();

        var settings = JsonSerializer.Deserialize<CombatRoutineSettings>(saved);
        Assert.NotNull(settings);
        Assert.Equal(machinistChoice.Key, settings.SelectedRotationKeysByJob[JobId.Machinist]);
        Assert.Equal(reaperChoice.Key, settings.SelectedRotationKeysByJob[JobId.Reaper]);
        using var restarted = new RotationManagerFixture(settings: settings) { CurrentJob = JobId.Machinist };
        InstallMachinistAndReaperPackages(restarted);
        Assert.Equal(machinistChoice.Key, restarted.Manager.Snapshot.CurrentRotation?.Key);
        restarted.CurrentJob = JobId.Reaper;
        restarted.Manager.ProcessFrameRequests();
        Assert.Equal(reaperChoice.Key, restarted.Manager.Snapshot.CurrentRotation?.Key);
        Assert.Equal(0, restarted.Plugin.SaveCount);
    }

    [Fact]
    public void ReloadKeepsCompatibleActiveRotationAheadOfLegacyKeyForAnUnconfiguredJob()
    {
        using var fixture = new RotationManagerFixture { CurrentJob = JobId.Machinist };
        InstallMachinistAndReaperPackages(fixture);
        var shared = Assert.Single(fixture.Manager.Snapshot.LoadedRotations, r => r.FolderName == "Shared");
        var reaper = Assert.Single(fixture.Manager.Snapshot.LoadedRotations, r => r.FolderName == "ReaperAI");
        var settings = fixture.Configuration.CombatRoutine;
        settings.SelectedRotationKey = reaper.Key;
        Assert.True(fixture.Manager.SelectRotationByKey(shared.Key));

        fixture.CurrentJob = JobId.Reaper;
        fixture.Manager.ProcessFrameRequests();
        Assert.Equal(shared.Key, fixture.Manager.Snapshot.CurrentRotation?.Key);
        fixture.Manager.ReloadAll();

        Assert.Equal(shared.Key, fixture.Manager.Snapshot.CurrentRotation?.Key);
        Assert.DoesNotContain(JobId.Reaper, settings.SelectedRotationKeysByJob.Keys);
        Assert.Equal(reaper.Key, settings.SelectedRotationKey);
    }

    [Fact]
    public void LegacyPreferenceIsUsedUntilTheJobHasItsOwnChoice()
    {
        using var fixture = new RotationManagerFixture();
        fixture.InstallPackage("BardAI");
        fixture.InstallLifecycleFaultPackage("Legacy");
        var settings = fixture.Configuration.CombatRoutine;
        settings.SelectedRotationKey = new RotationIdentity(new LifecycleFaultPackage().PackageId,
            new RotationId(LifecycleFaultPackage.RotationIdValue)).ToString();

        fixture.Manager.ReloadAll();
        Assert.Equal("Legacy", fixture.Manager.Snapshot.CurrentRotation?.FolderName);
        Assert.Empty(settings.SelectedRotationKeysByJob);
        Assert.Equal(0, fixture.Plugin.SaveCount);

        var official = Assert.Single(fixture.Manager.Snapshot.LoadedRotations, r => r.FolderName == "BardAI");
        Assert.True(fixture.Manager.SelectRotationByKey(official.Key));
        fixture.Manager.ReloadAll();
        Assert.Equal(official.Key, fixture.Manager.Snapshot.CurrentRotation?.Key);
        Assert.Equal(1, fixture.Plugin.SaveCount);
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void ReloadRestoresMissingPreferenceUnlessFallbackWasConfirmed(bool confirmFallback, bool reloadAll)
    {
        using var fixture = new RotationManagerFixture();
        fixture.InstallPackage("BardAI");
        fixture.InstallLifecycleFaultPackage("Lifecycle");
        fixture.Manager.ReloadAll();
        var fallback = Assert.IsType<LoadedRotation>(fixture.Manager.Snapshot.CurrentRotation);
        var preferred = Assert.Single(fixture.Manager.Snapshot.LoadedRotations, rotation => rotation.Key != fallback.Key);
        Assert.True(fixture.Manager.SelectRotationByKey(preferred.Key));
        var saveCount = fixture.Plugin.SaveCount;

        // 模拟这一轮扫描只找到备用包，下一次重载时偏好包恢复。
        fixture.Manager.ReloadAll([Path.Combine(fixture.Manager.AcrRootDirectory, fallback.FolderName)]);
        Assert.Equal(fallback.Key, fixture.Manager.Snapshot.CurrentRotation?.Key);
        Assert.Equal(saveCount, fixture.Plugin.SaveCount);

        if (confirmFallback)
        {
            Assert.True(fixture.Manager.SelectRotationByKey(fallback.Key));
            Assert.Equal(saveCount + 1, fixture.Plugin.SaveCount);
        }

        if (reloadAll)
            fixture.Manager.ReloadAll();
        else
            fixture.Manager.Reload(preferred.FolderName);

        Assert.Equal(confirmFallback ? fallback.Key : preferred.Key, fixture.Manager.Snapshot.CurrentRotation?.Key);
        Assert.Equal(saveCount + (confirmFallback ? 1 : 0), fixture.Plugin.SaveCount);
    }

    private static void InstallMachinistAndReaperPackages(RotationManagerFixture fixture)
    {
        fixture.InstallLifecycleFaultPackage("Shared");
        PackageSessionTests.TestPackage.FromMachinist().InstallInto(fixture.Manager.AcrRootDirectory, "MachinistAI");
        PackageSessionTests.TestPackage.FromReaper().InstallInto(fixture.Manager.AcrRootDirectory, "ReaperAI");
        fixture.Manager.ReloadAll();
    }

    private sealed class RotationManagerFixture : IDisposable
    {
        private readonly string _assemblyDirectory;
        private readonly ICombatRoutineService _combatRoutine;

        // localization 与 realLocalization 二选一：前者塞自定义替身（要让某一步抛时用），后者装真的
        // `LocalizationService`（坏文案那条链只在真实现里）。
        public RotationManagerFixture(ILocalization? localization = null, bool realLocalization = false,
            CombatRoutineSettings? settings = null)
        {
            Root = Path.Combine(Path.GetTempPath(), "AEAssist4.RotationManagerTests", Guid.NewGuid().ToString("N"));
            _assemblyDirectory = Path.Combine(Root, "bin", "plugin");
            Directory.CreateDirectory(_assemblyDirectory);
            _combatRoutine = CreateCombatRoutineHost();
            PluginInterface = PluginInterfaceProxy.Create(new FileInfo(Path.Combine(_assemblyDirectory, "AEAssist4.dll")), Path.Combine(Root, "config"));
            // 同一个实例的两种静态类型：接口给宿主用，具体类型给「抬语言切换」用（生成的代理实例派生于
            // `PluginInterfaceProxy`，转回来就是它自己）。
            Plugin = (PluginInterfaceProxy)(object)PluginInterface;
            var commands = DispatchProxyStub.Create<ICommandManager>((method, _) => method.Name is "AddHandler" or "RemoveHandler" ? false : DispatchProxyStub.Default(method.ReturnType));
            var chatGui = DispatchProxyStub.Create<IChatGui>((method, _) => DispatchProxyStub.Default(method.ReturnType));
            var toastGui = DispatchProxyStub.Create<IToastGui>((method, _) => DispatchProxyStub.Default(method.ReturnType));
            // 登录和职业分开控制，区分登出与切图期间暂时取不到角色。
            var client = DispatchProxyStub.Create<IMemApiClient>((method, _) => method.Name switch
            {
                "get_IsLoggedIn" => IsLoggedIn,
                "get_CurrentJob" => CurrentJob,
                _ => DispatchProxyStub.Default(method.ReturnType),
            });
            if (realLocalization)
            {
                Dispatcher = new FrameworkDispatcher();
                Dispatcher.MarkFrameworkThread();       // `Post` 的前提
                // `LocalizationService` 只读宿主的 PluginInterface（UiLanguage + LanguageChanged），用一个只答
                // 这一项的宿主替身即可。
                var host = DispatchProxyStub.Create<IDalamudHost>((method, _) => method.Name == "get_PluginInterface" ? PluginInterface : DispatchProxyStub.Default(method.ReturnType));
                Localization = new LocalizationService(host, Dispatcher);
            }
            if (settings is not null)
                Configuration.CombatRoutine = settings;
            Manager = new RotationManager(_combatRoutine, client, Ui, Localization ?? localization ?? new StubLocalization(), PluginInterface, commands, chatGui, toastGui, Configuration, HostServices(), new TimelineInterpreter());
        }

        public string Root { get; }
        public IDalamudPluginInterface PluginInterface { get; }
        public PluginInterfaceProxy Plugin { get; }
        public RotationManager Manager { get; }
        public Configuration Configuration { get; } = new();
        public FrameworkDispatcher? Dispatcher { get; }
        public LocalizationService? Localization { get; }
        public RotationUiService Ui { get; } = new();
        public bool IsLoggedIn { get; set; } = true;
        public JobId? CurrentJob { get; set; } = JobId.Bard;

        // 语言切换在线上由 Dalamud 抬事件、`LocalizationService` 投递到框架线程、每帧排空。这里点事件 +
        // 当场排空一次，等价于「下一帧到了」；投递出去的回调抛异常时由排空方接住并记 Error，不冒泡到调用方。
        public void SwitchLanguage(string language) { Plugin.SwitchLanguage(language); Dispatcher?.OnFrameworkUpdate(); }

        public void InstallPackage(string folder)
        {
            // 铺法只有一份：`PackageSessionTests.TestPackage`（入口按目录名命名 + 子目录，见 `InstallInto`）。
            PackageSessionTests.TestPackage.FromAi().InstallInto(Manager.AcrRootDirectory, folder);
        }

        // 铺「作者生命周期会抛」的那份包：入口程序集是测试程序集按目录名铺过去的那一份，理由与两条约束写在
        // `LifecycleFaultPackage` 上（本程序集里只能有它一个 `IRoutinePackage`）。这条约束在这里显式验一次——
        // 宿主的判据在碰任何包代码之前就抛 `InvalidEntry`，那句话指不到「谁多了一个假包」。
        public void InstallLifecycleFaultPackage(string folder)
        {
            LifecycleFaultPackageConstraint.EnsureSingleImplementation();
            PackageSessionTests.TestPackage.FromThisTestAssembly().InstallEntryAssemblyOnlyInto(Manager.AcrRootDirectory, folder);
        }

        public WeakReference CaptureContext(PackageSessionKey sessionKey) => new(CaptureLoadContext(sessionKey));

        // 注册表自己记的诊断（`CloseReleaseFailed` / `CloseCleanupFailed` / …）：断言释放闭包有没有把异常
        // 漏到注册表那层。
        public IReadOnlyList<string> RegistryDiagnostics =>
            ((PackageInvocationRegistry)typeof(RotationManager).GetField("_registry", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Manager)!).Diagnostics;

        public PackageAssemblyLoadContext CaptureLoadContext(PackageSessionKey sessionKey)
        {
            var context = AssemblyLoadContext.GetLoadContext(GetCallbackAssembly(sessionKey));
            return Assert.IsType<PackageAssemblyLoadContext>(context);
        }

        // 拿这个 session 第一个回调的定义程序集去问 ALC，才能回答「包代码跑在哪一份程序集里」。取法是
        // 「委托目标类型所在的程序集，静态方法退回声明类型所在的程序集」——包回调是静态 lambda，两种取法在
        // 真包与 `LifecycleFaultPackage` 上都指向入口程序集。（`Assembly.Location` 不能当判据：流加载的包入口是空串。）
        public Assembly GetCallbackAssembly(PackageSessionKey sessionKey)
        {
            var registry = typeof(RotationManager).GetField("_registry", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(Manager)!;
            var callbacks = (System.Collections.IEnumerable)registry.GetType().GetField("_callbacks", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(registry)!;
            foreach (var callback in callbacks)
            {
                var cell = callback!.GetType().GetProperty("Value")!.GetValue(callback)!;
                var cellType = cell.GetType();
                if (!Equals(cellType.GetProperty("Owner")!.GetValue(cell), sessionKey))
                    continue;

                var packageCallback = (Delegate)cellType.GetProperty("Callback")!.GetValue(cell)!;
                return packageCallback.Target?.GetType().Assembly ?? packageCallback.Method.DeclaringType!.Assembly;
            }

            throw new InvalidOperationException("The loaded package did not register callbacks for its session.");
        }

        public void Dispose()
        {
            Manager.Dispose();
            // 真实现时它订阅了 Dalamud 的语言切换事件，退订由它自己负责。
            Localization?.Dispose();
            var retries = int.TryParse(Environment.GetEnvironmentVariable("AEASSIST_UNLOAD_GC_RETRIES"), out var configured) ? configured : 10;
            for (var attempt = 0; ; attempt++)
            {
                try
                {
                    Directory.Delete(Root, true);
                    return;
                }
                catch (UnauthorizedAccessException) when (attempt < retries)
                {
                    GC.Collect();
                    GC.WaitForPendingFinalizers();
                    GC.Collect();
                }
                catch (UnauthorizedAccessException)
                {
                    // 测试栈帧可能短暂保留 package 类型；临时目录留给系统清理，不把文件锁当生命周期失败。
                    return;
                }
            }
        }

        private static ICombatRoutineService CreateCombatRoutineHost()
        {
            var service = (CombatRoutineService)RuntimeHelpers.GetUninitializedObject(typeof(CombatRoutineService));
            typeof(CombatRoutineService).GetField("_execution", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(service, new CombatScheduler());
            // `_frames` 也得补上：`GetUninitializedObject` 不跑字段初始化器，而这个 `readonly` 字段默认是
            // null。`ICombatRoutineHost.SetCurrentRotation` 会调 `_frames.ConfigureActions(...)` 把包的动作目录
            // 冻进采样计划，于是走到卸载/换 rotation 就会在 `Dispose` 的 `SetCurrentRotation(null)` 上 NRE——
            // 症状是 15 条本类测试一起红、栈顶停在与断言毫无关系的行上。生产里它在构造函数里建，所以夹具
            // 「补一个真发布者」是补齐构造，不是迁就实现细节。
            typeof(CombatRoutineService).GetField("_frames", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(service, new CombatFramePublisher(new SilentSnapshotSource(), new TargetMemory()));
            // 同一类缺口：`ResetGates` 在换 rotation / 卸载时会读这两份会话状态，不补就是 `Dispose` 上的 NRE。
            typeof(CombatRoutineService).GetField("_rejections", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(service, new TargetRejectionMemory());
            typeof(CombatRoutineService).GetField("_targetAdmissionLog", BindingFlags.Instance | BindingFlags.NonPublic)!
                .SetValue(service, new TargetSelectionLog());
            return service;
        }

        // 只为让 `SetCurrentRotation` 能调 `ConfigureActions`：一帧都不采，每个 `TryCopy*` 都答「没有」。
        private sealed class SilentSnapshotSource : ICombatFrameSnapshotSource
        {
            public long MonotonicTimeMs => 0;
            public CombatFrameHeader ReadHeader(long sampledAtMs) => new(sampledAtMs, 1, 1);
            public PlayerSnapshot? ReadPlayer() => null;
            public bool TryCopyEntities(Span<EntitySnapshot> destination, out int count) { count = 0; return false; }
            public bool TryCopyParty(Span<PartyMemberSnapshot> destination, out int count) { count = 0; return false; }
            public bool TryCopyStatuses(Span<StatusSnapshot> destination, out int count) { count = 0; return false; }
            public int CopyEvents(long windowStartMs, long windowEndMs, Span<CombatEvent> destination, out EventLoss loss) { loss = default; return 0; }
        }
    }

    private class PluginInterfaceProxy : DispatchProxy
    {
        private FileInfo _assemblyLocation = null!;
        private string _configurationDirectory = null!;
        private readonly List<IDalamudPluginInterface.LanguageChangedDelegate> _languageChanged = [];
        private string _uiLanguage = "en";

        public string? SavedCombatRoutine { get; private set; }
        public int SaveCount { get; private set; }

        // 返回接口（宿主各处都要它）；要抬语言切换的调用方再转回本类型——`Create<T,TProxy>()` 的生成实例
        // 派生于本类，`(PluginInterfaceProxy)(object)…` 就是同一个对象。
        public static IDalamudPluginInterface Create(FileInfo assemblyLocation, string configurationDirectory)
        {
            Directory.CreateDirectory(configurationDirectory);
            var proxy = Create<IDalamudPluginInterface, PluginInterfaceProxy>();
            ((PluginInterfaceProxy)(object)proxy).Configure(assemblyLocation, configurationDirectory);
            return proxy;
        }

        // 抬起一次语言切换：线上是 Dalamud 在界面语言变化时抬的，测试里没有 Dalamud，只有这个入口。
        public void SwitchLanguage(string language)
        {
            _uiLanguage = language;
            foreach (var handler in _languageChanged.ToArray())
                handler(language);
        }

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            return targetMethod!.Name switch
            {
                "get_AssemblyLocation" => _assemblyLocation,
                "GetPluginConfigDirectory" => _configurationDirectory,
                "SavePluginConfig" => Save(args![0]),
                "get_UiLanguage" => _uiLanguage,
                "add_LanguageChanged" => AddLanguageChanged(args![0]),
                "remove_LanguageChanged" => RemoveLanguageChanged(args![0]),
                _ => throw new NotSupportedException(targetMethod.Name)
            };
        }

        private object? Save(object? configuration)
        {
            if (configuration is Configuration saved)
            {
                SavedCombatRoutine = JsonSerializer.Serialize(saved.CombatRoutine);
                SaveCount++;
            }
            return null;
        }

        private object? AddLanguageChanged(object? handler)
        {
            if (handler is IDalamudPluginInterface.LanguageChangedDelegate typed)
                _languageChanged.Add(typed);
            return null;
        }

        private object? RemoveLanguageChanged(object? handler)
        {
            if (handler is IDalamudPluginInterface.LanguageChangedDelegate typed)
                _languageChanged.Remove(typed);
            return null;
        }

        private void Configure(FileInfo assemblyLocation, string configurationDirectory)
        {
            _assemblyLocation = assemblyLocation;
            _configurationDirectory = configurationDirectory;
        }
    }

    // 强制让释放闭包中间那一步失败：注销翻译表抛异常。注册照常成功，否则包根本加载不起来。
    private sealed class ThrowingUnregisterLocalization : ILocalization
    {
        public int UnregisterCalls { get; private set; }
        public string CurrentLanguage => "en";
        public event Action? LanguageChanged { add { } remove { } }
        public string Translate(string key, params object?[] args) => key;
        public void RegisterTranslations(string sourceId, System.Reflection.Assembly assembly) { }
        public void Reload() { }
        public void UnregisterTranslations(string sourceId)
        {
            UnregisterCalls++;
            throw new InvalidOperationException("translation unregister failed on purpose");
        }
    }

    // 日志观测点：`CoreLogger` 的 Dalamud 双写目标是唯一能在进程内看到日志原文的缝。它是静态字段（全进程
    // 一份），别的测试类打进来的行也会落在这里，所以断言只认本条消息独有的字面量；用完不还原，下一个装上它
    // 的人会替换掉它。录制器在 `Fixtures/RecordingPluginLog.cs`。
}
