using System.Linq;
using AEAssist4.Analyzers;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Analyzers;

/// <summary>
/// 验证 3 个增量源生成器的代码产出准确性、边界安全性与增量缓存命中（IncrementalStepRunReason.Cached）。
/// </summary>
public sealed class IncrementalGeneratorsTests
{
    [Fact]
    public void DalamudHostServiceGenerator_SkipsNonNamedPropertyTypesAndCachesOnUnrelatedEdit()
    {
        const string source = """
            namespace Sample.Services
            {
                public interface IChat { }
            }

            namespace AEAssist4
            {
                public interface IDalamudHost
                {
                    Sample.Services.IChat Chat { get; }
                    string[] IgnoredArray { get; }
                }
            }
            """;

        var compilation = AnalyzerTestHarness.CreateCompilation(source);
        var (_, _, result) = AnalyzerTestHarness.RunGenerator(new DalamudHostServiceGenerator(), compilation);

        Assert.Empty(result.Diagnostics);
        var generated = Assert.Single(result.GeneratedTrees).GetText(TestContext.Current.CancellationToken).ToString();
        Assert.Contains("#nullable enable", generated);
        Assert.Contains("services.AddSingleton<global::Sample.Services.IChat>(static sp => sp.GetRequiredService<global::AEAssist4.IDalamudHost>().Chat);", generated);
        Assert.DoesNotContain("IgnoredArray", generated);

        AnalyzerTestHarness.AssertOutputCachedOnUnrelatedEdit(
            new DalamudHostServiceGenerator(),
            source,
            "namespace Unrelated { public sealed class Dummy { } }");
    }

    [Fact]
    public void ServiceRegistrationGenerator_EmitsNestedAndFrameworkUpdateServicesAndCaches()
    {
        const string source = """
            using System;

            namespace AEAssist4.Framework.Di
            {
                [AttributeUsage(AttributeTargets.Class)]
                public sealed class ServiceAttribute : Attribute
                {
                    public ServiceAttribute() { }
                    public ServiceAttribute(Type serviceType) { }
                }
            }

            namespace AEAssist4.Framework.Lifecycle
            {
                public interface IFrameworkUpdate { }
            }

            namespace Sample.App
            {
                using AEAssist4.Framework.Di;
                using AEAssist4.Framework.Lifecycle;

                public interface IFoo { }

                public static class Outer
                {
                    [Service(typeof(IFoo))]
                    public sealed class NestedUpdater : IFoo, IFrameworkUpdate { }
                }
            }
            """;

        var compilation = AnalyzerTestHarness.CreateCompilation(source);
        var (_, _, result) = AnalyzerTestHarness.RunGenerator(new ServiceRegistrationGenerator(), compilation);

        Assert.Empty(result.Diagnostics);
        var generated = Assert.Single(result.GeneratedTrees).GetText(TestContext.Current.CancellationToken).ToString();
        Assert.Contains("#nullable enable", generated);
        Assert.Contains("services.AddSingleton<global::Sample.App.Outer.NestedUpdater>();", generated);
        Assert.Contains("services.AddSingleton<global::Sample.App.IFoo>(static sp => sp.GetRequiredService<global::Sample.App.Outer.NestedUpdater>());", generated);
        Assert.Contains("TryAddEnumerable", generated);

        AnalyzerTestHarness.AssertOutputCachedOnUnrelatedEdit(
            new ServiceRegistrationGenerator(),
            source,
            "namespace Unrelated { public sealed class Dummy { } }");
    }

    [Fact]
    public void ModuleStartupGenerator_DistinguishesDirectModuleAndStartupAndCaches()
    {
        const string source = """
            using System;

            namespace AEAssist4.Framework.Modules
            {
                [AttributeUsage(AttributeTargets.Class)]
                public sealed class ModuleAttribute : Attribute { }

                public interface IModule { }

                public interface IModuleStartup { }
            }

            namespace Sample.Modules
            {
                using AEAssist4.Framework.Modules;

                [Module]
                public sealed class SimpleModule : IModule { }

                [Module]
                public sealed class ComplexStartup : IModuleStartup { }
            }
            """;

        var compilation = AnalyzerTestHarness.CreateCompilation(source);
        var (_, _, result) = AnalyzerTestHarness.RunGenerator(new ModuleStartupGenerator(), compilation);

        Assert.Empty(result.Diagnostics);
        var generated = Assert.Single(result.GeneratedTrees).GetText(TestContext.Current.CancellationToken).ToString();
        Assert.Contains("#nullable enable", generated);
        Assert.Contains("services.AddSingleton<global::AEAssist4.Framework.Modules.IModule, global::Sample.Modules.SimpleModule>();", generated);
        Assert.Contains("new global::Sample.Modules.ComplexStartup().ConfigureServices(services);", generated);

        AnalyzerTestHarness.AssertOutputCachedOnUnrelatedEdit(
            new ModuleStartupGenerator(),
            source,
            "namespace Unrelated { public sealed class Dummy { } }");
    }

    [Fact]
    public void ModuleStartupGenerator_ReportsAeas0007OnAbstractAndNonModuleTypesAndSkipsGenerationForInvalid()
    {
        const string source = """
            using System;

            namespace AEAssist4.Framework.Modules
            {
                [AttributeUsage(AttributeTargets.Class)]
                public sealed class ModuleAttribute : Attribute { }

                public interface IModule { }

                public interface IModuleStartup { }
            }

            namespace Sample.Modules
            {
                using AEAssist4.Framework.Modules;

                [Module]
                public sealed class NotAModule { }

                [Module]
                public abstract class AbstractModule : IModule { }

                [Module]
                public sealed class OpenGenericModule<T> : IModule { }

                [Module]
                public sealed class NoCtorStartup : IModuleStartup
                {
                    public NoCtorStartup(int required) { }
                }

                [Module]
                public sealed class ValidModule : IModule { }
            }
            """;

        var compilation = AnalyzerTestHarness.CreateCompilation(source);
        var (_, _, result) = AnalyzerTestHarness.RunGenerator(new ModuleStartupGenerator(), compilation);

        Assert.Equal(4, result.Diagnostics.Length);
        Assert.All(result.Diagnostics, d =>
        {
            Assert.Equal(ModuleStartupGenerator.DiagnosticId, d.Id);
            Assert.Equal(Microsoft.CodeAnalysis.DiagnosticSeverity.Error, d.Severity);
        });

        var generated = Assert.Single(result.GeneratedTrees).GetText(TestContext.Current.CancellationToken).ToString();
        Assert.Contains("ValidModule", generated);
        Assert.DoesNotContain("NotAModule", generated);
        Assert.DoesNotContain("AbstractModule", generated);
        Assert.DoesNotContain("OpenGenericModule", generated);
        Assert.DoesNotContain("NoCtorStartup", generated);
    }

    [Fact]
    public void ServiceRegistrationGenerator_SkipsInvalidServicesAndChecksOutputCompilation()
    {
        const string source = """
            using System;

            namespace AEAssist4.Framework.Di
            {
                [AttributeUsage(AttributeTargets.Class)]
                public sealed class ServiceAttribute : Attribute
                {
                    public ServiceAttribute() { }
                    public ServiceAttribute(Type serviceType) { }
                }
            }

            namespace Sample.App
            {
                using AEAssist4.Framework.Di;

                public interface IFoo { }
                public interface IBar { }

                [Service]
                public abstract class AbstractSvc { }

                [Service]
                public sealed class OpenGenericSvc<T> { }

                [Service(typeof(IBar))]
                public sealed class WrongInterfaceSvc : IFoo { }

                [Service(typeof(IFoo))]
                public sealed class GoodSvc : IFoo { }
            }
            """;

        var compilation = AnalyzerTestHarness.CreateCompilation(source);
        var (_, _, result) = AnalyzerTestHarness.RunGenerator(new ServiceRegistrationGenerator(), compilation);

        Assert.Empty(result.Diagnostics);
        var generated = Assert.Single(result.GeneratedTrees).GetText(TestContext.Current.CancellationToken).ToString();
        Assert.Contains("#nullable enable", generated);
        Assert.Contains("GoodSvc", generated);
        Assert.DoesNotContain("AbstractSvc", generated);
        Assert.DoesNotContain("OpenGenericSvc", generated);
        Assert.DoesNotContain("WrongInterfaceSvc", generated);
        Assert.DoesNotContain("Microsoft.Extensions.DependencyInjection.Extensions", generated);
    }

    [Fact]
    public void Generators_EmitZeroErrorOutputCompilationWithMinimalDiStub()
    {
        const string diStub = """
            using System;
            namespace Microsoft.Extensions.DependencyInjection
            {
                public interface IServiceCollection { }
                public static class ServiceCollectionServiceExtensions
                {
                    public static IServiceCollection AddSingleton<TService>(this IServiceCollection s) where TService : class => s;
                    public static IServiceCollection AddSingleton<TService>(this IServiceCollection s, Func<IServiceProvider, TService> f) where TService : class => s;
                    public static IServiceCollection AddSingleton<TService, TImpl>(this IServiceCollection s) where TService : class where TImpl : class, TService => s;
                }
            }
            namespace AEAssist4.Framework.Di
            {
                [AttributeUsage(AttributeTargets.Class)]
                public sealed class ServiceAttribute : Attribute { }
                public static partial class ServiceRegistrar
                {
                    static partial void AddGeneratedDalamudServices(Microsoft.Extensions.DependencyInjection.IServiceCollection services);
                    static partial void AddGeneratedServices(Microsoft.Extensions.DependencyInjection.IServiceCollection services);
                    static partial void AddGeneratedModules(Microsoft.Extensions.DependencyInjection.IServiceCollection services);
                }
            }
            namespace AEAssist4.Framework.Modules
            {
                [AttributeUsage(AttributeTargets.Class)]
                public sealed class ModuleAttribute : Attribute { }
                public interface IModule { }
                public interface IModuleStartup
                {
                    void ConfigureServices(Microsoft.Extensions.DependencyInjection.IServiceCollection services);
                }
            }
            namespace AEAssist4
            {
                public interface IBaseHost { object BaseSvc { get; } }
                public interface IDalamudHost : IBaseHost { string MainSvc { get; } }
            }
            namespace Sample
            {
                [AEAssist4.Framework.Di.Service]
                public sealed class SampleSvc { }

                [AEAssist4.Framework.Modules.Module]
                public sealed class SampleStartup : AEAssist4.Framework.Modules.IModuleStartup
                {
                    public void ConfigureServices(Microsoft.Extensions.DependencyInjection.IServiceCollection services) { }
                }
            }
            """;

        var compilation = AnalyzerTestHarness.CreateCompilation(diStub);
        var (_, out1, _) = AnalyzerTestHarness.RunGenerator(new DalamudHostServiceGenerator(), compilation);
        var (_, out2, _) = AnalyzerTestHarness.RunGenerator(new ServiceRegistrationGenerator(), out1);
        var (_, out3, _) = AnalyzerTestHarness.RunGenerator(new ModuleStartupGenerator(), out2);

        var errors = out3.GetDiagnostics(TestContext.Current.CancellationToken)
            .Where(d => d.Severity == Microsoft.CodeAnalysis.DiagnosticSeverity.Error)
            .ToArray();
        Assert.Empty(errors);
    }

    [Fact]
    public void ModuleStartupGenerator_SkipsEmittingSourceWhenAllModulesInvalid()
    {
        const string source = """
            using System;

            namespace AEAssist4.Framework.Modules
            {
                [AttributeUsage(AttributeTargets.Class)]
                public sealed class ModuleAttribute : Attribute { }

                public interface IModule { }
            }

            namespace Sample.Modules
            {
                using AEAssist4.Framework.Modules;

                [Module]
                public abstract class AbstractOnly : IModule { }
            }
            """;

        var compilation = AnalyzerTestHarness.CreateCompilation(source);
        var (_, _, result) = AnalyzerTestHarness.RunGenerator(new ModuleStartupGenerator(), compilation);

        var diag = Assert.Single(result.Diagnostics);
        Assert.Equal(ModuleStartupGenerator.DiagnosticId, diag.Id);
        Assert.Empty(result.GeneratedTrees);
    }
}
