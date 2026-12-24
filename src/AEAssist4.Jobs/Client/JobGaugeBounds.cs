namespace AEAssist4.Jobs;

/// <summary>从职业自定义量谱元数据生成只读 <see cref="JobGaugeBound"/> 列表，避免各职业客户端重复抄写上限。</summary>
internal static class JobGaugeBounds
{
    internal static IReadOnlyList<JobGaugeBound> FromCustomFields(
        IReadOnlyList<CustomGaugeFieldMetadata> fields,
        Func<string, SimulatedGaugeFieldId>? fieldIdLookup = null)
    {
        var bounds = new JobGaugeBound[fields.Count];
        for (var i = 0; i < fields.Count; i++)
        {
            var metadata = fields[i];
            var fieldId = fieldIdLookup?.Invoke(metadata.Name) ?? SimulatedGaugeFieldId.None;
            bounds[i] = new(fieldId, metadata.Name, metadata.MaxValue);
        }

        return Array.AsReadOnly(bounds);
    }
}
