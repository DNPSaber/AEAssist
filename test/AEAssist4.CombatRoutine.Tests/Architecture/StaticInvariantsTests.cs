using System.Globalization;
using AEAssist4.CombatRoutine.Contracts;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace AEAssist4.CombatRoutine.Tests;

/// <summary>
/// 静态架构与边界不变量门禁：锁定偏好接线、程序集加载、FFXIVClientStructs 隔离、
/// ImGuiEx 异常安全作用域、集中式 IPC 订阅与打包输出目录卫生。
/// </summary>
public sealed class StaticInvariantsTests
{
    // 明确登记尚未接线的宿主偏好键，防止无意新增悬空枚举项。
    private static readonly HashSet<HostPreferenceKey> AllowlistedUnwiredPreferences =
    [
        HostPreferenceKey.AllowMovementActions,
        HostPreferenceKey.TargetSwitchDelayMs,
    ];

    // 仅允许在可回收加载上下文中登记宿主共享运行时程序集。
    private static readonly HashSet<string> AllowlistedClientStructsFiles = new(StringComparer.OrdinalIgnoreCase)
    {
        "src/AEAssist4/Framework/Lifecycle/CollectiblePluginLoadContextBase.cs",
    };

    [Fact]
    public void EveryHostPreferenceKeyIsWiredIntoRuntimeOrExplicitlyAllowlisted()
    {
        var repoRoot = LocateRepoRoot();
        var coreRoot = Path.Combine(repoRoot, "src", "AEAssist4");
        var referencedKeys = new HashSet<HostPreferenceKey>();

        foreach (var file in EnumerateCsFiles(coreRoot))
        {
            var fileName = Path.GetFileName(file);
            if (string.Equals(fileName, "RotationPanel.cs", StringComparison.OrdinalIgnoreCase)
                || string.Equals(fileName, "RotationUiStore.cs", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), cancellationToken: TestContext.Current.CancellationToken);
            var root = tree.GetRoot(TestContext.Current.CancellationToken);
            foreach (var memberAccess in root.DescendantNodes().OfType<MemberAccessExpressionSyntax>())
            {
                var exprText = memberAccess.Expression.ToString();
                if (!string.Equals(exprText, nameof(HostPreferenceKey), StringComparison.Ordinal)
                    && !exprText.EndsWith("." + nameof(HostPreferenceKey), StringComparison.Ordinal))
                {
                    continue;
                }

                if (Enum.TryParse<HostPreferenceKey>(memberAccess.Name.Identifier.ValueText, out var key))
                    referencedKeys.Add(key);
            }
        }

        var violations = new List<string>();
        foreach (var key in Enum.GetValues<HostPreferenceKey>().OrderBy(k => (byte)k))
        {
            if (AllowlistedUnwiredPreferences.Contains(key))
                continue;

            if (!referencedKeys.Contains(key))
                violations.Add($"HostPreferenceKey.{key} has no runtime reference in src/AEAssist4/ (excluding RotationPanel.cs / RotationUiStore.cs)");
        }

        if (violations.Count > 0)
            Assert.Fail("Unwired HostPreferenceKey violations:\n" + string.Join("\n", violations));
    }

    [Fact]
    public void AssemblyPathLoadsAreForbiddenAndClientStructsStaysInMemApi()
    {
        var repoRoot = LocateRepoRoot();
        var srcRoot = Path.Combine(repoRoot, "src");
        var coreRoot = Path.Combine(srcRoot, "AEAssist4");
        var violations = new List<string>();

        foreach (var file in EnumerateCsFiles(srcRoot))
        {
            var relPath = ToRepoRelativePath(repoRoot, file);
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), cancellationToken: TestContext.Current.CancellationToken);
            var root = tree.GetRoot(TestContext.Current.CancellationToken);

            foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var invokedName = ExtractInvokedMethodName(invocation.Expression);
                if (string.Equals(invokedName, "LoadFromAssemblyPath", StringComparison.Ordinal))
                {
                    violations.Add($"{relPath}:{LineOf(invocation)}: forbidden LoadFromAssemblyPath call (use LoadFromStream)");
                }
                else if (invocation.Expression is MemberAccessExpressionSyntax ma
                    && (string.Equals(ma.Name.Identifier.ValueText, "LoadFrom", StringComparison.Ordinal)
                        || string.Equals(ma.Name.Identifier.ValueText, "LoadFile", StringComparison.Ordinal))
                    && (string.Equals(ma.Expression.ToString(), "Assembly", StringComparison.Ordinal)
                        || ma.Expression.ToString().EndsWith(".Assembly", StringComparison.Ordinal)))
                {
                    violations.Add($"{relPath}:{LineOf(invocation)}: forbidden Assembly.{ma.Name.Identifier.ValueText} call");
                }
            }
        }

        foreach (var file in EnumerateCsFiles(coreRoot))
        {
            var relPath = ToRepoRelativePath(repoRoot, file);
            if (relPath.StartsWith("src/AEAssist4/Framework/MemApi/", StringComparison.OrdinalIgnoreCase)
                || AllowlistedClientStructsFiles.Contains(relPath))
            {
                continue;
            }

            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), cancellationToken: TestContext.Current.CancellationToken);
            var root = tree.GetRoot(TestContext.Current.CancellationToken);
            foreach (var token in root.DescendantTokens())
            {
                if (token.IsKind(SyntaxKind.IdentifierToken)
                    && string.Equals(token.ValueText, "FFXIVClientStructs", StringComparison.Ordinal))
                {
                    var line = token.GetLocation().GetLineSpan().StartLinePosition.Line + 1;
                    violations.Add($"{relPath}:{line}: FFXIVClientStructs reference outside src/AEAssist4/Framework/MemApi/");
                }
            }
        }

        if (violations.Count > 0)
            Assert.Fail("Assembly load / FFXIVClientStructs boundary violations:\n" + string.Join("\n", violations));
    }

    [Fact]
    public void ImGuiExScopeFactoriesGuardIntermediateWorkAfterBeginOrPush()
    {
        var repoRoot = LocateRepoRoot();
        var imGuiExRoot = Path.Combine(repoRoot, "src", "AEAssist4.ImGuiEx");
        var violations = new List<string>();
        var checkedScopeMethods = 0;

        foreach (var file in EnumerateCsFiles(imGuiExRoot))
        {
            var relPath = ToRepoRelativePath(repoRoot, file);
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), cancellationToken: TestContext.Current.CancellationToken);
            var root = tree.GetRoot(TestContext.Current.CancellationToken);

            foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
            {
                if (method.Body is null)
                    continue;

                var returnsScope = method.Body.Statements
                    .OfType<ReturnStatementSyntax>()
                    .FirstOrDefault(r => r.Expression is ObjectCreationExpressionSyntax oc
                        && oc.Type.ToString().EndsWith("Scope", StringComparison.Ordinal));
                if (returnsScope is null)
                    continue;

                checkedScopeMethods++;
                var statements = method.Body.Statements;
                var returnIndex = statements.IndexOf(returnsScope);

                var beginOrPushIndex = -1;
                for (var i = 0; i < returnIndex; i++)
                {
                    if (ContainsImGuiBeginOrPush(statements[i]))
                    {
                        beginOrPushIndex = i;
                        break;
                    }
                }

                if (beginOrPushIndex < 0)
                    continue;

                // Begin/Push 后若紧接着就是 return new Scope(...)，中间没有会抛异常的逻辑；否则必须包进 try/catch 清理再重抛。
                for (var i = beginOrPushIndex + 1; i < returnIndex; i++)
                {
                    var stmt = statements[i];
                    if (stmt is not TryStatementSyntax tryStmt || !HasImGuiCleanupAndRethrow(tryStmt))
                    {
                        violations.Add(
                            $"{relPath}:{LineOf(stmt)}: method '{method.Identifier.ValueText}' executes unguarded statement between ImGui.Begin/Push and return new Scope(...)");
                    }
                }
            }
        }

        Assert.True(checkedScopeMethods >= 4, $"Expected at least 4 Scope-returning methods in AEAssist4.ImGuiEx, found {checkedScopeMethods}");
        if (violations.Count > 0)
            Assert.Fail("ImGuiEx Scope exception-safety violations:\n" + string.Join("\n", violations));
    }

    [Fact]
    public void GetIpcSubscriberIsCentralizedInBossModRebornIpc()
    {
        var repoRoot = LocateRepoRoot();
        var srcRoot = Path.Combine(repoRoot, "src");
        const string expectedPath = "src/AEAssist4/Modules/CombatRoutine/Scheduling/BossModRebornIpc.cs";
        var violations = new List<string>();
        var bossModCount = 0;

        foreach (var file in EnumerateCsFiles(srcRoot))
        {
            var relPath = ToRepoRelativePath(repoRoot, file);
            var tree = CSharpSyntaxTree.ParseText(File.ReadAllText(file), cancellationToken: TestContext.Current.CancellationToken);
            var root = tree.GetRoot(TestContext.Current.CancellationToken);

            foreach (var invocation in root.DescendantNodes().OfType<InvocationExpressionSyntax>())
            {
                var methodName = ExtractInvokedMethodName(invocation.Expression);
                if (!string.Equals(methodName, "GetIpcSubscriber", StringComparison.Ordinal))
                    continue;

                if (string.Equals(relPath, expectedPath, StringComparison.OrdinalIgnoreCase))
                    bossModCount++;
                else
                    violations.Add($"{relPath}:{LineOf(invocation)}: GetIpcSubscriber must only be called in {expectedPath}");
            }
        }

        Assert.True(bossModCount > 0, $"Expected GetIpcSubscriber calls in {expectedPath}");
        if (violations.Count > 0)
            Assert.Fail("Centralized IPC subscriber violations:\n" + string.Join("\n", violations));
    }

    [Fact]
    public void BuiltPluginOutputLayoutHasExpectedCoreNestingAndNoLogs()
    {
        var repoRoot = LocateRepoRoot();
        var candidateDirs = new[]
        {
            Path.Combine(repoRoot, "Output", "Release", "AEAssist4"),
            Path.Combine(repoRoot, "Output", "Debug", "AEAssist4"),
        };

        var existingDirs = candidateDirs.Where(Directory.Exists).ToArray();
        if (existingDirs.Length == 0)
            return;

        var violations = new List<string>();
        foreach (var dir in existingDirs)
        {
            var relDir = ToRepoRelativePath(repoRoot, dir);
            if (!File.Exists(Path.Combine(dir, "Core", "AEAssist4.dll")))
                violations.Add($"{relDir}: missing Core/AEAssist4.dll");
            if (!File.Exists(Path.Combine(dir, "images", "icon.png")))
                violations.Add($"{relDir}: missing images/icon.png");
            if (!File.Exists(Path.Combine(dir, "AEAssist4.Loader.json")))
                violations.Add($"{relDir}: missing AEAssist4.Loader.json");
            if (File.Exists(Path.Combine(dir, "AEAssist4.dll")))
                violations.Add($"{relDir}: flat AEAssist4.dll must not exist in plugin root");

            foreach (var logFile in Directory.EnumerateFiles(dir, "*.log", SearchOption.AllDirectories))
                violations.Add($"{ToRepoRelativePath(repoRoot, logFile)}: unexpected log file in plugin output directory");
        }

        if (violations.Count > 0)
            Assert.Fail("Plugin output packaging layout hygiene violations:\n" + string.Join("\n", violations));
    }

    private static bool ContainsImGuiBeginOrPush(StatementSyntax statement) =>
        statement.DescendantNodesAndSelf()
            .OfType<InvocationExpressionSyntax>()
            .Any(inv => inv.Expression is MemberAccessExpressionSyntax ma
                && string.Equals(ma.Expression.ToString(), "ImGui", StringComparison.Ordinal)
                && (ma.Name.Identifier.ValueText.StartsWith("Begin", StringComparison.Ordinal)
                    || ma.Name.Identifier.ValueText.StartsWith("Push", StringComparison.Ordinal)));

    private static bool HasImGuiCleanupAndRethrow(TryStatementSyntax tryStmt)
    {
        foreach (var catchClause in tryStmt.Catches)
        {
            if (catchClause.Block is null)
                continue;

            var hasImGuiCleanup = catchClause.Block.DescendantNodes()
                .OfType<InvocationExpressionSyntax>()
                .Any(inv => inv.Expression is MemberAccessExpressionSyntax ma
                    && string.Equals(ma.Expression.ToString(), "ImGui", StringComparison.Ordinal)
                    && (ma.Name.Identifier.ValueText.StartsWith("End", StringComparison.Ordinal)
                        || ma.Name.Identifier.ValueText.StartsWith("Pop", StringComparison.Ordinal)));

            var hasRethrow = catchClause.Block.Statements.OfType<ThrowStatementSyntax>().Any(t => t.Expression is null);
            if (hasImGuiCleanup && hasRethrow)
                return true;
        }

        return false;
    }

    private static string ExtractInvokedMethodName(ExpressionSyntax expr) => expr switch
    {
        MemberAccessExpressionSyntax ma => ma.Name.Identifier.ValueText,
        IdentifierNameSyntax id => id.Identifier.ValueText,
        GenericNameSyntax gen => gen.Identifier.ValueText,
        MemberBindingExpressionSyntax mb => mb.Name.Identifier.ValueText,
        _ => string.Empty,
    };

    private static int LineOf(Microsoft.CodeAnalysis.SyntaxNode node) =>
        node.GetLocation().GetLineSpan().StartLinePosition.Line + 1;

    private static IEnumerable<string> EnumerateCsFiles(string rootDir)
    {
        var files = new List<string>();
        CollectCsFiles(rootDir, files);
        files.Sort(StringComparer.OrdinalIgnoreCase);
        return files;
    }

    private static void CollectCsFiles(string dir, List<string> results)
    {
        foreach (var file in Directory.EnumerateFiles(dir, "*.cs", SearchOption.TopDirectoryOnly))
            results.Add(file);

        foreach (var subDir in Directory.EnumerateDirectories(dir))
        {
            var name = Path.GetFileName(subDir);
            if (string.Equals(name, "bin", StringComparison.OrdinalIgnoreCase)
                || string.Equals(name, "obj", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            CollectCsFiles(subDir, results);
        }
    }

    private static string ToRepoRelativePath(string repoRoot, string fullPath) =>
        Path.GetRelativePath(repoRoot, fullPath).Replace('\\', '/');

    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "AEAssist4.sln")))
            dir = dir.Parent;
        return dir?.FullName
            ?? throw new DirectoryNotFoundException(string.Format(CultureInfo.InvariantCulture, "AEAssist4.sln not found above {0}", AppContext.BaseDirectory));
    }
}
