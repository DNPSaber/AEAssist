using AEAssist4.ContentPacks;
using System.Buffers;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace AEAssist4.DutyDataGen.ContentPacks;

/// <summary>
/// Pack v2 三层 Merkle 索引的确定性序列化：固定字段顺序、2 空格缩进、LF 换行、结尾换行、UTF-8 无 BOM；
/// 不含时间戳/机器路径/随机值，同样输入两次生成字节完全一致。
/// </summary>
internal static class ContentPackIndexCodec
{
    private static readonly JsonWriterOptions WriterOptions = new()
    {
        Indented = true,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>序列化 L0 <c>pack.json</c> 根清单。</summary>
    public static string Serialize(ContentPackIndexDocument document) => WriteJson(writer =>
    {
        writer.WriteStartObject();
        writer.WriteString("schema", document.Schema);
        writer.WriteNumber("schemaVersion", document.SchemaVersion);
        writer.WriteString("packId", document.PackId);
        writer.WriteString("origin", document.Origin);
        writer.WriteString("sourceId", document.SourceId);
        writer.WriteString("version", document.Version);
        writer.WriteNumber("priority", document.Priority);

        writer.WriteStartArray("static");
        foreach (var entry in document.Static)
            WriteEntry(writer, entry);
        writer.WriteEndArray();

        writer.WriteStartArray("dutyIndexes");
        foreach (var descriptor in document.DutyIndexes)
            WriteDutyIndexDescriptor(writer, descriptor);
        writer.WriteEndArray();

        writer.WriteStartArray("dutyBuckets");
        foreach (var descriptor in document.DutyBuckets)
            WriteDutyBucketDescriptor(writer, descriptor);
        writer.WriteEndArray();

        writer.WriteEndObject();
    });

    /// <summary>序列化 L1 高难副本索引（<c>index/duties/&lt;dutyKey&gt;.index.json</c>）。</summary>
    public static string SerializeDutyIndex(ContentPackDutyIndexDocument document) => WriteJson(writer =>
    {
        writer.WriteStartObject();
        writer.WriteString("schema", document.Schema);
        writer.WriteNumber("schemaVersion", document.SchemaVersion);
        writer.WriteString("packId", document.PackId);
        writer.WriteString("sourceId", document.SourceId);
        writer.WriteString("dutyKey", document.DutyKey);
        WriteOptionalNumber(writer, "territoryId", document.TerritoryId);
        WriteOptionalNumber(writer, "cfcId", document.CfcId);
        WriteOptionalString(writer, "encounterId", document.EncounterId);

        writer.WriteStartArray("entries");
        foreach (var entry in document.Entries)
            WriteEntry(writer, entry);
        writer.WriteEndArray();

        writer.WriteStartArray("jobShards");
        foreach (var shard in document.JobShards)
            WriteJobShardDescriptor(writer, shard);
        writer.WriteEndArray();

        writer.WriteEndObject();
    });

    /// <summary>序列化 L1 常规副本大版本桶（<c>index/duties/bucket-&lt;exp&gt;.index.json</c>）。</summary>
    public static string SerializeDutyBucket(ContentPackDutyBucketDocument document) => WriteJson(writer =>
    {
        writer.WriteStartObject();
        writer.WriteString("schema", document.Schema);
        writer.WriteNumber("schemaVersion", document.SchemaVersion);
        writer.WriteString("packId", document.PackId);
        writer.WriteString("sourceId", document.SourceId);
        writer.WriteString("bucketId", document.BucketId);
        writer.WriteString("expansion", document.Expansion);

        writer.WriteStartArray("entries");
        foreach (var entry in document.Entries)
            WriteEntry(writer, entry);
        writer.WriteEndArray();

        writer.WriteEndObject();
    });

    /// <summary>序列化 L2 职业分片（<c>index/timeline/&lt;dutyKey&gt;/&lt;acrId&gt;.shard.json</c>）。</summary>
    public static string SerializeJobShard(ContentPackJobShardDocument document) => WriteJson(writer =>
    {
        writer.WriteStartObject();
        writer.WriteString("schema", document.Schema);
        writer.WriteNumber("schemaVersion", document.SchemaVersion);
        writer.WriteString("packId", document.PackId);
        writer.WriteString("sourceId", document.SourceId);
        writer.WriteString("dutyKey", document.DutyKey);
        writer.WriteString("acrId", document.AcrId);

        writer.WriteStartArray("entries");
        foreach (var entry in document.Entries)
            WriteEntry(writer, entry);
        writer.WriteEndArray();

        writer.WriteEndObject();
    });

    private static string WriteJson(Action<Utf8JsonWriter> write)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer, WriterOptions))
        {
            write(writer);
            writer.Flush();
        }

        var text = Encoding.UTF8.GetString(buffer.WrittenSpan).Replace("\r\n", "\n", StringComparison.Ordinal);
        if (!text.EndsWith('\n'))
            text += "\n";
        return text;
    }

    private static void WriteDutyIndexDescriptor(Utf8JsonWriter writer, ContentPackDutyIndexDescriptor descriptor)
    {
        writer.WriteStartObject();
        writer.WriteString("dutyKey", descriptor.DutyKey);
        WriteOptionalNumber(writer, "territoryId", descriptor.TerritoryId);
        WriteOptionalNumber(writer, "cfcId", descriptor.CfcId);
        WriteOptionalString(writer, "encounterId", descriptor.EncounterId);
        writer.WriteString("path", descriptor.Path);
        writer.WriteString("sha256", descriptor.Sha256);
        writer.WriteNumber("entryCount", descriptor.EntryCount);
        writer.WriteNumber("jobShardCount", descriptor.JobShardCount);
        WriteStringArray(writer, "roles", descriptor.Roles);
        writer.WriteEndObject();
    }

    private static void WriteDutyBucketDescriptor(Utf8JsonWriter writer, ContentPackDutyBucketDescriptor descriptor)
    {
        writer.WriteStartObject();
        writer.WriteString("id", descriptor.Id);
        writer.WriteString("expansion", descriptor.Expansion);
        writer.WriteString("path", descriptor.Path);
        writer.WriteString("sha256", descriptor.Sha256);
        writer.WriteNumber("entryCount", descriptor.EntryCount);
        WriteStringArray(writer, "roles", descriptor.Roles);
        writer.WriteStartArray("territoryIds");
        foreach (var value in descriptor.TerritoryIds)
            writer.WriteNumberValue(value);
        writer.WriteEndArray();
        WriteStringArray(writer, "dutyKeys", descriptor.DutyKeys);
        WriteStringArray(writer, "scriptKeys", descriptor.ScriptKeys);
        writer.WriteEndObject();
    }

    private static void WriteJobShardDescriptor(Utf8JsonWriter writer, ContentPackJobShardDescriptor descriptor)
    {
        writer.WriteStartObject();
        writer.WriteString("acrId", descriptor.AcrId);
        writer.WriteString("path", descriptor.Path);
        writer.WriteString("sha256", descriptor.Sha256);
        writer.WriteNumber("entryCount", descriptor.EntryCount);
        writer.WriteEndObject();
    }

    private static void WriteEntry(Utf8JsonWriter writer, ContentPackEntry entry)
    {
        writer.WriteStartObject();
        writer.WriteString("dutyKey", entry.DutyKey);
        writer.WriteString("role", entry.Role);
        writer.WriteString("variant", entry.Variant);
        writer.WriteString("root", entry.RootAlias);
        writer.WriteString("path", entry.Path);
        writer.WriteString("sha256", entry.Sha256);
        writer.WriteString("sourceId", entry.SourceId);
        WriteOptionalNumber(writer, "territoryId", entry.TerritoryId);
        WriteOptionalNumber(writer, "cfcId", entry.CfcId);
        WriteOptionalString(writer, "encounterId", entry.EncounterId);
        WriteOptionalString(writer, "acrId", entry.AcrId);
        WriteOptionalString(writer, "axisId", entry.AxisId);
        WriteOptionalString(writer, "encounterHash", entry.EncounterHash);
        WriteOptionalString(writer, "scriptKey", entry.ScriptKey);
        WriteOptionalString(writer, "scriptStep", entry.ScriptStep);
        WriteOptionalString(writer, "strategyId", entry.StrategyId);
        WriteOptionalString(writer, "scriptDirectory", entry.ScriptDirectory);
        WriteOptionalNumber(writer, "dataId", entry.DataId);
        WriteOptionalString(writer, "overworldCategory", entry.OverworldCategory);
        WriteOptionalString(writer, "maturity", entry.Maturity);
        WriteOptionalString(writer, "tableId", entry.TableId);
        WriteOptionalNumber(writer, "mapId", entry.MapId);
        WriteOptionalString(writer, "unknownStepResult", entry.UnknownStepResult);
        WriteStringArray(writer, "scriptSteps", entry.ScriptSteps);
        WriteStringArray(writer, "phaseIds", entry.PhaseIds);
        WriteStringArray(writer, "branchTargets", entry.BranchTargets);
        if (entry.ScriptNodes.Count > 0)
        {
            writer.WriteStartArray("scriptNodes");
            foreach (var node in entry.ScriptNodes)
            {
                writer.WriteStartObject();
                writer.WriteString("id", node.Id);
                writer.WriteString("scriptKey", node.ScriptKey);
                writer.WriteString("scriptStep", node.ScriptStep);
                if (node.ScriptTimeoutSec is { } timeout)
                    writer.WriteNumber("scriptTimeoutSec", timeout);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        if (entry.Files.Count > 0)
        {
            writer.WriteStartArray("files");
            foreach (var file in entry.Files)
            {
                writer.WriteStartObject();
                writer.WriteString("path", file.Path);
                writer.WriteString("sha256", file.Sha256);
                if (file.PhaseIds is { Count: > 0 })
                    WriteStringArray(writer, "phaseIds", file.PhaseIds);
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
        }

        writer.WriteEndObject();
    }

    private static void WriteOptionalString(Utf8JsonWriter writer, string name, string? value)
    {
        if (value is not null)
            writer.WriteString(name, value);
    }

    private static void WriteOptionalNumber(Utf8JsonWriter writer, string name, uint? value)
    {
        if (value is { } number)
            writer.WriteNumber(name, number);
    }

    private static void WriteStringArray(Utf8JsonWriter writer, string name, IReadOnlyList<string> values)
    {
        if (values.Count == 0)
            return;
        writer.WriteStartArray(name);
        foreach (var value in values)
            writer.WriteStringValue(value);
        writer.WriteEndArray();
    }
}
