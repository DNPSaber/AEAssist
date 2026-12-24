using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Jobs;
using System.Reflection;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

// Package 会话、回调注册表、可回收 ALC 与 catalog 冻结行为的测试。
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class PackageSessionTests
{
    [Fact]
    public void FolderNamedAiPackageLoadsWithoutManifestAndSharesContracts()
    {
        var loaded = LoadAndUnloadAiPackage();

        CollectUntilUnloaded(loaded.Context);
        Assert.False(loaded.Context.IsAlive);
    }

    [Fact]
    public void PackageLoadContextSharesContractsAndDefersRuntimeAssemblies()
    {
        var package = TestPackage.FromAi();
        var context = new PackageAssemblyLoadContext(package.EntryAssemblyPath, PackageSessionKey.Create("test"));
        try
        {
            Assert.Same(typeof(IRoutinePackage).Assembly, context.ResolveManagedAssembly(typeof(IRoutinePackage).Assembly.GetName()));
            Assert.Same(typeof(JobCatalog).Assembly, context.ResolveManagedAssembly(typeof(JobCatalog).Assembly.GetName()));
            Assert.Null(context.ResolveManagedAssembly(new AssemblyName("System.Collections")));
            Assert.Null(context.ResolveManagedAssembly(new AssemblyName("Microsoft.Extensions.DependencyInjection")));
            Assert.Null(context.ResolveManagedAssembly(new AssemblyName("netstandard")));
            Assert.Null(context.ResolveManagedAssembly(new AssemblyName("mscorlib")));
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void PackageLoadsItsOwnCommonLibraryWhenAnotherCopyIsAlreadyLoaded()
    {
        var existing = typeof(AEAssist4.ACR.Common.TargetQuery).Assembly;
        using var directory = new TemporaryDirectory();
        TestPackage.FromAi().InstallInto(directory.Path, "BardAI");
        var entryPath = Path.Combine(directory.Path, "BardAI", "BardAI.dll");
        var context = new PackageAssemblyLoadContext(entryPath, PackageSessionKey.Create("private-common"));
        try
        {
            var dependency = context.LoadFromAssemblyName(existing.GetName());

            Assert.NotSame(existing, dependency);
            Assert.Same(context, System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(dependency));
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void APrivateManagedAssemblyCanBeRebuiltWhileItsPackageIsLoaded()
    {
        using var directory = new TemporaryDirectory();
        var package = TestPackage.FromAi();
        package.InstallInto(directory.Path, "BardAI");
        var entryPath = Path.Combine(directory.Path, "BardAI", "BardAI.dll");
        var probePath = Path.Combine(directory.Path, "BardAI", "probe.dll");
        File.Copy(entryPath, probePath);
        var context = new PackageAssemblyLoadContext(probePath, PackageSessionKey.Create("dependency-lock"));
        try
        {
            var resolved = context.ResolveManagedAssembly(new AssemblyName("BardAI"));
            Assert.NotNull(resolved);
            Assert.Same(context, System.Runtime.Loader.AssemblyLoadContext.GetLoadContext(resolved));

            using var handle = new FileStream(entryPath, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
            Assert.True(handle.Length > 0);
        }
        finally
        {
            context.Unload();
        }
    }

    [Fact]
    public void RegistryValidatesSessionAndKindMapsExceptionsAndDefersReentrantClose()
    {
        var registry = new PackageInvocationRegistry();
        var session = PackageSessionKey.Create("test");
        var releases = 0;
        registry.RegisterSession(session, () => releases++);
        CallbackId id = default;
        id = registry.Register(session, PackageCallbackKind.Resolve, (Func<int>)(() => { registry.Close(session); return 7; }));
        Assert.False(registry.Invoke(id, PackageSessionKey.Create("test"), PackageCallbackKind.Resolve, callback => ((Func<int>)callback)()).Succeeded);
        Assert.False(registry.Invoke(id, session, PackageCallbackKind.Enter, callback => ((Func<int>)callback)()).Succeeded);
        var result = registry.Invoke(id, session, PackageCallbackKind.Resolve, callback => ((Func<int>)callback)());
        Assert.True(result.Succeeded);
        Assert.Equal(7, result.Value);
        Assert.Equal(1, releases);
        Assert.Equal(0, registry.CallbackCount);
        registry.Close(session);
        Assert.Equal(1, releases);

        var throwingSession = PackageSessionKey.Create("test");
        registry.RegisterSession(throwingSession, () => { });
        var throwing = registry.Register(throwingSession, PackageCallbackKind.Enter, (Action)(() => throw new PackageException()));
        var failure = registry.Invoke<object?>(throwing, throwingSession, PackageCallbackKind.Enter, callback => { ((Action)callback)(); return null; });
        Assert.Equal(PackageResultReason.CallbackFailed, failure.Reason);
        registry.Close(throwingSession);
    }

    [Fact]
    public void RegistryCloseOrdersRevokeDrainCleanupAndRelease()
    {
        var registry = new PackageInvocationRegistry();
        var session = PackageSessionKey.Create("test");
        var phases = new List<string>();
        registry.RegisterSession(session, () => phases.Add("release"));
        CallbackId callback = default;
        callback = registry.Register(session, PackageCallbackKind.Resolve, (Action)(() =>
        {
            phases.Add("callback");
            registry.Close(session, () => phases.Add("cleanup-exit"));
            Assert.Null(registry.TryAcquire(callback, session, PackageCallbackKind.Resolve));
            phases.Add("return");
        }));

        Assert.True(registry.Invoke<object?>(callback, session, PackageCallbackKind.Resolve, value => { ((Action)value)(); return null; }).Succeeded);
        Assert.Equal(["callback", "return", "cleanup-exit", "release"], phases);
        Assert.Equal(0, registry.SessionCount);
        Assert.Equal(0, registry.CallbackCount);
    }

    [Fact]
    public void RegistryCloseAllowsOnlyExitKindDuringCleanupThenReleasesCallbacks()
    {
        var registry = new PackageInvocationRegistry();
        var session = PackageSessionKey.Create("test");
        var phases = new List<string>();
        registry.RegisterSession(session, () => phases.Add("release"));
        var resolve = registry.Register(session, PackageCallbackKind.Resolve, (Action)(() => phases.Add("resolve")));
        var exit = registry.Register(session, PackageCallbackKind.Exit, (Action)(() => phases.Add("exit")));
        // 关闭窗口放行的只有 Exit 这一类：Enter/Update 与普通回调一样被拒。
        // 分成独立类之后它们各占一个 cell；共用同一个 cell 时这两条会被误放行——这是必须收住的洞。
        var enter = registry.Register(session, PackageCallbackKind.Enter, (Action)(() => phases.Add("enter")));
        var update = registry.Register(session, PackageCallbackKind.Update, (Action)(() => phases.Add("update")));

        registry.Close(session, () =>
        {
            Assert.Null(registry.TryAcquire(resolve, session, PackageCallbackKind.Resolve));
            Assert.Null(registry.TryAcquire(enter, session, PackageCallbackKind.Enter));
            Assert.Null(registry.TryAcquire(update, session, PackageCallbackKind.Update));
            var exitResult = registry.Invoke<object?>(exit, session, PackageCallbackKind.Exit, callback => { ((Action)callback)(); return null; });
            Assert.True(exitResult.Succeeded);
            phases.Add("cleanup");
        });

        Assert.Equal(["exit", "cleanup", "release"], phases);
        Assert.Equal(0, registry.CallbackCount);
        Assert.Equal(0, registry.SessionCount);
        Assert.Equal(default, registry.RootCount);
    }

    [Fact]
    public void RegistryAllowsReusedDelegateUnderDistinctDeclarationCallbacks()
    {
        var registry = new PackageInvocationRegistry();
        var session = PackageSessionKey.Create("test");
        registry.RegisterSession(session, () => { });
        Func<int> callback = () => 9;
        var first = registry.Register(session, PackageCallbackKind.Resolve, callback);
        var second = registry.Register(session, PackageCallbackKind.Resolve, callback);

        Assert.NotEqual(first, second);
        Assert.Equal(9, registry.Invoke(first, session, PackageCallbackKind.Resolve, value => ((Func<int>)value)()).Value);
        Assert.Equal(9, registry.Invoke(second, session, PackageCallbackKind.Resolve, value => ((Func<int>)value)()).Value);
        registry.Close(session);
    }

    [Fact]
    public void RegistryCloseIsIdempotentAndReleaseRunsWhenCleanupThrows()
    {
        var registry = new PackageInvocationRegistry();
        var session = PackageSessionKey.Create("test");
        var releases = 0;
        registry.RegisterSession(session, () => releases++);
        registry.Close(session, () => throw new PackageException());
        registry.Close(session);

        Assert.Equal(1, releases);
        Assert.Equal(0, registry.SessionCount);
        Assert.Contains("CloseCleanupFailed", registry.Diagnostics);
    }

    [Fact]
    public void SessionKeysAreUnique()
    {
        // 同一个文件夹的两次加载必须能区分开（Generation 的存在理由）。
        Assert.NotEqual(PackageSessionKey.Create("test"), PackageSessionKey.Create("test"));
    }

    [Fact]
    public void CollectibleContextIsEventuallyCollected()
    {
        var weak = CreateAndUnloadContext();
        var retries = int.TryParse(Environment.GetEnvironmentVariable("AEASSIST_UNLOAD_GC_RETRIES"), out var configured) ? configured : 10;
        for (var attempt = 0; weak.IsAlive && attempt < retries; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
        Assert.False(weak.IsAlive, $"collectible context remained alive after {retries} configured attempts");
    }

    [Fact]
    public void CandidateActionDeclarationsAreDirectoryWideUniqueAndBounded()
    {
        var catalog = new ActionCatalog([new(new("action"), ActionKind.Gcd, 10, ActionTargetCompatibility.Hostile, false)]);
        var plans = new[] { PlanDefinition.Create("one", PlanKind.Sequence, PlanActivationPolicy.Explicit).WithSteps([new("a"), new("b")]).WithCallback((_, _) => PlanStepResult.Wait) };
        var metadata = new RotationMetadata(new(new("package"), new("rotation")), "name", "author", [], 1, 100, "Combat", Plans: plans, ActionCatalog: catalog);
        Assert.Equal([10u], RotationManager.CollectDeclaredActionIds([metadata]));

        var tooMany = new ActionCatalog(Enumerable.Range(1, RotationManager.ActionStateCapacity + 1).Select(index => new ActionCatalogEntry(new(index.ToString()), ActionKind.Gcd, (uint)index, ActionTargetCompatibility.Hostile, false)));
        var oversized = new RotationMetadata(metadata.Identity, metadata.Name, metadata.Author, metadata.SupportedJobs, metadata.MinLevel, metadata.MaxLevel, metadata.Kind, ActionCatalog: tooMany);
        Assert.True(RotationManager.CollectDeclaredActionIds([oversized]).Length > RotationManager.ActionStateCapacity);
    }

    [Fact]
    public void ActionCatalogAndRecentUseAreDeepFrozenAndConfirmationSpecific()
    {
        var entries = new List<ActionCatalogEntry> { new(new("action"), ActionKind.Gcd, 10, ActionTargetCompatibility.Hostile, true) };
        var catalog = new ActionCatalog(entries);
        entries[0] = entries[0] with { CanonicalId = 20 };
        Assert.Equal(10u, catalog.Entries[0].CanonicalId);
        Assert.Throws<NotSupportedException>(() => ((IList<ActionCatalogEntry>)catalog.Entries).Add(default));

        var key = new ActionCatalogKey("action");
        var history = new ExecutionHistory(new ExecutionHistoryEntry[]
        {
            new(1, new(1, 1), null, key, 10, 1, null, null, 100, ExecutionHistoryState.Submitted, ExecutionEvidenceKind.RequestAccepted)
        });
        var recent = RecentActionUse.Find(history, key, 0);
        Assert.NotNull(recent.Submitted);
        Assert.Null(recent.Confirmed);
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static WeakReference CreateAndUnloadContext()
    {
        var package = TestPackage.FromAi();
        var context = new PackageAssemblyLoadContext(Path.Combine(package.Root, package.AssemblyName), PackageSessionKey.Create("test"));
        var weak = new WeakReference(context);
        context.Unload();
        return weak;
    }

    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    private static LoadedPackage LoadAndUnloadAiPackage()
    {
        var package = TestPackage.FromAi();
        var entryAssemblyPath = Path.Combine(package.Root, package.AssemblyName);
        var context = new PackageAssemblyLoadContext(entryAssemblyPath, PackageSessionKey.Create("test"));
        var weak = new WeakReference(context);
        var assembly = context.LoadFromAssemblyPath(entryAssemblyPath);

        var entryType = Assert.Single(
            assembly.GetTypes(),
            type => !type.IsAbstract && !type.IsInterface && typeof(IRoutinePackage).IsAssignableFrom(type));

        Assert.True(typeof(IRoutinePackage).IsAssignableFrom(entryType));
        Assert.Equal(package.AssemblyName, Path.GetFileName(entryAssemblyPath));

        context.Unload();
        return new LoadedPackage(weak);
    }

    private static void CollectUntilUnloaded(WeakReference weak)
    {
        var retries = int.TryParse(Environment.GetEnvironmentVariable("AEASSIST_UNLOAD_GC_RETRIES"), out var configured)
            ? configured
            : 10;

        for (var attempt = 0; weak.IsAlive && attempt < retries; attempt++)
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }
    }

    // 已加载包的可回收上下文弱引用。
    private readonly record struct LoadedPackage(WeakReference Context);

    // 测试专用异常（用于回调抛出场景）。
    private sealed class PackageException : Exception;

    // 测试用 package 定位器：从 Output/<配置>/ACR/BardAI 定位诗人包程序集。
    internal sealed class TestPackage
    {
        private TestPackage(string root, string assemblyName)
        {
            Root = root;
            AssemblyName = assemblyName;
        }

        public string Root { get; }
        public string AssemblyName { get; }
        public string EntryAssemblyPath => Path.Combine(Root, AssemblyName);

        // AI 训练出来的诗人包，也是全仓唯一的真 ACR 包。它由 `AEAssist.ACR.BardAI` 工程产出
        // （`weights.json` 是训练器的导出产物，编译期嵌进 DLL）。
        public static TestPackage FromAi() => FromBuiltPackage("BardAI", "BardAI.dll");
        public static TestPackage FromBaseClass() => FromBuiltPackage("BaseClassAI", "BaseClassAI.dll");

        public static TestPackage FromMachinist() => FromBuiltPackage("MachinistAI", "MachinistAI.dll");

        public static TestPackage FromWhiteMage() => FromBuiltPackage("WhiteMageAI", "WhiteMageAI.dll");
        public static TestPackage FromWarrior() => FromBuiltPackage("WarriorAI", "WarriorAI.dll");
        public static TestPackage FromPictomancer() => FromBuiltPackage("PictomancerAI", "PictomancerAI.dll");
        public static TestPackage FromPaladin() => FromBuiltPackage("PaladinAI", "PaladinAI.dll");
        public static TestPackage FromDarkKnight() => FromBuiltPackage("DarkKnightAI", "DarkKnightAI.dll");
        public static TestPackage FromGunbreaker() => FromBuiltPackage("GunbreakerAI", "GunbreakerAI.dll");
        public static TestPackage FromScholar() => FromBuiltPackage("ScholarAI", "ScholarAI.dll");
        public static TestPackage FromAstrologian() => FromBuiltPackage("AstrologianAI", "AstrologianAI.dll");
        public static TestPackage FromSage() => FromBuiltPackage("SageAI", "SageAI.dll");
        public static TestPackage FromDancer() => FromBuiltPackage("DancerAI", "DancerAI.dll");
        public static TestPackage FromBlackMage() => FromBuiltPackage("BlackMageAI", "BlackMageAI.dll");
        public static TestPackage FromSummoner() => FromBuiltPackage("SummonerAI", "SummonerAI.dll");
        public static TestPackage FromRedMage() => FromBuiltPackage("RedMageAI", "RedMageAI.dll");
        public static TestPackage FromBlueMage() => FromBuiltPackage("BlueMageAI", "BlueMageAI.dll");
        public static TestPackage FromBeastmaster() => FromBuiltPackage("BeastmasterAI", "BeastmasterAI.dll");
        public static TestPackage FromMonk() => FromBuiltPackage("MonkAI", "MonkAI.dll");
        public static TestPackage FromDragoon() => FromBuiltPackage("DragoonAI", "DragoonAI.dll");
        public static TestPackage FromNinja() => FromBuiltPackage("NinjaAI", "NinjaAI.dll");
        public static TestPackage FromSamurai() => FromBuiltPackage("SamuraiAI", "SamuraiAI.dll");
        public static TestPackage FromReaper() => FromBuiltPackage("ReaperAI", "ReaperAI.dll");
        public static TestPackage FromViper() => FromBuiltPackage("ViperAI", "ViperAI.dll");

        private static TestPackage FromBuiltPackage(string folder, string assemblyName)
        {
            var sourceRoot = Path.Combine(RepositoryRoots.OutputRoot(), "Output", RepositoryRoots.Configuration, "ACR", folder);
            if (!File.Exists(Path.Combine(sourceRoot, assemblyName)))
                throw new FileNotFoundException($"The built package '{folder}' was not found.", Path.Combine(sourceRoot, assemblyName));

            return new TestPackage(sourceRoot, assemblyName);
        }

        // 测试程序集自己当入口程序集的那份包（`LifecycleFaultPackage` 是它唯一的 `IRoutinePackage`）。
        // 取 `Assembly.Location` 而不是 `AppContext.BaseDirectory`：磁盘上同时躺着 `bin/Debug` 与
        // `bin/x64/Debug` 两份（平台目录那一份才是跑着的），读错那份会变成一个类型都扫不到的包，
        // 报出来的是 `InvalidEntry`——与真实原因毫无关系。
        public static TestPackage FromThisTestAssembly()
        {
            var path = typeof(TestPackage).Assembly.Location;
            return new TestPackage(Path.GetDirectoryName(path)!, Path.GetFileName(path));
        }

        // 把这份包铺进某个 ACR 根目录下的 `<folder>` 子目录——全仓唯一的建包夹具，需要真包的测试都从这里走
        // （`ProductionAcceptanceTests` 与 `SimulatorBardScenarioTests`）。两条规则是宿主加载约定的一部分：
        // 入口程序集连同 pdb 铺成 `<目录名>.dll` / `<目录名>.pdb`（宿主按 `<目录名>.dll` 找入口、按同目录同名
        // .pdb 找符号），其余文件连子目录一起按相对路径原样复制——只铺顶层会让包加载「成功」但内容是残的。
        public void InstallInto(string acrRootDirectory, string folder)
        {
            var destination = Path.Combine(acrRootDirectory, folder);
            Directory.CreateDirectory(destination);
            foreach (var source in Directory.EnumerateFiles(Root, "*", SearchOption.AllDirectories))
            {
                var relative = Path.GetRelativePath(Root, source);
                var fileName = Path.GetFileName(relative);
                if (string.Equals(fileName, AssemblyName, StringComparison.OrdinalIgnoreCase)
                    || string.Equals(fileName, Path.ChangeExtension(AssemblyName, ".pdb"), StringComparison.OrdinalIgnoreCase))
                {
                    relative = Path.Combine(Path.GetDirectoryName(relative) ?? string.Empty, folder + Path.GetExtension(relative));
                }

                var target = Path.Combine(destination, relative);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Copy(source, target, true);
            }
        }

        // 只铺入口程序集一个文件的那份铺法，给「包目录本身就是测试输出目录」的包用（`FromThisTestAssembly`）
        // ——它不是 `InstallInto` 的简化，而是必须不同：整目录复制会把 Core 自己（还有 xunit、Dalamud 一大堆）
        // 铺进包目录，而 `PackageAssemblyLoadContext.Load` 对没命中共享名单的名字会回落到包目录里的同名 dll，
        // 于是包 ALC 里出现第二份 Core，测出来的东西也就不作数了。不带 pdb：这条链要看的失败都在宿主侧，
        // 包里抛异常的行号由 `PackageSymbolsLetPackageStackFramesReportLineNumbers` 用真诗人包单独钉。
        public void InstallEntryAssemblyOnlyInto(string acrRootDirectory, string folder)
        {
            var destination = Path.Combine(acrRootDirectory, folder);
            Directory.CreateDirectory(destination);
            File.Copy(EntryAssemblyPath, Path.Combine(destination, folder + Path.GetExtension(AssemblyName)), true);
        }
    }
}
