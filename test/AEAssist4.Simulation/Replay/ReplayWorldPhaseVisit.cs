namespace AEAssist4.Simulation;

/// <summary>模拟世界在回放中观测到的一次阶段进入。</summary>
public readonly record struct ReplayWorldPhaseVisit(string PhaseId, long AtMs, long ElapsedMs);
