// Command line front end for ZenStates-Core.
//
// ZenStates talks to the SMU through PawnIO and has no vendor-specific
// dependencies, so it works on any AMD APU. G-Helper cannot be used on
// non-ASUS hardware because its ACPI layer needs the ASUS WMI interface.
//
// Build:  dotnet build -c Release
// Run:    phoenix-cli <command> [args]

using System;
using System.Globalization;
using System.Linq;
using ZenStates.Core;

namespace PhoenixCli
{
    internal static class Program
    {
        private static Cpu _cpu;

        private static int Main(string[] args)
        {
            if (args.Length == 0 || args[0] == "-h" || args[0] == "--help" || args[0] == "help")
            {
                Usage();
                return 0;
            }

            try
            {
                _cpu = new Cpu(new CoreOptions { LoadInpOutDriver = false, SpdLoadInBackground = false });
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("init failed: " + ex.Message);
                Console.Error.WriteLine("needs admin rights and PawnIO installed");
                return 2;
            }

            try
            {
                return Dispatch(args);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("error: " + ex.Message);
                return 5;
            }
            finally
            {
                _cpu.Dispose();
            }
        }

        private static int Dispatch(string[] args)
        {
            string cmd = args[0].ToLowerInvariant();
            string sub = args.Length > 1 ? args[1].ToLowerInvariant() : "";

            switch (cmd)
            {
                case "info":
                    return Info();

                case "gpu-co":
                    return GpuCo(sub, args);

                case "cpu-co":
                    return CpuCo(sub, args);

                case "ppt":
                    return Ppt(sub, args);

                case "tdc":
                    return Current(sub, args, "tdc");

                case "edc":
                    return Current(sub, args, "edc");

                case "temp":
                    return Temp(sub, args);

                case "fused":
                    return Fused();

                case "pm":
                    return PmTable(args);

                case "raw":
                    return Raw(args);

                default:
                    Console.Error.WriteLine("unknown command: " + cmd);
                    Usage();
                    return 1;
            }
        }

        // ---------------------------------------------------------------- info

        private static int Info()
        {
            var i = _cpu.info;
            Console.WriteLine("CPU       : " + i.cpuName);
            Console.WriteLine("Vendor    : " + i.vendor);
            Console.WriteLine("Family    : " + i.family);
            Console.WriteLine("CodeName  : " + i.codeName);
            Console.WriteLine("Package   : " + i.packageType);
            Console.WriteLine("Cores     : {0} physical / {1} logical", i.topology.physicalCores, i.topology.logicalCores);
            Console.WriteLine("SMU type  : " + i.smuType);
            Console.WriteLine("SMU ver   : {0}.{1}.{2}",
                _cpu.smu.Version >> 16, (_cpu.smu.Version >> 8) & 0xFF, _cpu.smu.Version & 0xFF);
            Console.WriteLine("Table ver : 0x" + _cpu.smu.TableVersion.ToString("X6"));

            Console.WriteLine();
            Console.WriteLine("mailbox addresses:");
            DumpMailbox("PSMU", _cpu.smu.Rsmu);
            DumpMailbox("MP1 ", _cpu.smu.Mp1Smu);

            Console.WriteLine();
            Console.WriteLine("PawnIO    : " + (PawnIo.PawnIo.IsInstalled ? "installed" : "missing"));
            if (_cpu.InitErrors != null && _cpu.InitErrors.Count > 0)
            {
                Console.WriteLine();
                Console.WriteLine("init warnings:");
                foreach (var e in _cpu.InitErrors)
                    Console.WriteLine("  " + e);
            }
            return 0;
        }

        private static void DumpMailbox(string label, object mailbox)
        {
            if (mailbox == null) { Console.WriteLine("  {0}  (not available)", label); return; }
            var t = mailbox.GetType();
            var msg = t.GetProperty("SMU_ADDR_MSG")?.GetValue(mailbox);
            var rsp = t.GetProperty("SMU_ADDR_RSP")?.GetValue(mailbox);
            var arg = t.GetProperty("SMU_ADDR_ARG")?.GetValue(mailbox);
            Console.WriteLine("  {0}  MSG=0x{1:X8} RSP=0x{2:X8} ARG=0x{3:X8}", label, msg, rsp, arg);
        }

        // ------------------------------------------------------------ GPU CO

        private static int GpuCo(string sub, string[] args)
        {
            if (sub == "get" || sub == "")
            {
                uint? v = _cpu.GetGpuPsmMargin();
                if (v == null) { Console.WriteLine("GPU CO read failed"); return 3; }
                Console.WriteLine("GPU CO = " + ToMargin(v.Value));
                return 0;
            }

            if (sub == "set")
            {
                int m = ParseInt(args, 2, "margin");
                bool ok = _cpu.SetGpuPsmMargin(m);
                Console.WriteLine("set GPU CO {0} -> {1}", m, ok ? "OK" : "FAILED");
                if (ok)
                {
                    uint? back = _cpu.GetGpuPsmMargin();
                    Console.WriteLine("read back: {0}", back == null ? "failed" : ToMargin(back.Value).ToString());
                }
                return ok ? 0 : 4;
            }

            Console.Error.WriteLine("usage: gpu-co get | gpu-co set <margin>");
            return 1;
        }

        // ------------------------------------------------------------ CPU CO

        private static int CpuCo(string sub, string[] args)
        {
            switch (sub)
            {
                case "set-all":
                {
                    int m = ParseInt(args, 2, "margin");
                    bool ok = _cpu.SetPsmMarginAllCores(m);
                    Console.WriteLine("set all-core CO {0} -> {1}", m, ok ? "OK" : "FAILED");
                    return ok ? 0 : 4;
                }

                case "set-core":
                {
                    int core = ParseInt(args, 2, "core");
                    int m = ParseInt(args, 3, "margin");
                    bool ok = _cpu.SetPsmMarginSingleCore((uint)core, m);
                    Console.WriteLine("set core {0} CO {1} -> {2}", core, m, ok ? "OK" : "FAILED");
                    return ok ? 0 : 4;
                }

                case "get-core":
                {
                    int core = ParseInt(args, 2, "core");
                    uint? v = _cpu.GetPsmMarginSingleCore((uint)core);
                    if (v == null) { Console.WriteLine("core {0} CO read failed", core); return 3; }
                    Console.WriteLine("core {0} CO = {1}  (raw 0x{2:X8})", core, ToMargin(v.Value), v.Value);
                    return 0;
                }

                case "sweep":
                {
                    // Writes a range of margins and reads each one back, so the
                    // effect is visible without an external voltage readout.
                    int lo = args.Length > 2 ? int.Parse(args[2]) : 0;
                    int hi = args.Length > 3 ? int.Parse(args[3]) : -50;
                    int step = args.Length > 4 ? Math.Abs(int.Parse(args[4])) : 10;
                    if (step == 0) step = 1;

                    Console.WriteLine("core  margin  readback");
                    for (int m = lo; hi < lo ? m >= hi : m <= hi; m += hi < lo ? -step : step)
                    {
                        bool ok = _cpu.SetPsmMarginAllCores(m);
                        uint? back = _cpu.GetPsmMarginSingleCore(0);
                        Console.WriteLine("  0   {0,5}  {1,-8} {2}",
                            m, ok ? "OK" : "FAILED",
                            back == null ? "read failed" : ToMargin(back.Value).ToString());
                        System.Threading.Thread.Sleep(300);
                    }
                    _cpu.SetPsmMarginAllCores(0);
                    Console.WriteLine("restored to 0");
                    return 0;
                }

                default:
                    Console.Error.WriteLine("usage: cpu-co set-all <m> | set-core <core> <m> | get-core <core> | sweep [lo hi step]");
                    return 1;
            }
        }

        // --------------------------------------------------------------- PPT

        private static int Ppt(string sub, string[] args)
        {
            // SetSmuLimit takes watts and multiplies by 1000 internally.
            switch (sub)
            {
                case "stapm":
                    return Report("SPL", _cpu.SetStapmLimit(Watts(args, 2)));
                case "fast":
                    return Report("fPPT", _cpu.SetFastLimit(Watts(args, 2)));
                case "slow":
                    return Report("sPPT", _cpu.SetSlowLimit(Watts(args, 2)));
                case "apu":
                    return Report("APU slow", _cpu.SetApuSlowLimit(Watts(args, 2)));
                default:
                    Console.Error.WriteLine("usage: ppt stapm|fast|slow|apu <watts>");
                    return 1;
            }
        }

        private static int Current(string sub, string[] args, string kind)
        {
            // TDC and EDC take amps through the same helper, which multiplies by
            // 1000 to get milliamps.
            bool isTdc = kind == "tdc";
            switch (sub)
            {
                case "vdd":
                    return Report((isTdc ? "TDC" : "EDC") + " VDD",
                        isTdc ? _cpu.SetTDCVDDLimit(Watts(args, 2)) : _cpu.SetEDCVDDLimit(Watts(args, 2)));
                case "soc":
                    return Report((isTdc ? "TDC" : "EDC") + " SoC",
                        isTdc ? _cpu.SetTDCSOCLimit(Watts(args, 2)) : _cpu.SetEDCSOCLimit(Watts(args, 2)));
                default:
                    Console.Error.WriteLine("usage: {0} vdd|soc <amps>", kind);
                    return 1;
            }
        }

        private static int Temp(string sub, string[] args)
        {
            switch (sub)
            {
                case "tctl":
                    return Report("Tctl", _cpu.SetTctlMax(Watts(args, 2)));
                default:
                    Console.Error.WriteLine("usage: temp tctl <celsius>");
                    return 1;
            }
        }

        private static int Report(string label, object status)
        {
            Console.WriteLine("{0} -> {1}", label, status);
            return status != null && status.ToString() == "OK" ? 0 : 4;
        }

        // ------------------------------------------------------------- fused

        private static int Fused()
        {
            var f = _cpu.GetPboFusedLimits();
            if (f == null) { Console.WriteLine("fused limits read failed"); return 3; }
            var v = f.Value;
            Console.WriteLine("SPL      : {0} W", v.PowerLimit);
            Console.WriteLine("sPPT     : {0} W", v.SlowLimit);
            Console.WriteLine("fPPT     : {0} W", v.FastLimit);
            Console.WriteLine("APU slow : {0} W", v.ApuSlowLimit);
            Console.WriteLine("TDC VDD  : {0} A", v.VrmVddTdcCurrent);
            Console.WriteLine("TDC SoC  : {0} A", v.VrmSocTdcCurrent);
            return 0;
        }

        // ---------------------------------------------------------- PM table

        private static int PmTable(string[] args)
        {
            var pt = _cpu.powerTable;
            if (pt == null) { Console.WriteLine("power table unavailable"); return 3; }

            var st = pt.Refresh();
            Console.WriteLine("refresh -> {0}", st);
            float[] t = pt.Table;
            if (t == null || t.Length == 0) { Console.WriteLine("table empty"); return 3; }

            int from = args.Length > 1 ? int.Parse(args[1]) : 0;
            int to = args.Length > 2 ? int.Parse(args[2]) : Math.Min(t.Length - 1, 63);
            to = Math.Min(to, t.Length - 1);

            Console.WriteLine("index  offset   value");
            for (int i = from; i <= to; i++)
                Console.WriteLine("[{0,3}]  0x{1:X4}   {2:G7}", i, i * 4, t[i]);
            return 0;
        }

        // --------------------------------------------------------------- raw

        private static int Raw(string[] args)
        {
            if (args.Length < 3)
            {
                Console.Error.WriteLine("usage: raw <cmd> <arg0> [arg1..arg5] [--mp1]");
                return 1;
            }

            uint cmd = ParseHex(args[1]);
            uint[] argv = new uint[6];
            bool mp1 = false;
            int slot = 0;

            for (int i = 2; i < args.Length; i++)
            {
                if (args[i] == "--mp1") { mp1 = true; continue; }
                if (args[i] == "--psmu") { mp1 = false; continue; }
                if (slot >= 6) { Console.Error.WriteLine("too many args, max 6"); return 1; }
                argv[slot++] = ParseHex(args[i]);
            }

            var st = mp1 ? _cpu.smu.SendMp1Command(cmd, ref argv) : _cpu.smu.SendRsmuCommand(cmd, ref argv);
            Console.WriteLine("{0} cmd=0x{1:X2} -> {2}", mp1 ? "MP1 " : "PSMU", cmd, st);
            for (int i = 0; i < argv.Length; i++)
                Console.WriteLine("   arg{0} = 0x{1:X8}  ({2})", i, argv[i], argv[i]);
            return st.ToString() == "OK" ? 0 : 4;
        }

        // ------------------------------------------------------------ helpers

        private static uint ParseHex(string s)
        {
            s = s.Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)) s = s.Substring(2);
            return uint.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        }

        private static int ParseInt(string[] args, int index, string name)
        {
            if (args.Length <= index)
                throw new ArgumentException("missing " + name);
            string s = args[index].Trim();
            if (s.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                return unchecked((int)ParseHex(s));
            return int.Parse(s, CultureInfo.InvariantCulture);
        }

        private static uint Watts(string[] args, int index)
        {
            return (uint)ParseInt(args, index, "value");
        }

        // Margins come back as a 16-bit two's complement value in the low half.
        private static int ToMargin(uint raw)
        {
            int lo = (int)(raw & 0xFFFF);
            return lo > 0x7FFF ? lo - 0x10000 : lo;
        }

        private static void Usage()
        {
            Console.WriteLine(@"phoenix-cli - SMU access through ZenStates-Core

  info                      CPU, SMU version, mailbox addresses
  fused                     PBO fused limits from the SMU

  gpu-co get                read GPU Curve Optimizer
  gpu-co set <margin>       write GPU CO, then read back

  cpu-co set-all <margin>   all-core CPU CO
  cpu-co set-core <c> <m>   single core CPU CO
  cpu-co get-core <c>       read one core
  cpu-co sweep [lo hi step] write a range and read each back

  ppt stapm|fast|slow|apu <watts>
  tdc vdd|soc <amps>
  edc vdd|soc <amps>
  temp tctl <celsius>

  pm [from to]              PM table floats by index
  raw <cmd> <arg0..arg5> [--mp1]

Margins are CO steps, typically -50..0. Do not change the GPU CO while
the GPU is under load.

Needs administrator rights and PawnIO installed.");
        }
    }
}
