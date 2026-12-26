using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace NovaHud
{
    // Placa de vídeo de qualquer marca, pelos mesmos dados que o Gerenciador de Tarefas usa.
    // Nas AMD, o driver delas (ADL) completa com o consumo em watts e a ventoinha em %.
    // Cada driver informa o que quer: o que faltar fica em 0 e não aparece no overlay.
    public class GpuAny : IDisposable
    {
        const double GB = 1024.0 * 1024 * 1024;
        public readonly bool Ok;
        public readonly string Name = "";
        readonly uint vendor, device;
        readonly double vram;      // em GB; 0 = vídeo integrado, que usa a memória RAM
        readonly uint adapter;     // identificador do Windows para a placa
        readonly IntPtr query, engines, memory;
        readonly Amd amd;
        double load, used;         // última leitura, para o diagnóstico de travadas

        public GpuAny()
        {
            Desc best = new Desc();
            try { Ok = Find(out best); }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
            if (!Ok) return;
            vendor = best.Vendor;
            device = best.Device;
            Name = Short(best.Name);
            double gb = (ulong)best.Dedicated / GB;
            vram = gb >= 1 ? gb : 0;

            FromLuid open = new FromLuid();
            open.Low = best.LuidLow;
            open.High = best.LuidHigh;
            if (D3DKMTOpenAdapterFromLuid(ref open) == 0) adapter = open.Adapter;

            string luid = string.Format("luid_0x{0:X8}_0x{1:X8}_phys_0", best.LuidHigh, best.LuidLow);
            if (PdhOpenQueryW(null, IntPtr.Zero, out query) == 0)
            {
                PdhAddEnglishCounterW(query, @"\GPU Engine(*" + luid + @"*)\Utilization Percentage", IntPtr.Zero, out engines);
                PdhAddEnglishCounterW(query, @"\GPU Adapter Memory(" + luid + @"*)\Dedicated Usage", IntPtr.Zero, out memory);
                PdhCollectQueryData(query);
            }
            if (vendor == 0x1002) amd = Amd.Open(device);
        }

        // A placa com mais memória própria: num notebook, é a dedicada.
        static bool Find(out Desc best)
        {
            best = new Desc();
            bool found = false;
            Guid id = new Guid("770aae78-f26f-4dba-a829-253c83d1b387"); // IDXGIFactory1
            IntPtr factory;
            if (CreateDXGIFactory1(ref id, out factory) != 0) return false;
            IntPtr a;
            for (uint i = 0; Method<EnumAdapters>(factory, 12)(factory, i, out a) == 0; i++)
            {
                Desc d;
                if (Method<GetDesc>(a, 10)(a, out d) == 0 && (d.Flags & 2) == 0 && // 2 = desenhada por software
                    (!found || (ulong)d.Dedicated > (ulong)best.Dedicated)) { best = d; found = true; }
                Marshal.Release(a);
            }
            Marshal.Release(factory);
            return found;
        }

        public static string Short(string name)
        {
            foreach (string s in new string[] { "(R)", "(TM)", "NVIDIA ", "GeForce ", "AMD ", "Intel ", "Graphics", "Radeon RX" })
                name = name.Replace(s, s == "Radeon RX" ? "RX" : "");
            name = name.Replace("  ", " ").Trim();
            return name == "" ? "GPU" : name;
        }

        public void Read(SensorData d)
        {
            d.HasGpu = Ok;
            d.GpuName = Name;
            if (!Ok) return;
            if (query != IntPtr.Zero && PdhCollectQueryData(query) == 0)
            {
                load = Busiest(Values(engines));
                double bytes = 0;
                foreach (KeyValuePair<string, double> v in Values(memory)) bytes += v.Value;
                used = bytes / GB;
            }
            d.GpuLoad = load;
            d.VramTotal = vram;
            d.VramUsed = vram > 0 ? Math.Min(used, vram) : 0;

            AdapterPerf p = new AdapterPerf();
            if (Query(62, ref p))
            {
                d.GpuTemp = p.Temperature / 10.0;
                d.GpuPower = p.Power / 10.0;
                d.GpuMemMhz = p.MemoryFrequency / 1e6;
                d.GpuFanRpm = p.FanRpm;
            }
            NodePerf n = new NodePerf(); // motor 0 = o 3D
            if (Query(61, ref n)) d.GpuMhz = n.Frequency / 1e6;
            if (amd != null) amd.Read(d);
            Clean(d);
        }

        // Um driver que responde qualquer coisa não pode virar número absurdo na tela.
        public static void Clean(SensorData d)
        {
            if (!(d.GpuTemp > 5 && d.GpuTemp < 130)) d.GpuTemp = 0;
            if (!(d.GpuPower > 0 && d.GpuPower < 300)) d.GpuPower = 0;
            if (!(d.GpuWatts > 0 && d.GpuWatts < 1500)) d.GpuWatts = 0;
            if (!(d.GpuMhz > 0 && d.GpuMhz < 6000)) d.GpuMhz = 0;
            if (!(d.GpuMemMhz > 0 && d.GpuMemMhz < 40000)) d.GpuMemMhz = 0;
            if (!(d.GpuFanRpm > 0 && d.GpuFanRpm < 10000)) d.GpuFanRpm = 0;
            if (d.GpuFan > 100) d.GpuFan = -1;
        }

        public void Quick(ref Snapshot d)
        {
            d.HasGpu = Ok;
            d.GpuLoad = load;
            if (vram > 0) d.VramUsed = Math.Min(1, used / vram);
        }

        // Soma os programas em cada motor da placa e fica com o motor mais ocupado.
        // O de vídeo não conta: assistir a algo não é o jogo usando a placa.
        public static double Busiest(List<KeyValuePair<string, double>> values)
        {
            Dictionary<string, double> sum = new Dictionary<string, double>();
            foreach (KeyValuePair<string, double> v in values)
            {
                int e = v.Key.IndexOf("_eng_"), t = v.Key.IndexOf("_engtype_");
                if (e < 0 || t < e) continue;
                string type = v.Key.Substring(t + 9);
                if (!type.StartsWith("3D") && !type.StartsWith("Compute") && !type.StartsWith("Graphics")) continue;
                string engine = v.Key.Substring(e, t - e);
                double old;
                sum.TryGetValue(engine, out old);
                sum[engine] = old + v.Value;
            }
            double top = 0;
            foreach (double x in sum.Values) top = Math.Max(top, x);
            return Math.Min(100, top);
        }

        static List<KeyValuePair<string, double>> Values(IntPtr counter)
        {
            List<KeyValuePair<string, double>> l = new List<KeyValuePair<string, double>>();
            uint size = 0, count;
            if (counter == IntPtr.Zero || PdhGetFormattedCounterArrayW(counter, 0x200, ref size, out count, IntPtr.Zero) != unchecked((int)0x800007D2)) return l;
            IntPtr b = Marshal.AllocHGlobal((int)size);
            try
            {
                if (PdhGetFormattedCounterArrayW(counter, 0x200, ref size, out count, b) != 0) return l;
                for (int i = 0; i < count; i++) // nome (8), situação (8), valor (8)
                {
                    if (Marshal.ReadInt32(b, i * 24 + 8) > 1) continue;
                    l.Add(new KeyValuePair<string, double>(Marshal.PtrToStringUni(Marshal.ReadIntPtr(b, i * 24)),
                        BitConverter.Int64BitsToDouble(Marshal.ReadInt64(b, i * 24 + 16))));
                }
            }
            finally { Marshal.FreeHGlobal(b); }
            return l;
        }

        bool Query<T>(int type, ref T data) where T : struct
        {
            if (adapter == 0) return false;
            int size = Marshal.SizeOf(typeof(T));
            IntPtr b = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.StructureToPtr(data, b, false);
                AdapterInfo q = new AdapterInfo();
                q.Adapter = adapter;
                q.Type = type;
                q.Data = b;
                q.Size = (uint)size;
                if (D3DKMTQueryAdapterInfo(ref q) != 0) return false;
                data = (T)Marshal.PtrToStructure(b, typeof(T));
                return true;
            }
            finally { Marshal.FreeHGlobal(b); }
        }

        public void Dispose()
        {
            if (query != IntPtr.Zero) PdhCloseQuery(query);
            uint a = adapter;
            if (a != 0) D3DKMTCloseAdapter(ref a);
            if (amd != null) amd.Dispose();
        }

        // ---- Driver da AMD (ADL): códigos do adl_defines.h oficial ----

        public class Amd : IDisposable
        {
            const int InfoSize = 1572, Sensors = 256;
            IntPtr context;
            int index;
            static readonly Alloc alloc = delegate(int size) { return Marshal.AllocCoTaskMem(size); }; // o driver guarda este ponteiro

            public static Amd Open(uint device)
            {
                Amd a = new Amd();
                try
                {
                    if (ADL2_Main_Control_Create(alloc, 1, out a.context) != 0) return null;
                    int n;
                    if (ADL2_Adapter_NumberOfAdapters_Get(a.context, out n) == 0 && n > 0 && n < 256)
                    {
                        byte[] all = new byte[n * InfoSize];
                        if (ADL2_Adapter_AdapterInfo_Get(a.context, all, all.Length) == 0)
                            for (int i = 0; i < n; i++)
                            {
                                int at = i * InfoSize;
                                string pnp = Encoding.ASCII.GetString(all, at + 1312, 256); // strPNPString
                                if (pnp.IndexOf("DEV_" + device.ToString("X4"), StringComparison.OrdinalIgnoreCase) < 0) continue;
                                a.index = BitConverter.ToInt32(all, at + 4);
                                return a;
                            }
                    }
                    a.Dispose();
                }
                catch (DllNotFoundException) { }
                catch (EntryPointNotFoundException) { }
                return null;
            }

            public void Read(SensorData d)
            {
                int[] log = new int[1 + 2 * Sensors];
                log[0] = log.Length * 4;
                try { if (ADL2_New_QueryPMLogData_Get(context, index, log) == 0) Fill(log, d); }
                catch (EntryPointNotFoundException) { }
            }

            // Cada sensor são dois números: se existe e o valor. Só troca o que o driver informa.
            public static void Fill(int[] log, SensorData d)
            {
                double v;
                if (Has(log, 8, out v)) d.GpuTemp = v;                              // borda, a mesma do Adrenalin
                if (Has(log, 73, out v) || Has(log, 23, out v)) d.GpuWatts = v;     // placa inteira ou só o chip
                if (Has(log, 1, out v)) d.GpuMhz = v;
                if (Has(log, 2, out v)) d.GpuMemMhz = v;
                if (log[1 + 15 * 2] != 0) d.GpuFan = log[2 + 15 * 2];               // 0% é ventoinha parada
                if (Has(log, 14, out v)) d.GpuFanRpm = v;
            }

            static bool Has(int[] log, int sensor, out double v)
            {
                v = log[2 + sensor * 2];
                return log[1 + sensor * 2] != 0 && v > 0;
            }

            public void Dispose()
            {
                if (context != IntPtr.Zero) ADL2_Main_Control_Destroy(context);
                context = IntPtr.Zero;
            }

            [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr Alloc(int size);
            [DllImport("atiadlxx.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int ADL2_Main_Control_Create(Alloc a, int connected, out IntPtr context);
            [DllImport("atiadlxx.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int ADL2_Main_Control_Destroy(IntPtr context);
            [DllImport("atiadlxx.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int ADL2_Adapter_NumberOfAdapters_Get(IntPtr context, out int n);
            [DllImport("atiadlxx.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int ADL2_Adapter_AdapterInfo_Get(IntPtr context, [Out] byte[] info, int size);
            [DllImport("atiadlxx.dll"), DefaultDllImportSearchPaths(DllImportSearchPath.System32)] static extern int ADL2_New_QueryPMLogData_Get(IntPtr context, int adapter, [In, Out] int[] log);
        }

        // ---- Windows ----

        static T Method<T>(IntPtr o, int i)
        {
            return (T)(object)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(Marshal.ReadIntPtr(o), i * IntPtr.Size), typeof(T));
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct Desc
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Name;
            public uint Vendor, Device, SubSys, Revision;
            public UIntPtr Dedicated, DedicatedSystem, Shared;
            public uint LuidLow;
            public int LuidHigh;
            public uint Flags;
        }
        [StructLayout(LayoutKind.Sequential)] struct FromLuid { public uint Low; public int High; public uint Adapter; }
        [StructLayout(LayoutKind.Sequential)] struct AdapterInfo { public uint Adapter; public int Type; public IntPtr Data; public uint Size; }
        [StructLayout(LayoutKind.Sequential)]
        struct AdapterPerf
        {
            public uint Index;
            public ulong MemoryFrequency, MaxMemoryFrequency, MaxMemoryFrequencyOC, MemoryBandwidth, PcieBandwidth;
            public uint FanRpm, Power, Temperature; // Power em décimos de %, Temperature em décimos de grau
            public byte Override;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct NodePerf
        {
            public uint Node, Index;
            public ulong Frequency, MaxFrequency, MaxFrequencyOC;
            public uint Voltage, VoltageMax, VoltageMaxOC;
            public ulong MaxTransitionLatency;
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int EnumAdapters(IntPtr f, uint i, out IntPtr a);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate int GetDesc(IntPtr a, out Desc d);
        [DllImport("dxgi.dll")] static extern int CreateDXGIFactory1(ref Guid id, out IntPtr factory);
        [DllImport("gdi32.dll")] static extern int D3DKMTOpenAdapterFromLuid(ref FromLuid a);
        [DllImport("gdi32.dll")] static extern int D3DKMTCloseAdapter(ref uint adapter);
        [DllImport("gdi32.dll")] static extern int D3DKMTQueryAdapterInfo(ref AdapterInfo a);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQueryW(string source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] static extern int PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint size, out uint count, IntPtr items);
        [DllImport("pdh.dll")] static extern int PdhCloseQuery(IntPtr query);
    }
}
