namespace AEAssist4.Mechanics;

/// <summary>匈牙利算法 8×8 零分配精确线性分配求解器（自 CombinatorialSlotSolver 拆离）。</summary>
internal static class SlotSolverAlgorithms
{
    public static float SolveHungarian(ReadOnlySpan<float> costMatrix, int n, Span<int> outAssign)
    {
        if (n <= 0)
            return 0f;

        // Jonker-Volgenant / Kuhn-Munkres 经典 O(n^3) 栈上零分配实现（n <= 8）。
        Span<float> u = stackalloc float[n + 1];
        Span<float> v = stackalloc float[n + 1];
        Span<int> p = stackalloc int[n + 1];
        Span<int> way = stackalloc int[n + 1];
        Span<float> minv = stackalloc float[n + 1];
        Span<bool> used = stackalloc bool[n + 1];
        u.Clear();
        v.Clear();
        p.Clear();

        for (var i = 1; i <= n; i++)
        {
            p[0] = i;
            var j0 = 0;
            minv.Fill(float.PositiveInfinity);
            used.Clear();

            do
            {
                used[j0] = true;
                var i0 = p[j0];
                var delta = float.PositiveInfinity;
                var j1 = 0;

                for (var j = 1; j <= n; j++)
                {
                    if (used[j]) continue;
                    var cur = costMatrix[((i0 - 1) * n) + (j - 1)] - u[i0] - v[j];
                    if (cur < minv[j]) { minv[j] = cur; way[j] = j0; }
                    if (minv[j] < delta) { delta = minv[j]; j1 = j; }
                }

                // 没有可达的未访问列时无法继续增广，回到哨兵列 0 会无限循环。
                if (j1 == 0 || !float.IsFinite(delta))
                    return float.PositiveInfinity;

                for (var j = 0; j <= n; j++)
                {
                    if (used[j]) { u[p[j]] += delta; v[j] -= delta; }
                    else minv[j] -= delta;
                }
                j0 = j1;
            }
            while (p[j0] != 0);

            do
            {
                var j1 = way[j0];
                p[j0] = p[j1];
                j0 = j1;
            }
            while (j0 != 0);
        }

        for (var j = 1; j <= n; j++)
        {
            if (p[j] > 0)
                outAssign[p[j] - 1] = j - 1;
        }

        var total = 0f;
        for (var i = 0; i < n; i++)
        {
            var slot = outAssign[i];
            if ((uint)slot < (uint)n)
                total += costMatrix[(i * n) + slot];
        }
        return total;
    }
}
