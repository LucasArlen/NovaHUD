using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace NovaHud
{
    // Descobre quais recursos o jogo está executando agora. O próprio Windows anota, quatro vezes por
    // milissegundo em cada núcleo, qual instrução está rodando; aqui só se conta em qual DLL ela cai.
    // Nada é carregado nem escrito no jogo.
    public class ActivitySampler : IDisposable
    {
        const string SessionName = "NovaHudActivity";

        public class Module { public string Tech; public long Start, End; }
        class Track { public readonly Queue<double> Times = new Queue<double>(); public double Last; public bool On; }

        readonly object gate = new object(), life = new object();
        readonly Dictionary<string, Track> tracks = new Dictionary<string, Track>();
        readonly Stopwatch clock = Stopwatch.StartNew();
        FrameTracer.EventCallback callback; // referência mantida para o GC não coletar
        ulong session, trace;
        int pid;
        HashSet<int> threads = new HashSet<int>();
        Module[] modules = new Module[0];
        double lastAsk;
        volatile bool running;
        bool failed;

        public bool Running { get { return running; } }

        // Acende com 4 amostras em 2 s. Apaga quando o silêncio fica longo demais para o ritmo que o
        // recurso vinha tendo: 12 intervalos médios, entre 0,8 e 6 s. No F1 25, um recurso ligado dá de
        // 4 (Ray Recon) a 50 (Frame Gen) amostras por segundo; desligado, quase sempre zero.
        // O XeSS FG faz um pouco de trabalho mesmo desligado, então precisa de um mínimo constante.
        static void Decide(string tech, Track t, double now)
        {
            int recent = 0;
            foreach (double x in t.Times) if (now - x <= 2) recent++;
            if (tech == "XeSS FG") { t.On = recent >= (t.On ? 10 : 20); return; }
            if (!t.On) { t.On = recent >= 4; return; }
            double rate = t.Times.Count / Math.Max(4, t.Last - t.Times.Peek());
            // O DLSS varia mais: o sinal cai com o FPS, e o DLSS 5 pode derrubar o FPS a um quarto.
            if (now - t.Last <= Math.Max(tech == "DLSS" ? 1.5 : 0.8, Math.Min(6, 12 / rate))) return;
            t.On = false;
            t.Times.Clear(); // senão as amostras de antes o reacenderiam por um instante
        }
        public bool Start()
        {
            lock (life)
            {
                if (running) return true;
                if (failed) return false; // não insiste a cada leitura
                bool was;
                RtlAdjustPrivilege(11, true, false, out was); // SeSystemProfilePrivilege
                IntPtr old = Props();
                FrameTracer.ControlTraceW(0, SessionName, old, 1); // sobra de um fechamento forçado
                Marshal.FreeHGlobal(old);
                IntPtr props = Props();
                uint r = FrameTracer.StartTraceW(out session, SessionName, props);
                Marshal.FreeHGlobal(props);
                if (r != 0) { failed = true; return false; }

                callback = OnEvent;
                IntPtr name = Marshal.StringToHGlobalUni(SessionName);
                IntPtr log = FrameTracer.Zeroed(FrameTracer.LogFileSize);
                Marshal.WriteIntPtr(log, 8, name);
                Marshal.WriteInt32(log, 28, 0x100 | 0x1000 | 0x10000000);
                Marshal.WriteIntPtr(log, 424, Marshal.GetFunctionPointerForDelegate(callback));
                trace = FrameTracer.OpenTraceW(log);
                Marshal.FreeHGlobal(log);
                Marshal.FreeHGlobal(name);
                if (trace == ulong.MaxValue) { failed = true; StopSession(); return false; }

                ulong[] h = { trace };
                Thread t = new Thread(delegate()
                {
                    FrameTracer.ProcessTrace(h, 1, IntPtr.Zero, IntPtr.Zero);
                    running = false;
                });
                t.IsBackground = true;
                running = true;
                t.Start();
                lock (gate) { tracks.Clear(); pid = 0; }
                SetInterval(2500);
                return true;
            }
        }

        public void Stop()
        {
            lock (life)
            {
                if (!running) return;
                running = false;
                SetInterval(10000); // o padrão do Windows
                StopSession();
                FrameTracer.CloseTrace(trace);
            }
        }

        public void Dispose() { Stop(); }

        // Onde procurar. Chamado de tempos em tempos, porque o jogo cria threads e carrega DLLs.
        public void Watch(int game, List<Module> mods, HashSet<int> tids)
        {
            lock (gate)
            {
                if (game != pid) tracks.Clear();
                pid = game;
                modules = mods.ToArray();
                threads = tids;
            }
        }

        public HashSet<string> Active(int game)
        {
            if (running)
            {
                // Entrega já o que está no buffer; sozinho, o Windows espera 1 s.
                IntPtr p = Props();
                FrameTracer.ControlTraceW(session, null, p, 3);
                Marshal.FreeHGlobal(p);
            }
            return ActiveAt(game, clock.Elapsed.TotalSeconds);
        }

        public HashSet<string> ActiveAt(int game, double now)
        {
            HashSet<string> on = new HashSet<string>();
            lock (gate)
            {
                if (now - lastAsk > 3) tracks.Clear(); // voltou de outra janela
                lastAsk = now;
                if (game != pid) return on;
                foreach (KeyValuePair<string, Track> k in tracks)
                {
                    Decide(k.Key, k.Value, now);
                    if (k.Value.On) on.Add(k.Key);
                }
            }
            GameInfo.Simplify(on);
            return on;
        }
        void OnEvent(IntPtr rec)
        {
            // PerfInfo / SampledProfile: endereço da instrução (8 bytes) e thread (4)
            if (Marshal.ReadByte(rec, 45) != 46 || Marshal.ReadInt32(rec, 24) != unchecked((int)0xCE1DBFB4)) return;
            IntPtr data = Marshal.ReadIntPtr(rec, 96);
            Add(Marshal.ReadInt32(data, 8), Marshal.ReadInt64(data), clock.Elapsed.TotalSeconds);
        }

        public void Add(int thread, long address, double now)
        {
            lock (gate)
            {
                if (!threads.Contains(thread)) return;
                foreach (Module m in modules)
                    if (address >= m.Start && address < m.End)
                    {
                        Track t;
                        if (!tracks.TryGetValue(m.Tech, out t)) tracks[m.Tech] = t = new Track();
                        t.Times.Enqueue(now);
                        t.Last = now;
                        while (now - t.Times.Peek() > 10) t.Times.Dequeue();
                        return;
                    }
            }
        }

        void StopSession()
        {
            IntPtr p = Props();
            FrameTracer.ControlTraceW(session, null, p, 1);
            Marshal.FreeHGlobal(p);
        }

        // Intervalo da amostragem, em unidades de 100 ns. Se falhar, fica o padrão e os selos só reagem mais devagar.
        static void SetInterval(int value)
        {
            int[] info = { 0, value };
            TraceSetInformation(0, 5, info, 8);
        }

        static IntPtr Props()
        {
            IntPtr p = FrameTracer.NewProps();
            Marshal.Copy(Guid.NewGuid().ToByteArray(), 0, new IntPtr(p.ToInt64() + 24), 16);
            Marshal.WriteInt32(p, 52, 64);                 // buffers, no mínimo
            Marshal.WriteInt32(p, 56, 256);                // e no máximo
            Marshal.WriteInt32(p, 64, 0x100 | 0x02000000); // tempo real, eventos do sistema
            Marshal.WriteInt32(p, 72, 0x01000000);         // só a amostragem de CPU
            return p;
        }

        [DllImport("advapi32.dll")] static extern uint TraceSetInformation(ulong session, int info, int[] data, uint size);
        [DllImport("ntdll.dll")] static extern int RtlAdjustPrivilege(int privilege, bool on, bool thread, out bool was);
    }
}
