using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace NovaHud
{
    // Resultado calculado a partir dos últimos quadros de um processo.
    public class FrameStats
    {
        public double Fps;
        public double Low1;          // média do 1% de quadros mais lentos (0 = ainda sem dados)
        public double Low01;         // média do 0,1% mais lento (0 = ainda sem dados)
        public double Latency;       // ms entre o jogo começar um quadro e entregá-lo ao Windows (0 = o jogo não informa)
        public double RealFps;       // quadros renderizados pelo jogo, quando há geração de quadros (0 = não há ou não se sabe)
        public double FrameMs;
        public double[] Recent;      // frametimes recentes, em ms, para o gráfico
        public long Total;           // quadros contados desde o início
        public int Group = 1;        // quadros por ciclo; mais de 1 quando saem em rajada (geração de quadros)
        public string Source;
        public int SourceIndex;
    }

    // Conta quadros renderizados. Jogos com Reflex anunciam cada etapa de um quadro com o número dele;
    // os quadros gerados não têm número próprio.
    internal class RealFrames
    {
        readonly Queue<long> times = new Queue<long>();
        long newest = -1;
        readonly Dictionary<long, long> started = new Dictionary<long, long>();
        readonly Queue<long[]> delays = new Queue<long[]>(); // entrega e duração

        // Etapas da NVIDIA (sl_pcl.h): 0 = começo da simulação, 5 = fim da entrega.
        public void Mark(int stage, long id, long time)
        {
            Add(id, time);
            if (stage == 0)
            {
                if (started.Count > 200) started.Clear();
                started[id] = time;
            }
            long from;
            if (stage != 5 || !started.TryGetValue(id, out from)) return;
            started.Remove(id);
            if (time > from) delays.Enqueue(new long[] { time, time - from });
            while (delays.Count > 0 && time - delays.Peek()[0] > Stopwatch.Frequency) delays.Dequeue();
        }

        // Média do último segundo; 0 se faltarem dados ou o valor não fizer sentido.
        public double Latency(long now)
        {
            double sum = 0;
            int n = 0;
            foreach (long[] d in delays)
                if (now - d[0] <= Stopwatch.Frequency) { sum += d[1]; n++; }
            if (n < 8) return 0;
            double ms = sum / n * 1000 / Stopwatch.Frequency;
            return ms > 0.5 && ms < 300 ? ms : 0;
        }

        public void Add(long id, long time)
        {
            // Etapas de quadros vizinhos se misturam, então só conta quando surge um número maior.
            if (id <= newest && newest - id < 1000) return;
            newest = id;
            times.Enqueue(time);
            while (times.Count > 2000 || (time - times.Peek()) > 2 * Stopwatch.Frequency) times.Dequeue();
        }

        // Só devolve um valor se ele fizer sentido como parte dos quadros entregues.
        public double Fps(long now, double delivered)
        {
            long first = 0, last = 0;
            int n = 0;
            foreach (long t in times)
            {
                if (now - t > 1.5 * Stopwatch.Frequency) continue;
                if (n++ == 0) first = t;
                last = t;
            }
            if (n < 8 || (now - last) > Stopwatch.Frequency / 2) return 0;
            double fps = (n - 1) * (double)Stopwatch.Frequency / (last - first);
            double ratio = delivered / fps;
            return ratio > 1.4 && ratio < 8 ? fps : 0;
        }
    }

    // Lê os eventos de "present" que o próprio Windows emite (ETW).
    // Nada é carregado dentro do jogo. Layouts de struct são os de 64 bits.
    public class FrameTracer : IDisposable
    {
        const string SessionName = "NovaHudFrames";
        const int PropsSize = 120;
        internal const int LogFileSize = 448;

        static readonly Guid Dxgi = new Guid("CA11C036-0102-4A2D-A6AD-F03CFED5D3C9");
        static readonly Guid D3D9 = new Guid("783ACA0A-790E-4D7F-8451-AA850511C6B9");
        static readonly Guid Reflex = new Guid("0D216F06-82A6-4D49-BC4F-8F38AE56EFAB"); // PCLStatsTraceLoggingProvider
        static readonly Guid DxgKrnl = new Guid("802EC45A-1E99-4B83-9920-87C98277BA9D");

        // Ordem = prioridade. O evento do kernel cobre Vulkan e OpenGL.
        static readonly string[] SourceNames = { "DXGI", "D3D9", "Kernel" };

        class Ring
        {
            public readonly long[] T = new long[16384];
            public long Count;
            public long Last;
            public void Add(long t)
            {
                if (t <= Last) return;
                T[Count % T.Length] = t;
                Count++;
                Last = t;
            }
            public long At(long i) { return T[i % T.Length]; }
            // Duração do quadro k, em média com os anteriores do mesmo ciclo. Pausas longas ficam inteiras.
            public double Ms(long k, int group)
            {
                double one = (At(k) - At(k - 1)) * 1000.0 / Stopwatch.Frequency;
                if (group == 1 || k - group < Math.Max(0, Count - T.Length)) return one;
                double all = (At(k) - At(k - group)) * 1000.0 / Stopwatch.Frequency;
                return all > 1000 ? one : all / group;
            }
        }

        readonly Dictionary<int, Ring[]> procs = new Dictionary<int, Ring[]>();
        readonly Dictionary<int, RealFrames> real = new Dictionary<int, RealFrames>();
        readonly object gate = new object();
        ulong session;
        ulong trace;
        EventCallback callback; // referência mantida para o GC não coletar
        IntPtr namePtr;

        public bool Running { get; private set; }
        public int ErrorCode { get; private set; }

        public bool Start()
        {
            IntPtr props = NewProps();
            try
            {
                uint r = StartTraceW(out session, SessionName, props);
                if (r == 183) // sessão que sobrou de um fechamento forçado
                {
                    IntPtr old = NewProps();
                    ControlTraceW(0, SessionName, old, 1);
                    Marshal.FreeHGlobal(old);
                    Marshal.FreeHGlobal(props);
                    props = NewProps();
                    r = StartTraceW(out session, SessionName, props);
                }
                if (r != 0) { ErrorCode = (int)r; return false; }
            }
            finally { Marshal.FreeHGlobal(props); }

            Enable(Dxgi, 0, 42, 55);
            Enable(D3D9, 0, 1);
            Enable(DxgKrnl, 0x8000000, 184);
            Enable(Reflex, 0);

            callback = OnEvent;
            namePtr = Marshal.StringToHGlobalUni(SessionName);
            IntPtr log = Zeroed(LogFileSize);
            Marshal.WriteIntPtr(log, 8, namePtr);
            Marshal.WriteInt32(log, 28, 0x100 | 0x1000 | 0x10000000); // tempo real, QPC cru, EVENT_RECORD
            Marshal.WriteIntPtr(log, 424, Marshal.GetFunctionPointerForDelegate(callback));
            trace = OpenTraceW(log);
            int err = Marshal.GetLastWin32Error();
            Marshal.FreeHGlobal(log);
            if (trace == ulong.MaxValue)
            {
                ErrorCode = err;
                StopSession();
                return false;
            }

            Thread t = new Thread(delegate()
            {
                ulong[] h = { trace };
                ProcessTrace(h, 1, IntPtr.Zero, IntPtr.Zero);
                Running = false;
            });
            t.IsBackground = true;
            t.Priority = ThreadPriority.AboveNormal;
            Running = true;
            t.Start();
            return true;
        }

        void Enable(Guid provider, ulong keywords, params short[] ids)
        {
            // Filtro por ID: sem ele o provedor do kernel geraria eventos demais.
            int filterSize = 4 + ids.Length * 2;
            IntPtr filter = Zeroed(filterSize);
            Marshal.WriteByte(filter, 0, 1);
            Marshal.WriteInt16(filter, 2, (short)ids.Length);
            for (int i = 0; i < ids.Length; i++) Marshal.WriteInt16(filter, 4 + i * 2, ids[i]);

            IntPtr desc = Zeroed(16);
            Marshal.WriteInt64(desc, 0, filter.ToInt64());
            Marshal.WriteInt32(desc, 8, filterSize);
            Marshal.WriteInt32(desc, 12, unchecked((int)0x80000200));

            IntPtr prm = Zeroed(48);
            Marshal.WriteInt32(prm, 0, 2);
            Marshal.WriteIntPtr(prm, 32, desc);
            Marshal.WriteInt32(prm, 40, ids.Length > 0 ? 1 : 0);

            uint r = EnableTraceEx2(session, ref provider, 1, 5, keywords, 0, 0, prm);
            if (r != 0) ErrorCode = (int)r;

            Marshal.FreeHGlobal(prm);
            Marshal.FreeHGlobal(desc);
            Marshal.FreeHGlobal(filter);
        }

        void OnEvent(IntPtr rec)
        {
            int pid = Marshal.ReadInt32(rec, 12);
            long time = Marshal.ReadInt64(rec, 16);
            int providerHead = Marshal.ReadInt32(rec, 24);
            int src;
            if (providerHead == unchecked((int)0xCA11C036))
            {
                src = 0;
                // DXGI_PRESENT_TEST não mostra quadro nenhum
                if ((ushort)Marshal.ReadInt16(rec, 86) >= 12 &&
                    (Marshal.ReadInt32(Marshal.ReadIntPtr(rec, 96), 8) & 1) != 0) return;
            }
            else if (providerHead == 0x0D216F06)
            {
                // Etapa (4 bytes) e número do quadro (8); a versão 2 acrescenta 4 bytes.
                int size = (ushort)Marshal.ReadInt16(rec, 86);
                if (size != 12 && size != 16) return;
                IntPtr mark = Marshal.ReadIntPtr(rec, 96);
                long id = Marshal.ReadInt64(mark, 4);
                lock (gate)
                {
                    RealFrames f;
                    if (!real.TryGetValue(pid, out f)) real[pid] = f = new RealFrames();
                    f.Mark(Marshal.ReadInt32(mark), id, time);
                }
                return;
            }
            else if (providerHead == 0x783ACA0A) src = 1;
            else if (providerHead == unchecked((int)0x802EC45A)) src = 2;
            else return;

            lock (gate)
            {
                Ring[] rings;
                if (!procs.TryGetValue(pid, out rings))
                {
                    rings = new Ring[3];
                    procs[pid] = rings;
                }
                if (rings[src] == null) rings[src] = new Ring();
                rings[src].Add(time);
            }
        }

        // Pede ao Windows para entregar já o que está no buffer (o padrão é 1 s).
        public void Flush()
        {
            if (!Running) return;
            IntPtr p = NewProps();
            ControlTraceW(session, null, p, 3);
            Marshal.FreeHGlobal(p);
        }

        public List<int> ActivePids()
        {
            long now = Stopwatch.GetTimestamp();
            List<int> live = new List<int>(), dead = new List<int>();
            lock (gate)
            {
                foreach (KeyValuePair<int, Ring[]> kv in procs)
                {
                    long last = 0;
                    foreach (Ring r in kv.Value) if (r != null && r.Last > last) last = r.Last;
                    double age = (now - last) / (double)Stopwatch.Frequency;
                    if (age < 2) live.Add(kv.Key);
                    else if (age > 60) dead.Add(kv.Key);
                }
                foreach (int d in dead) { procs.Remove(d); real.Remove(d); }
            }
            return live;
        }

        public FrameStats Get(int pid)
        {
            long now = Stopwatch.GetTimestamp();
            double freq = Stopwatch.Frequency;
            lock (gate)
            {
                Ring[] rings;
                if (!procs.TryGetValue(pid, out rings)) return null;
                for (int s = 0; s < 3; s++)
                {
                    Ring r = rings[s];
                    if (r == null || r.Count < 3 || (now - r.Last) / freq > 1.5) continue;

                    long oldest = Math.Max(0, r.Count - r.T.Length);
                    long i = r.Count - 1;
                    while (i > oldest && (r.Last - r.At(i - 1)) / freq <= 1.0) i--;
                    long n = r.Count - 1 - i;
                    if (n < 2) continue;

                    FrameStats st = new FrameStats();
                    st.Source = SourceNames[s];
                    st.SourceIndex = s;
                    st.Total = r.Count;
                    st.Fps = n / ((r.Last - r.At(i)) / freq);
                    st.FrameMs = 1000.0 / st.Fps;
                    RealFrames game;
                    if (real.TryGetValue(pid, out game))
                    {
                        st.RealFps = game.Fps(now, st.Fps);
                        st.Latency = game.Latency(now);
                    }

                    List<double> raw = new List<double>();
                    for (long k = r.Count - 1; k > oldest && raw.Count < 180; k--) raw.Add(r.Ms(k, 1));
                    st.Group = Cycle(raw);

                    List<double> window = new List<double>();
                    for (long k = r.Count - 1; k > oldest; k--)
                    {
                        if ((r.Last - r.At(k)) / freq > 30) break;
                        window.Add(r.Ms(k, st.Group));
                    }
                    int g = Math.Min(180, window.Count);
                    st.Recent = new double[g];
                    for (int k = 0; k < g; k++) st.Recent[g - 1 - k] = window[k];

                    if (window.Count >= 200)
                    {
                        window.Sort();
                        int worst = Math.Max(1, window.Count / 100);
                        double sum = 0;
                        for (int k = window.Count - worst; k < window.Count; k++) sum += window[k];
                        st.Low1 = 1000.0 / (sum / worst);
                        if (window.Count >= 1000)
                        {
                            worst = window.Count / 1000;
                            sum = 0;
                            for (int k = window.Count - worst; k < window.Count; k++) sum += window[k];
                            st.Low01 = 1000.0 / (sum / worst);
                        }
                    }
                    return st;
                }
            }
            return null;
        }

        // Com geração de quadros, o jogo entrega um quadro demorado seguido de um ou mais quase instantâneos.
        // Isolados, metade deles pareceria travada; somados por ciclo, o ritmo é regular.
        // Somar g quadros aleatórios já reduz a oscilação por raiz de g; só um ciclo de verdade reduz bem mais.
        public static int Cycle(IList<double> ms)
        {
            if (ms.Count < 60) return 1;
            double alone = Spread(ms, 1);
            if (alone < 0.25) return 1;
            double[] left = new double[7];
            double best = double.MaxValue;
            for (int g = 2; g <= 6; g++) best = Math.Min(best, left[g] = Spread(ms, g) * Math.Sqrt(g));
            if (best > alone * 0.5) return 1;
            for (int g = 2; g < 6; g++) if (left[g] <= best * 1.5) return g; // x2 também é regular em 4 e 6
            return 6;
        }

        // Desvio médio em relação à mediana, sem os 10% piores (as travadas de verdade), como fração da média.
        static double Spread(IList<double> ms, int group)
        {
            double[] v = new double[ms.Count - group + 1];
            for (int i = 0; i < v.Length; i++)
            {
                for (int k = 0; k < group; k++) v[i] += ms[i + k];
                v[i] /= group;
            }
            Array.Sort(v);
            double middle = v[v.Length / 2], mean = 0, sum = 0;
            foreach (double x in v) mean += x / v.Length;
            for (int i = 0; i < v.Length; i++) v[i] = Math.Abs(v[i] - middle);
            Array.Sort(v);
            int n = v.Length * 9 / 10;
            for (int i = 0; i < n; i++) sum += v[i];
            return sum / n / Math.Max(0.01, mean);
        }

        // Entrega cada quadro uma única vez, a partir do cursor. Cursor -1 = começar de agora.
        public long Drain(int pid, int source, int group, long cursor, List<double> ms, List<long> ends)
        {
            lock (gate)
            {
                Ring[] rings;
                if (!procs.TryGetValue(pid, out rings) || rings[source] == null) return -1;
                Ring r = rings[source];
                if (cursor >= 0)
                    for (long k = Math.Max(cursor, Math.Max(1, r.Count - r.T.Length + 1)); k < r.Count; k++)
                    {
                        ms.Add(r.Ms(k, group));
                        ends.Add(r.At(k));
                    }
                return r.Count;
            }
        }

        void StopSession()
        {
            IntPtr p = NewProps();
            ControlTraceW(session, null, p, 1);
            Marshal.FreeHGlobal(p);
        }

        public void Dispose()
        {
            if (!Running) return;
            Running = false;
            StopSession();
            CloseTrace(trace);
        }

        internal static IntPtr Zeroed(int size)
        {
            IntPtr p = Marshal.AllocHGlobal(size);
            Marshal.Copy(new byte[size], 0, p, size);
            return p;
        }

        internal static IntPtr NewProps()
        {
            int size = PropsSize + 2048; // espaço para nome da sessão e do arquivo
            IntPtr p = Zeroed(size);
            Marshal.WriteInt32(p, 0, size);
            Marshal.WriteInt32(p, 40, 1);          // relógio QPC
            Marshal.WriteInt32(p, 44, 0x20000);    // WNODE_FLAG_TRACED_GUID
            Marshal.WriteInt32(p, 48, 64);         // buffer de 64 KB
            Marshal.WriteInt32(p, 64, 0x100);      // tempo real
            Marshal.WriteInt32(p, 68, 1);          // flush a cada 1 s, no mínimo
            Marshal.WriteInt32(p, 112, PropsSize + 1024);
            Marshal.WriteInt32(p, 116, PropsSize);
            return p;
        }

        internal delegate void EventCallback(IntPtr record);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        internal static extern uint StartTraceW(out ulong handle, string name, IntPtr props);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        internal static extern uint ControlTraceW(ulong handle, string name, IntPtr props, uint code);
        [DllImport("advapi32.dll")]
        static extern uint EnableTraceEx2(ulong handle, ref Guid provider, uint code, byte level,
            ulong any, ulong all, uint timeout, IntPtr prm);
        [DllImport("advapi32.dll", SetLastError = true)]
        internal static extern ulong OpenTraceW(IntPtr logfile);
        [DllImport("advapi32.dll")]
        internal static extern uint ProcessTrace([In] ulong[] handles, uint count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")]
        internal static extern uint CloseTrace(ulong handle);
    }
}
