using System.Runtime.InteropServices;

namespace LegendsIdleLauncher;

// One native PDH query per active sampling session. All handles belong to that query.
internal sealed class HardwareUsage : IDisposable
{
    private const uint DoubleFormat = 0x200;
    private const uint MoreData = 0x800007D2;
    private nint _query;
    private readonly nint _cpu, _gpu;

    [StructLayout(LayoutKind.Sequential)]
    private struct Value
    {
        public uint Status;
        public double Number;
        public readonly bool Valid => Status <= 1 && double.IsFinite(Number);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Item
    {
        public nint Name;
        public Value Sample;
    }

    [DllImport("pdh.dll")]
    private static extern uint PdhOpenQueryW(nint source, nuint data, out nint query);
    [DllImport("pdh.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern uint PdhAddEnglishCounterW(nint query, string path, nuint data, out nint counter);
    [DllImport("pdh.dll")]
    private static extern uint PdhCollectQueryData(nint query);
    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterValue(nint counter, uint format, nint type, out Value value);
    [DllImport("pdh.dll")]
    private static extern uint PdhGetFormattedCounterArrayW(nint counter, uint format, ref uint bytes, out uint count, nint items);
    [DllImport("pdh.dll")]
    private static extern uint PdhCloseQuery(nint query);

    public HardwareUsage(bool cpu, bool gpu)
    {
        if (PdhOpenQueryW(0, 0, out var query) != 0) return;
        _query = query;
        if (cpu) _cpu = Add(@"\Processor(_Total)\% Processor Time");
        if (gpu) _gpu = Add(@"\GPU Engine(*)\Utilization Percentage");
        PdhCollectQueryData(_query);
    }

    private nint Add(string path) =>
        PdhAddEnglishCounterW(_query, path, 0, out var counter) == 0 ? counter : 0;

    public (double? Cpu, double? Gpu) Read()
    {
        if (_query == 0 || PdhCollectQueryData(_query) != 0) return (null, null);
        double? cpu = _cpu != 0 && PdhGetFormattedCounterValue(_cpu, DoubleFormat, 0, out var v) == 0 && v.Valid
            ? Math.Clamp(v.Number, 0, 100) : null;
        return (cpu, _gpu == 0 ? null : ReadGpu());
    }

    private double? ReadGpu()
    {
        uint bytes = 0;
        if (PdhGetFormattedCounterArrayW(_gpu, DoubleFormat, ref bytes, out _, 0) != MoreData ||
            bytes is 0 or > 16 * 1024 * 1024) return null;
        var buffer = Marshal.AllocHGlobal((int)bytes);
        try
        {
            int stride = Marshal.SizeOf<Item>();
            if (PdhGetFormattedCounterArrayW(_gpu, DoubleFormat, ref bytes, out uint count, buffer) != 0 ||
                count > bytes / stride) return null;
            // Each process contributes a separate instance to the same physical engine.
            var engines = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<Item>(buffer + i * stride);
                if (!item.Sample.Valid || Marshal.PtrToStringUni(item.Name) is not { } name) continue;
                int start = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
                if (start < 0) continue;
                string engine = name[start..];
                engines[engine] = engines.GetValueOrDefault(engine) + item.Sample.Number;
            }
            return engines.Count == 0 ? null : Math.Clamp(engines.Values.Max(), 0, 100);
        }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    public void Dispose()
    {
        if (_query != 0) PdhCloseQuery(_query);
        _query = 0;
    }
}
