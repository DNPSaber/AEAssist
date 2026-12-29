using Xunit;

namespace AEAssist4.CombatRoutine.Tests.Content;

/// <summary>
/// 串行测试集合：读写进程级静态 <c>ContentPackLocator</c> 缓存（调用 <c>InvalidateCache</c>
/// 或断言同一官方包实例的三层懒加载计数）的测试必须同属此集合，避免并行测试互相清空或污染共享缓存。
/// </summary>
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class ContentPackLocatorCollection
{
    /// <summary>集合名称。</summary>
    public const string Name = "ContentPackLocator";
}
