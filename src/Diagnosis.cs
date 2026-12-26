using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace NovaHud
{
    // Causa provável de uma travada. A posição em All é o que fica gravado nas sessões:
    // novas causas entram no fim.
    public class Cause
    {
        public readonly string Moon, Short, Name, Tip;

        Cause(string moon, string shortText, string name, string tip)
        {
            Moon = moon; Short = shortText; Name = name; Tip = tip;
        }

        public static readonly Cause Unknown = new Cause("", "", "Sem causa clara",
            "Nada fora do comum no PC nesses momentos. Pode ser algo interno do jogo.");
        public static readonly Cause Throttle = new Cause("GPU", "GPU freou o clock", "GPU reduziu o clock",
            "A placa se protegeu de calor ou energia. Vale conferir ventilação, poeira e a curva das ventoinhas.");
        public static readonly Cause Vram = new Cause("VRAM", "VRAM cheia", "VRAM cheia",
            "Baixe a qualidade das texturas ou troque mods de textura por versões menores.");
        public static readonly Cause Ram = new Cause("RAM", "RAM cheia", "RAM cheia",
            "Feche programas pesados, como o navegador, antes de jogar.");
        public static readonly Cause Other = new Cause("CPU", "outro programa", "Outro programa usando a CPU",
            "Algo fora do jogo ocupou o processador. O Gerenciador de Tarefas mostra quem é.");
        public static readonly Cause Disk = new Cause("CPU", "lendo do disco", "Carregando do disco",
            "O jogo estava buscando arquivos. Ajuda ter o jogo no SSD mais rápido e usar texturas menores.");
        public static readonly Cause Burst = new Cause("CPU", "pico de CPU", "Pico de CPU do jogo",
            "Costuma ser compilação de shaders ou carregamento de área. Se for shader, melhora depois da primeira vez.");
        public static readonly Cause Gpu = new Cause("GPU", "GPU no limite", "GPU no limite",
            "Baixe sombras, resolução ou ray tracing, ou use DLSS.");
        public static readonly Cause Cpu = new Cause("CPU", "CPU ou jogo", "CPU ou o próprio jogo",
            "A GPU estava com folga, então o atraso veio antes dela: lógica do jogo, scripts ou mods.");

        public static readonly Cause[] All = { Unknown, Throttle, Vram, Ram, Other, Disk, Burst, Gpu, Cpu };
    }

    // Estado do PC em um instante.
    public struct Snapshot
    {
        public long Time;           // QPC, o mesmo relógio dos quadros
        public bool HasGpu, Throttled;
        public double GpuLoad;      // %
        public double VramUsed;     // fração 0 a 1
        public double RamFree;      // fração 0 a 1
        public double CpuTotal;     // núcleos ocupados no PC inteiro
        public double GameCpu;      // núcleos ocupados pelo jogo
        public double GameReadMb;   // lido pelo jogo desde a amostra anterior
    }

    public class Diagnoser : IDisposable
    {
        const int Keep = 300;       // cerca de 30 s de histórico
        readonly List<Snapshot> history = new List<Snapshot>();
        readonly Queue<long[]> pending = new Queue<long[]>(); // início e fim de cada travada
        readonly IntPtr process;
        long lastTime, lastBusy, lastGame;
        ulong lastRead;

        public Diagnoser(int pid) { process = OpenProcess(0x1000, false, pid); } // só consulta limitada

        public void Reset()
        {
            history.Clear();
            pending.Clear();
            lastTime = 0;
        }

        public void Stutter(long start, long end) { pending.Enqueue(new long[] { start, end }); }

        public void Sample(Sensors sensors)
        {
            Snapshot s = new Snapshot();
            s.Time = Stopwatch.GetTimestamp();
            long idle, kernel, user, a, b, gk, gu;
            GetSystemTimes(out idle, out kernel, out user);
            long busy = kernel + user - idle, game = 0;
            if (GetProcessTimes(process, out a, out b, out gk, out gu)) game = gk + gu;
            IoCounters io;
            GetProcessIoCounters(process, out io);

            double seconds = (s.Time - lastTime) / (double)Stopwatch.Frequency;
            bool first = lastTime == 0;
            if (!first && seconds < 0.08) return; // o Windows conta CPU em passos de 16 ms: intervalo curto vira ruído
            s.CpuTotal = Math.Max(0, (busy - lastBusy) / 1e7 / seconds);
            s.GameCpu = Math.Max(0, (game - lastGame) / 1e7 / seconds);
            s.GameReadMb = io.ReadBytes >= lastRead ? (io.ReadBytes - lastRead) / 1048576.0 : 0;
            lastTime = s.Time; lastBusy = busy; lastGame = game; lastRead = io.ReadBytes;
            if (first) return; // sem amostra anterior não há diferença para medir

            sensors.Quick(ref s);
            Add(s);
        }

        public void Add(Snapshot s)
        {
            history.Add(s);
            if (history.Count > Keep) history.RemoveAt(0);
        }

        // Devolve as travadas que já têm amostras suficientes depois delas.
        public List<Cause> Resolve(long now)
        {
            List<Cause> done = new List<Cause>();
            while (pending.Count > 0 && now - pending.Peek()[1] > Stopwatch.Frequency * 0.3)
            {
                long[] p = pending.Dequeue();
                done.Add(Classify(p[0], p[1]));
            }
            return done;
        }

        public Cause Classify(long start, long end)
        {
            long before = (long)(Stopwatch.Frequency * 0.05), after = (long)(Stopwatch.Frequency * 0.2);
            List<Snapshot> near = new List<Snapshot>(), usual = new List<Snapshot>();
            foreach (Snapshot s in history)
                if (s.Time >= start - before && s.Time <= end + after) near.Add(s);
                else usual.Add(s);
            if (near.Count == 0 || usual.Count < 10) return Cause.Unknown;

            bool throttled = false, gpu = near[0].HasGpu;
            double vram = 0, ramFree = 1, total = 0, others = 0, burst = 0, read = 0, gpuMin = 100;
            foreach (Snapshot s in near)
            {
                throttled |= s.Throttled;
                vram = Math.Max(vram, s.VramUsed);
                ramFree = Math.Min(ramFree, s.RamFree);
                if (s.CpuTotal - s.GameCpu > others) others = s.CpuTotal - s.GameCpu;
                total = Math.Max(total, s.CpuTotal);
                burst = Math.Max(burst, s.GameCpu);
                read += s.GameReadMb;
                gpuMin = Math.Min(gpuMin, s.GpuLoad);
            }
            double usualCpu = Median(usual, delegate(Snapshot s) { return s.GameCpu; });
            double usualRead = Median(usual, delegate(Snapshot s) { return s.GameReadMb; }) * near.Count;
            int cores = Environment.ProcessorCount;

            // Da evidência mais direta para a mais indireta.
            if (throttled) return Cause.Throttle;
            if (vram >= 0.95) return Cause.Vram;
            if (ramFree <= 0.04) return Cause.Ram;
            if (total >= cores * 0.9 && others >= cores * 0.5) return Cause.Other;
            if (read >= 8 && read >= usualRead * 4) return Cause.Disk;
            if (burst >= usualCpu + 1.5 && burst >= usualCpu * 1.5) return Cause.Burst;
            if (!gpu) return Cause.Unknown;
            return gpuMin >= 95 ? Cause.Gpu : Cause.Cpu;
        }

        static double Median(List<Snapshot> list, Func<Snapshot, double> get)
        {
            double[] v = new double[list.Count];
            for (int i = 0; i < v.Length; i++) v[i] = get(list[i]);
            Array.Sort(v);
            return v[v.Length / 2];
        }

        public void Dispose() { if (process != IntPtr.Zero) CloseHandle(process); }

        [StructLayout(LayoutKind.Sequential)]
        struct IoCounters { public ulong ReadOps, WriteOps, OtherOps, ReadBytes, WriteBytes, OtherBytes; }

        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, int pid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern bool GetProcessIoCounters(IntPtr h, out IoCounters io);
    }
}
