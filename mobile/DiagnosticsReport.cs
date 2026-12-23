using BeniCorn.Core.Memory;
using BeniCorn.Cpu;

namespace BeniCorn.Mobile;

internal static class DiagnosticsReport
{
    public static string Create()
    {
        var memory = new GuestMemory();
        memory.Map(0x10000, 0x1000, GuestMemoryPermissions.Read | GuestMemoryPermissions.Write);
        memory.WriteUInt32(0x10000, 0xBE41);
        var memoryOk = memory.ReadUInt32(0x10000) == 0xBE41;

        var lines = new List<string>
        {
            "BeniCorn 0.3.0-preview",
            "Diagnostics only: this build cannot run Windows Phone apps.",
            "",
            $"Guest memory: {(memoryOk ? "OK" : "FAILED")}"
        };
        lines.AddRange(CpuBackendFactory.Probe()
            .Select(s => $"{s.Kind}: {(s.Available ? "available" : "not available")}"));
        return string.Join('\n', lines);
    }
}
