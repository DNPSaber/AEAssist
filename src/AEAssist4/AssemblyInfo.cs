using System.Runtime.CompilerServices;

[assembly: InternalsVisibleTo("AEAssist4.CombatRoutine.Tests")]
[assembly: InternalsVisibleTo("AEAssist4.NativeLayout.Tests")]
[assembly: InternalsVisibleTo("AEAssist4.CombatRoutine.Benchmarks")]
// 模拟器是同一解决方案里的离线宿主，直接加载 Core。放开可见性是为了让它能直接调窗口的 Draw()
// 内容，而不是把宿主窗口的布局再复制一份（MainWindow 当初就是这么被迫复制的）。
[assembly: InternalsVisibleTo("AEAssist4.Simulator")]
