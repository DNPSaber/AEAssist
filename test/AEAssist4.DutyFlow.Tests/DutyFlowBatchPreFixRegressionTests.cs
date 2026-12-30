using System.Text.Json;
using AEAssist4.DutyFlow;
using Xunit;

namespace AEAssist4.DutyFlow.Tests;

/// <summary>
/// 第一批离线体检预修回归测试：验证 5 份官方 flow.json 的跌落转场直走与进场拆分节点均合规。
/// </summary>
public sealed class DutyFlowBatchPreFixRegressionTests
{
    private static DutyFlowDocument LoadOfficialFlow(string dutyKey)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "data", "packs", "_official", "duties", dutyKey, "flow.json");
            if (File.Exists(candidate))
            {
                var doc = JsonSerializer.Deserialize(File.ReadAllText(candidate), DutyFlowJsonContext.Default.DutyFlowDocument);
                Assert.NotNull(doc);
                return doc!;
            }
            dir = dir.Parent;
        }
        throw new FileNotFoundException($"Official flow.json not found for duty '{dutyKey}'.");
    }

    [Theory]
    [InlineData("d03skydeep_cenote", new[] { "trans_7" }, new[] { "wp_7_cliff_approach" })]
    [InlineData("d12matoyas_relict", new[] { "trans_27", "trans_water_drop_2", "trans_nixie_cloud" }, new[] { "wp_27_drop_approach", "wp_water_drop_2_approach" })]
    [InlineData("d13the_clyteum", new[] { "trans_20b" }, new string[0])]
    [InlineData("d15ghimlyt_dark", new[] { "trans_automove_9", "trans_10" }, new[] { "wp_9_jump_approach" })]
    [InlineData("d04malikahs_well", new[] { "trans_final_drop" }, new[] { "wp_final_drop_approach" })]
    public void BatchPreFixedFlows_PassValidationAndConfigureDropTransitions(
        string dutyKey,
        string[] dropTransitionIds,
        string[] approachNodeIds)
    {
        var doc = LoadOfficialFlow(dutyKey);
        var result = DutyFlowValidator.Validate(doc);
        Assert.True(result.IsValid, $"{dutyKey}: " + string.Join("; ", result.Issues.Select(i => $"{i.Code}({i.NodeId}):{i.Message}")));
        Assert.Empty(result.Issues);

        foreach (var transId in dropTransitionIds)
        {
            var node = Assert.Single(doc.Nodes, n => n.Id == transId);
            Assert.Equal(DutyFlowNodeKind.Transition, node.Kind);
            Assert.True(node.BypassNavmesh, $"{dutyKey}/{transId} should enable BypassNavmesh.");
            Assert.True(node.DirectMoveDurationSec > 0f, $"{dutyKey}/{transId} should set DirectMoveDurationSec > 0.");
        }

        foreach (var approachId in approachNodeIds)
        {
            var node = Assert.Single(doc.Nodes, n => n.Id == approachId);
            Assert.Equal(DutyFlowNodeKind.PullAnchor, node.Kind);
            Assert.False(node.BypassNavmesh, $"{dutyKey}/{approachId} should stay on Navex (BypassNavmesh=false).");
            Assert.Equal(DutyFlowNavigationMode.Auto, node.NavigationMode);
        }
    }
}
