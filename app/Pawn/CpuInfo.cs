using Microsoft.Win32;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics.X86;

namespace PawnIO
{
    public static class CpuInfo
    {
        public static readonly bool IsAMD = DetectAMD();

        private static bool DetectAMD()
        {
            if (!X86Base.IsSupported || RuntimeInformation.OSArchitecture != Architecture.X64) return false;
            var (_, ebx, ecx, edx) = X86Base.CpuId(0, 0);

            Span<uint> regs = stackalloc uint[] { (uint)ebx, (uint)edx, (uint)ecx };
            return MemoryMarshal.Cast<uint, byte>(regs).SequenceEqual("AuthenticAMD"u8);
        }


        private const string CpuRegKey = @"HARDWARE\DESCRIPTION\System\CentralProcessor\0";

        private static readonly Lazy<(string Name, string Caption)> _data =
            new Lazy<(string, string)>(Load, LazyThreadSafetyMode.ExecutionAndPublication);

        public static string Name    => _data.Value.Name;
        public static string Caption => _data.Value.Caption;

        // CPU undervolting / temperature limits.
        // GZ302EA (Ryzen AI MAX+ 395) custom build: limits fully unlocked.
        // CPU Curve Optimizer floor lowered from -40 to -60.
        // Temperature ceiling raised from 96 to 99.
        public const int MinCPUUV    = -60;
        public const int MaxCPUUV    = 0;
        public const int MinIGPUUV   = -50;
        public const int MaxIGPUUV   = 0;
        public const int MinTemp     = 75;
        public const int DefaultTemp = 100;

        public static bool IsSupportedUV()
            => Name.Contains("RYZEN AI MAX") ||
               Name.Contains("Ryzen AI 9")   ||
               Name.Contains("Ryzen 9")      ||
               Name.Contains("4900H")        ||
               Name.Contains("4800H")        ||
               Name.Contains("4600H");

        public static bool IsSupportedUViGPU() => Name.Contains("6900H") || Name.Contains("RYZEN AI MAX");

        private static (string Name, string Caption) Load()
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(CpuRegKey);
                if (key is not null)
                {
                    var name = key.GetValue("ProcessorNameString")?.ToString()?.Trim() ?? string.Empty;
                    var caption = key.GetValue("Identifier")?.ToString()?.Trim() ?? string.Empty;
                    return (name, caption);
                }
            }
            catch { }

            return (string.Empty, string.Empty);
        }
    }
}
