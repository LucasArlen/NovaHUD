using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace NovaHud
{
    public class SensorData
    {
        public bool HasGpu;
        public double GpuLoad, GpuTemp, GpuWatts, GpuMhz, VramUsed, VramTotal;
        public double CpuLoad, CpuGhz, RamUsed, RamTotal;
        public double CpuTemp, CpuWatts, CoreLoad;      // 0 = sem leitura; CoreLoad = núcleo mais ocupado
        public double GpuFan = -1, GpuFanRpm, GpuMemMhz, GpuPower; // GpuFan em %; GpuPower em % do limite de energia
        public string GpuName = "", CpuName = "";
    }

    // GPU pela NVML (vem com o driver da NVIDIA) ou, nas outras marcas, pelo Windows (GpuAny); CPU e RAM pelas APIs do Windows.
    // Nada aqui precisa de driver de kernel.
    public class Sensors : IDisposable
    {
        const double GB = 1024.0 * 1024 * 1024;
        readonly IntPtr gpu;
        readonly bool nvml;
        readonly bool gpuOk;
        readonly GpuAny any; // só quando não há placa NVIDIA
        long lastIdle, lastTotal;
        long[] lastCores;
        readonly CpuTemp cpuTemp = new CpuTemp();
        public bool WantCpuTemp; // só fala com o driver se o número for aparecer
        readonly string gpuName = "", cpuName = "";
        readonly double baseMhz;
        readonly IntPtr query, counter; // contador de desempenho: % do clock base

        public Sensors()
        {
            try
            {
                nvml = nvmlInit_v2() == 0;
                gpuOk = nvml && nvmlDeviceGetHandleByIndex_v2(0, out gpu) == 0;
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            ReadCpu();
            if (!gpuOk) any = new GpuAny();
            if (gpuOk)
            {
                StringBuilder n = new StringBuilder(96);
                if (nvmlDeviceGetName(gpu, n, 96) == 0) gpuName = n.ToString().Replace("NVIDIA ", "").Replace("GeForce ", "").Trim();
            }
            using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                if (k != null)
                {
                    string n = Convert.ToString(k.GetValue("ProcessorNameString", ""));
                    cpuName = ShortCpu(n);
                    cpuTemp.Intel = Convert.ToString(k.GetValue("VendorIdentifier", "")) == "GenuineIntel";
                    baseMhz = Convert.ToDouble(k.GetValue("~MHz", 0));
                }
            if (PdhOpenQueryW(null, IntPtr.Zero, out query) == 0)
            {
                PdhAddEnglishCounterW(query, @"\Processor Information(_Total)\% Processor Performance", IntPtr.Zero, out counter);
                PdhCollectQueryData(query);
            }
        }

        public static string ShortCpu(string n)
        {
            return Regex.Replace(n, @"\d+th Gen |AMD |Intel\(R\) |Core\(TM\) |\(R\)|\(TM\)| \d+-Core Processor| CPU.*| Processor| with Radeon.*| w/ Radeon.*", "").Trim();
        }

        double ReadGhz()
        {
            CounterValue v;
            if (counter == IntPtr.Zero || PdhCollectQueryData(query) != 0 ||
                PdhGetFormattedCounterValue(counter, 0x200 | 0x8000, IntPtr.Zero, out v) != 0) return 0;
            return v.Value / 100 * baseMhz / 1000;
        }

        public SensorData Read()
        {
            SensorData d = new SensorData();
            d.HasGpu = gpuOk;
            d.GpuName = gpuName;
            if (any != null) any.Read(d);
            if (gpuOk)
            {
                uint v;
                Utilization u;
                Memory m = new Memory();
                m.Version = (uint)Marshal.SizeOf(typeof(Memory)) | (2u << 24);
                if (nvmlDeviceGetUtilizationRates(gpu, out u) == 0) d.GpuLoad = u.Gpu;
                if (nvmlDeviceGetTemperature(gpu, 0, out v) == 0) d.GpuTemp = v;
                if (nvmlDeviceGetPowerUsage(gpu, out v) == 0) d.GpuWatts = v / 1000.0;
                if (nvmlDeviceGetClockInfo(gpu, 0, out v) == 0) d.GpuMhz = v;
                if (nvmlDeviceGetClockInfo(gpu, 2, out v) == 0) d.GpuMemMhz = v;
                if (nvmlDeviceGetFanSpeed(gpu, out v) == 0) d.GpuFan = v;
                if (nvmlDeviceGetEnforcedPowerLimit(gpu, out v) == 0 && v > 0) d.GpuPower = 100 * d.GpuWatts * 1000 / v;
                if (nvmlDeviceGetMemoryInfo_v2(gpu, ref m) == 0)
                {
                    d.VramUsed = m.Used / GB;
                    d.VramTotal = m.Total / GB;
                }
            }
            d.CpuLoad = ReadCpu();
            d.CoreLoad = ReadCores();
            if (WantCpuTemp) { d.CpuTemp = cpuTemp.Read(cpuName); d.CpuWatts = cpuTemp.Watts; }
            else cpuTemp.Close();
            d.CpuGhz = ReadGhz();
            d.CpuName = cpuName;
            MemStatus s = new MemStatus();
            s.Length = (uint)Marshal.SizeOf(typeof(MemStatus));
            if (GlobalMemoryStatusEx(ref s))
            {
                d.RamTotal = s.TotalPhys / GB;
                d.RamUsed = (s.TotalPhys - s.AvailPhys) / GB;
            }
            return d;
        }

        // Leitura rápida para o diagnóstico de travadas (10 vezes por segundo).
        public void Quick(ref Snapshot d)
        {
            MemStatus s = new MemStatus();
            s.Length = (uint)Marshal.SizeOf(typeof(MemStatus));
            d.RamFree = GlobalMemoryStatusEx(ref s) ? s.AvailPhys / (double)s.TotalPhys : 1;
            if (any != null) { any.Quick(ref d); return; }
            Utilization u;
            Memory m = new Memory();
            m.Version = (uint)Marshal.SizeOf(typeof(Memory)) | (2u << 24);
            ulong reasons;
            d.HasGpu = nvmlDeviceGetUtilizationRates(gpu, out u) == 0;
            d.GpuLoad = u.Gpu;
            if (nvmlDeviceGetMemoryInfo_v2(gpu, ref m) == 0 && m.Total > 0) d.VramUsed = m.Used / (double)m.Total;
            // Freio de hardware ou térmico. O limite normal de potência (0x4) não conta.
            if (nvmlDeviceGetCurrentClocksThrottleReasons(gpu, out reasons) == 0) d.Throttled = (reasons & 0xE8) != 0;
        }

        double ReadCpu()
        {
            long idle, kernel, user;
            if (!GetSystemTimes(out idle, out kernel, out user)) return 0;
            long total = kernel + user; // "kernel" já inclui o tempo ocioso
            long dt = total - lastTotal, di = idle - lastIdle;
            lastTotal = total;
            lastIdle = idle;
            return dt <= 0 ? 0 : Math.Max(0, Math.Min(100, 100.0 * (dt - di) / dt));
        }

        // Uso do núcleo lógico mais ocupado desde a leitura anterior.
        double ReadCores()
        {
            int n = Environment.ProcessorCount, got;
            long[] now = new long[n * 6]; // por núcleo: ocioso, kernel (inclui o ocioso), usuário e mais três
            if (NtQuerySystemInformation(8, now, now.Length * 8, out got) != 0) return 0;
            double top = 0;
            if (lastCores != null)
                for (int i = 0; i < got / 48; i++)
                {
                    long idle = now[i * 6] - lastCores[i * 6];
                    long all = now[i * 6 + 1] + now[i * 6 + 2] - lastCores[i * 6 + 1] - lastCores[i * 6 + 2];
                    if (all > 0) top = Math.Max(top, 100.0 * (all - idle) / all);
                }
            lastCores = now;
            return Math.Min(100, top);
        }

        public void Dispose()
        {
            cpuTemp.Dispose();
            if (nvml) nvmlShutdown();
            if (any != null) any.Dispose();
            if (query != IntPtr.Zero) PdhCloseQuery(query);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Utilization { public uint Gpu, Mem; }
        [StructLayout(LayoutKind.Sequential)]
        struct Memory { public uint Version; public ulong Total, Reserved, Free, Used; }
        [StructLayout(LayoutKind.Sequential)]
        struct MemStatus
        {
            public uint Length, Load;
            public ulong TotalPhys, AvailPhys, TotalPage, AvailPage, TotalVirt, AvailVirt, AvailExt;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CounterValue { public uint Status; public double Value; }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQueryW(string source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] static extern int PdhGetFormattedCounterValue(IntPtr counter, uint format, IntPtr type, out CounterValue v);
        [DllImport("pdh.dll")] static extern int PdhCloseQuery(IntPtr query);
        [DllImport("nvml.dll", CharSet = CharSet.Ansi)] static extern int nvmlDeviceGetName(IntPtr dev, StringBuilder name, uint length);
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int kind, [Out] long[] info, int size, out int got);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetFanSpeed(IntPtr dev, out uint percent);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetEnforcedPowerLimit(IntPtr dev, out uint mw);
        [DllImport("nvml.dll")] static extern int nvmlInit_v2();
        [DllImport("nvml.dll")] static extern int nvmlShutdown();
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetHandleByIndex_v2(uint i, out IntPtr dev);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetTemperature(IntPtr dev, int sensor, out uint t);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetUtilizationRates(IntPtr dev, out Utilization u);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetMemoryInfo_v2(IntPtr dev, ref Memory m);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetCurrentClocksThrottleReasons(IntPtr dev, out ulong reasons);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetPowerUsage(IntPtr dev, out uint mw);
        [DllImport("nvml.dll")] static extern int nvmlDeviceGetClockInfo(IntPtr dev, int type, out uint mhz);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemStatus s);
    }
}
