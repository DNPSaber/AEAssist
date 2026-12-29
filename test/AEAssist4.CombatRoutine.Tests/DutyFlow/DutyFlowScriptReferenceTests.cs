using System.Reflection;
using System.Runtime.ExceptionServices;
using System.Runtime.Loader;
using AEAssist4.CombatRoutine.Contracts;
using AEAssist4.Config;
using AEAssist4.DutyFlow;
using AEAssist4.Framework;
using AEAssist4.Jobs;
using AEAssist4.Scripting;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests.DutyFlow;

/// <summary>覆盖插件程序集从流加载后，副本流程脚本仍能从插件目录解析引用。</summary>
[Collection(CoreLoggerSinkCollection.Name)]
public sealed class DutyFlowScriptReferenceTests
{
    [Fact]
    public void CompilesUsingPluginReferencesWhenAssemblyLocationsAreEmpty()
    {
        using var temporary = new TemporaryDirectory();
        var pluginDirectory = Directory.CreateDirectory(Path.Combine(temporary.Path, "Plugin")).FullName;
        var processDirectory = Directory.CreateDirectory(Path.Combine(temporary.Path, "Process")).FullName;
        Assembly[] pluginAssemblies =
        [
            typeof(DutyFlowScriptHost).Assembly,
            typeof(ITimelineJobScript).Assembly,
            typeof(IJobDefinition).Assembly,
            typeof(RoslynScriptCompiler).Assembly,
            typeof(IDutyFlowScript).Assembly
        ];
        var pluginPaths = pluginAssemblies.ToDictionary(
            assembly => assembly.GetName().Name!,
            assembly => Path.Combine(pluginDirectory, Path.GetFileName(assembly.Location)));
        foreach (var assembly in pluginAssemblies)
            File.Copy(assembly.Location, pluginPaths[assembly.GetName().Name!]);

        const string baseDirectoryKey = "APP_CONTEXT_BASE_DIRECTORY";
        var previousBaseDirectory = AppContext.GetData(baseDirectoryKey);
        var context = new StreamPluginContext(pluginPaths);
        try
        {
            AppContext.SetData(baseDirectoryKey, processDirectory);
            Assert.Equal(processDirectory, AppContext.BaseDirectory);

            using var stream = File.OpenRead(typeof(DutyFlowScriptReferenceTests).Assembly.Location);
            var isolatedTests = context.LoadFromStream(stream);
            var method = isolatedTests.GetType(typeof(DutyFlowScriptReferenceTests).FullName!, throwOnError: true)!
                .GetMethod(nameof(CheckScriptReferences), BindingFlags.Static | BindingFlags.NonPublic)!;
            method.Invoke(null, [temporary.Path, pluginDirectory, processDirectory]);
        }
        catch (TargetInvocationException exception) when (exception.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(exception.InnerException).Throw();
        }
        finally
        {
            AppContext.SetData(baseDirectoryKey, previousBaseDirectory);
            context.Unload();
        }
    }

    private static void CheckScriptReferences(string rootPath, string pluginDirectory, string processDirectory)
    {
        Assert.Empty(typeof(DutyFlowScriptHost).Assembly.Location);
        Assert.Empty(typeof(ITimelineJobScript).Assembly.Location);
        Assert.Empty(typeof(IDutyFlowScript).Assembly.Location);

        Check(processDirectory, "MissingReferences", expectedSuccess: false);
        Check(pluginDirectory, "InstalledReferences", expectedSuccess: true);

        void Check(string assemblyDirectory, string dataName, bool expectedSuccess)
        {
            var dataDirectory = Path.Combine(rootPath, dataName);
            var layout = RuntimePathLayout.Resolve(assemblyDirectory, dataDirectory, dataDirectory);
            var dutyScriptDir = Directory.CreateDirectory(Path.Combine(layout.LocalDutiesDirectory, "reference_probe_duty")).FullName;
            File.WriteAllText(Path.Combine(dutyScriptDir, "flow-script.cs"), """
                public sealed class ReferenceProbe : IDutyFlowScript
                {
                    public string ScriptKey => "reference_probe";
                    public void Reset() { }
                    public DutyFlowScriptResult TickStep(in DutyFlowScriptContext context) =>
                        DutyFlowScriptResult.Complete();
                }
                """);

            var config = new Configuration();
            config.Mechanics.CustomDutiesDirectory = layout.LocalDutiesDirectory;
            using var host = new DutyFlowScriptHost(config, layout);
            var resolved = host.TryResolve("reference_probe", "reference_probe_duty", 0u, out var script, out var error);
            if (expectedSuccess)
            {
                Assert.True(resolved, error);
                Assert.NotNull(script);
                Assert.Equal("reference_probe", script.ScriptKey);
            }
            else
            {
                Assert.False(resolved);
                Assert.Null(script);
                Assert.Contains("SCRIPT-REF", error, StringComparison.Ordinal);
            }
        }
    }

    private sealed class StreamPluginContext(IReadOnlyDictionary<string, string> paths)
        : AssemblyLoadContext(isCollectible: true)
    {
        protected override Assembly? Load(AssemblyName assemblyName)
        {
            if (assemblyName.Name is not { } name || !paths.TryGetValue(name, out var path))
                return null;

            using var stream = File.OpenRead(path);
            return LoadFromStream(stream);
        }
    }
}
