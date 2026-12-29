using System.Buffers.Binary;
using System.Numerics;

namespace AEAssist4.DutyDataGen.Lumina;

/// <summary>list.pcb 中的单个地形瓦片条目。</summary>
internal readonly record struct PcbListEntry(int Id, Vector3 Min, Vector3 Max);

/// <summary>terrain.tera 头部与瓦片网格元数据。</summary>
internal sealed record TerrainTeraInfo(
    uint Version,
    int PlateCount,
    uint PlateSize,
    (short X, short Z)[] Plates);

/// <summary>世界空间静态碰撞三角形。</summary>
internal readonly record struct CollisionTriangle(
    Vector3 A,
    Vector3 B,
    Vector3 C,
    Vector3 Normal,
    uint MaterialFlags,
    bool IsWater,
    bool IsDynamicSgb,
    int SourceId);

/// <summary>LGB/SGB 中的 PushPlayerOut 或触发碰撞盒。</summary>
internal sealed record CollisionBoxVolume(
    string Source,
    string LayerName,
    string Name,
    uint InstanceId,
    string Shape,
    bool PushPlayerOut,
    bool Enabled,
    bool IsControllableSgb,
    Vector3 WorldCenter,
    Vector3 Scale,
    Matrix4x4 WorldToLocal);

/// <summary>单次 PCB 解析统计信息。</summary>
internal sealed class PcbParseStats
{
    public int InternalNodes { get; set; }
    public int LeafNodes { get; set; }
    public int Triangles { get; set; }
    public int DegenerateSkipped { get; set; }
    public int BadOffsets { get; set; }
}

/// <summary>
/// FFXIV 静态碰撞二进制（list.pcb、资源 PCB 与 terrain.tera）纯解析器，零 Lumina 依赖。
/// </summary>
internal static class PcbCollisionParser
{
    public const int ListHeaderSize = 0x20;
    public const int ListEntrySize = 0x20;
    public const int ResourceHeaderSize = 0x18;
    public const int InternalNodeMinSize = 0x20;
    public const int LeafHeaderSize = 0x28;
    public const int TeraHeaderSize = 0x34;
    public const uint WaterMaterialFlag = 0x380Du;

    /// <summary>判定材质标志是否为浅水/水面（如 0x380D）。</summary>
    public static bool IsWaterMaterial(uint materialFlags) =>
        materialFlags == WaterMaterialFlag || (materialFlags & 0xFFFFu) == WaterMaterialFlag;

    /// <summary>按 FFXIV 行主序 SRT 构建局部到世界变换矩阵。</summary>
    public static Matrix4x4 BuildTransformMatrix(Vector3 translation, Vector3 rotationRad, Vector3 scale) =>
        Matrix4x4.CreateScale(scale.X, scale.Y, scale.Z)
        * Matrix4x4.CreateRotationX(rotationRad.X)
        * Matrix4x4.CreateRotationY(rotationRad.Y)
        * Matrix4x4.CreateRotationZ(rotationRad.Z)
        * Matrix4x4.CreateTranslation(translation.X, translation.Y, translation.Z);

    /// <summary>解析 bg/{zoneDir}/collision/list.pcb。</summary>
    public static List<PcbListEntry> ParseListPcb(ReadOnlySpan<byte> data)
    {
        var entries = new List<PcbListEntry>();
        if (data.Length < ListHeaderSize)
            return entries;

        var count = BinaryPrimitives.ReadInt32LittleEndian(data);
        if (count <= 0)
            return entries;

        var maxPossible = (data.Length - ListHeaderSize) / ListEntrySize;
        if (count > maxPossible)
            count = maxPossible;

        entries.Capacity = count;
        var offset = ListHeaderSize;
        for (var i = 0; i < count; i++, offset += ListEntrySize)
        {
            var id = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(offset, 4));
            var min = ReadVector3(data, offset + 0x04);
            var max = ReadVector3(data, offset + 0x10);
            entries.Add(new PcbListEntry(id, min, max));
        }

        return entries;
    }

    /// <summary>解析 bg/{zoneDir}/bgplate/terrain.tera 头部与瓦片网格。</summary>
    public static TerrainTeraInfo? ParseTerrainTera(ReadOnlySpan<byte> data)
    {
        if (data.Length < TeraHeaderSize)
            return null;

        var version = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(0x00, 4));
        var plateCount = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(0x04, 4));
        var plateSize = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(0x08, 4));
        if (plateCount < 0)
            return null;

        var maxPlates = (data.Length - TeraHeaderSize) / 4;
        var actualCount = Math.Min(plateCount, maxPlates);
        var plates = new (short X, short Z)[actualCount];
        var off = TeraHeaderSize;
        for (var i = 0; i < actualCount; i++, off += 4)
        {
            var px = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off, 2));
            var pz = BinaryPrimitives.ReadInt16LittleEndian(data.Slice(off + 2, 2));
            plates[i] = (px, pz);
        }

        return new TerrainTeraInfo(version, plateCount, plateSize, plates);
    }

    /// <summary>将单个资源 PCB（tr*.pcb 或资产 .pcb）解码并变换到世界空间。</summary>
    public static void ParseResourcePcb(
        ReadOnlySpan<byte> data,
        Matrix4x4 worldTransform,
        int sourceId,
        bool isDynamicSgb,
        List<CollisionTriangle> output,
        PcbParseStats? stats = null)
    {
        if (data.Length < ResourceHeaderSize)
            return;

        var magic = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(0x00, 4));
        var version = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(0x04, 4));
        var totalPolys = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(0x0C, 4));
        if (magic != 0 || version != 1 || totalPolys <= 0)
            return;

        var flipWinding = worldTransform.GetDeterminant() < 0f;
        var stack = new Stack<(int Offset, int EndLimit)>(64);
        stack.Push((ResourceHeaderSize, data.Length));

        var localVerts = new List<Vector3>(256);

        while (stack.Count > 0)
        {
            var (off, endLimit) = stack.Pop();
            if (off < ResourceHeaderSize || endLimit > data.Length || endLimit - off < 0x20)
            {
                if (stats is not null) stats.BadOffsets++;
                continue;
            }

            var nodeMagic = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(off, 4));
            if (nodeMagic != 0)
            {
                if (stats is not null) stats.InternalNodes++;
                var leftOffset = nodeMagic;
                var rightOffset = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(off + 0x04, 4));

                var leftStart = off + leftOffset;
                var rightStart = off + rightOffset;

                if (leftOffset < InternalNodeMinSize || rightOffset <= leftOffset || rightStart >= endLimit)
                {
                    if (stats is not null) stats.BadOffsets++;
                    continue;
                }

                // Push right first so traversal visits left before right deterministically.
                stack.Push((rightStart, endLimit));
                stack.Push((leftStart, rightStart));
                continue;
            }

            if (endLimit - off < LeafHeaderSize)
            {
                if (stats is not null) stats.BadOffsets++;
                continue;
            }

            if (stats is not null) stats.LeafNodes++;

            var min = ReadVector3(data, off + 0x08);
            var max = ReadVector3(data, off + 0x14);
            var span = max - min;

            var numVertsI16 = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(off + 0x20, 2));
            var numPolys = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(off + 0x22, 2));
            var numVertsF32 = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(off + 0x24, 2));

            var vertsF32Off = off + LeafHeaderSize;
            var vertsI16Off = vertsF32Off + numVertsF32 * 12;
            var polysOff = vertsI16Off + numVertsI16 * 6;
            var calcEnd = polysOff + numPolys * 12;

            if (calcEnd > endLimit || calcEnd < off)
            {
                if (stats is not null) stats.BadOffsets++;
                continue;
            }

            var totalVerts = numVertsF32 + numVertsI16;
            localVerts.Clear();
            if (localVerts.Capacity < totalVerts)
                localVerts.Capacity = totalVerts;

            for (var i = 0; i < numVertsF32; i++)
            {
                var p = ReadVector3(data, vertsF32Off + i * 12);
                localVerts.Add(Vector3.Transform(p, worldTransform));
            }

            const float invU16 = 1f / 65535f;
            for (var i = 0; i < numVertsI16; i++)
            {
                var vo = vertsI16Off + i * 6;
                var qx = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(vo, 2));
                var qy = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(vo + 2, 2));
                var qz = BinaryPrimitives.ReadUInt16LittleEndian(data.Slice(vo + 4, 2));
                var p = new Vector3(
                    min.X + span.X * (qx * invU16),
                    min.Y + span.Y * (qy * invU16),
                    min.Z + span.Z * (qz * invU16));
                localVerts.Add(Vector3.Transform(p, worldTransform));
            }

            for (var i = 0; i < numPolys; i++)
            {
                var po = polysOff + i * 12;
                var i0 = data[po];
                var i1 = data[po + 1];
                var i2 = data[po + 2];
                if (i0 >= totalVerts || i1 >= totalVerts || i2 >= totalVerts)
                {
                    if (stats is not null) stats.BadOffsets++;
                    continue;
                }

                var a = localVerts[i0];
                var b = flipWinding ? localVerts[i2] : localVerts[i1];
                var c = flipWinding ? localVerts[i1] : localVerts[i2];
                var cross = Vector3.Cross(b - a, c - a);
                var lenSq = cross.LengthSquared();
                if (!float.IsFinite(lenSq) || lenSq < 1e-10f)
                {
                    if (stats is not null) stats.DegenerateSkipped++;
                    continue;
                }

                var normal = cross / MathF.Sqrt(lenSq);
                if (!IsFinite(a) || !IsFinite(b) || !IsFinite(c) || !IsFinite(normal))
                {
                    if (stats is not null) stats.DegenerateSkipped++;
                    continue;
                }

                var mat = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(po + 4, 4));
                output.Add(new CollisionTriangle(
                    a,
                    b,
                    c,
                    normal,
                    mat,
                    IsWaterMaterial(mat),
                    isDynamicSgb,
                    sourceId));

                if (stats is not null) stats.Triangles++;
            }
        }
    }

    /// <summary>检测点是否位于碰撞盒体内（TriggerBoxShape 按单位半尺寸 [-1, 1] 或圆柱/球判定）。</summary>
    public static bool ContainsPoint(CollisionBoxVolume box, Vector3 worldPoint, float insetMargin = 0f)
    {
        var local = Vector3.Transform(worldPoint, box.WorldToLocal);
        if (!IsFinite(local))
            return false;

        var shape = box.Shape;
        var sx = MathF.Max(MathF.Abs(box.Scale.X), 1e-4f);
        var sy = MathF.Max(MathF.Abs(box.Scale.Y), 1e-4f);
        var sz = MathF.Max(MathF.Abs(box.Scale.Z), 1e-4f);
        var mx = insetMargin / sx;
        var my = insetMargin / sy;
        var mz = insetMargin / sz;

        if (shape.Contains("Cylinder", StringComparison.OrdinalIgnoreCase))
        {
            var r = MathF.Max(0f, 1f - MathF.Max(mx, mz));
            return MathF.Abs(local.Y) <= MathF.Max(0f, 1f - my)
                   && (local.X * local.X + local.Z * local.Z) <= r * r;
        }

        if (shape.Contains("Sphere", StringComparison.OrdinalIgnoreCase))
        {
            var r = MathF.Max(0f, 1f - MathF.Max(mx, MathF.Max(my, mz)));
            return local.LengthSquared() <= r * r;
        }

        if (shape.Contains("Board", StringComparison.OrdinalIgnoreCase))
        {
            return MathF.Abs(local.X) <= MathF.Max(0f, 1f - mx)
                   && MathF.Abs(local.Y) <= MathF.Max(0f, 1f - my)
                   && MathF.Abs(local.Z) <= 0.15f;
        }

        if (shape.Contains("Mesh", StringComparison.OrdinalIgnoreCase))
            return false;

        // Default Box shape: local unit cube [-1, 1]^3.
        return MathF.Abs(local.X) <= MathF.Max(0f, 1f - mx)
               && MathF.Abs(local.Y) <= MathF.Max(0f, 1f - my)
               && MathF.Abs(local.Z) <= MathF.Max(0f, 1f - mz);
    }

    private static Vector3 ReadVector3(ReadOnlySpan<byte> data, int offset) =>
        new(
            BinaryPrimitives.ReadSingleLittleEndian(data.Slice(offset, 4)),
            BinaryPrimitives.ReadSingleLittleEndian(data.Slice(offset + 4, 4)),
            BinaryPrimitives.ReadSingleLittleEndian(data.Slice(offset + 8, 4)));

    private static bool IsFinite(Vector3 v) =>
        float.IsFinite(v.X) && float.IsFinite(v.Y) && float.IsFinite(v.Z);
}
