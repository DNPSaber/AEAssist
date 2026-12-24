using System.Runtime.InteropServices;

namespace AEAssist4.Framework.MemApi;

// 原生战斗回调的进程内有界复制；无效地址交给系统拒绝。
internal static unsafe class NativeCaptureMemory
{
    private const uint Committed = 0x1000;
    private const uint Guarded = 0x100;
    private static readonly nint Process = OperatingSystem.IsWindows() ? GetCurrentProcess() : nint.Zero;

    public static bool IsExecutable(nint address) =>
        OperatingSystem.IsWindows()
        && address != 0
        && VirtualQuery(address, out var region, (nuint)sizeof(MemoryRegion)) != 0
        && region.State == Committed && (region.Protect & Guarded) == 0
        && (region.Protect & 0xFF) is 0x20 or 0x40 or 0x80;

    public static bool TryCopy<T>(T* source, Span<T> destination) where T : unmanaged
    {
        if (source == null || destination.IsEmpty)
            return false;
        if (!OperatingSystem.IsWindows())
        {
            // 非 Windows 仅用于无头测试读取托管/栈地址，跳过空页指针。
            if ((nuint)source < 0x10000)
                return false;
            new ReadOnlySpan<T>(source, destination.Length).CopyTo(destination);
            return true;
        }
        nuint size;
        try
        {
            size = checked((nuint)destination.Length * (nuint)sizeof(T));
        }
        catch (OverflowException)
        {
            return false;
        }
        fixed (T* buffer = destination)
            return ReadProcessMemory(Process, source, buffer, size, out var read) && read == size;
    }

    // Windows x64 的 MEMORY_BASIC_INFORMATION；连续布局由系统填充。
    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryRegion
    {
        public nint BaseAddress;
        public nint AllocationBase;
        public uint AllocationProtect;
        public nuint RegionSize;
        public uint State;
        public uint Protect;
        public uint Type;
    }

    [DllImport("kernel32.dll")]
    private static extern nint GetCurrentProcess();

    [DllImport("kernel32.dll")]
    private static extern nuint VirtualQuery(nint address, out MemoryRegion region, nuint length);

    [DllImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ReadProcessMemory(nint process, void* address, void* buffer, nuint length, out nuint bytesRead);
}
