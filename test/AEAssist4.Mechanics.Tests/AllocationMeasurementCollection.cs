using Xunit;

namespace AEAssist4.Mechanics.Tests;

// 零分配测量期间不并行运行其他测试集合。
[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class AllocationMeasurementCollection
{
    public const string Name = "Allocation measurements";
}
