using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;

namespace NovaHud
{
    // Resumo de uma partida, já calculado.
    public class Session
    {
        public string Exe = "", Name = "", Note = "";
        public DateTime Start;
        public double Seconds, AvgFps, Low1, WorstMs, MaxTemp, AvgGpu, MaxVram, AvgCpu, MaxRam;
        public int Stutters;
        public int[] Causes = new int[Cause.All.Length]; // travadas por causa provável
        public double[] Slices = new double[0]; // pior quadro de cada trecho, em ms

        public double StuttersPerMinute { get { return Seconds > 0 ? Stutters * 60 / Seconds : 0; } }
    }

    // Acumula quadros e sensores com memória fixa, por mais longa que seja a partida.
    public class SessionBuilder
    {
        const double BinMs = 0.1, MaxMs = 2000; // acima de 2 s é carregamento ou pausa, não jogo
        readonly int[] bins = new int[(int)(MaxMs / BinMs) + 1];
        readonly List<double> worstPerSecond = new List<double>();
        readonly Session s = new Session();
        double totalMs, secondMs, secondWorst, sinceStutter = 1e9;
        double gpuSum, cpuSum;
        long frames;
        int samples;

        public SessionBuilder(string exe, string name, DateTime start)
        {
            s.Exe = exe;
            s.Name = name;
            s.Start = start;
        }

        public string Exe { get { return s.Exe; } }
        public string Name { get { return s.Name; } }
        public double Seconds { get { return totalMs / 1000; } }
        public double Fps { get { return totalMs > 0 ? frames * 1000 / totalMs : 0; } }

        public void AddFrames(List<double> list, double normal) { AddFrames(list, normal, null); }

        // "hits" recebe a posição dos quadros que abriram uma travada.
        public void AddFrames(List<double> list, double normal, List<int> hits)
        {
            for (int i = 0; i < list.Count; i++)
            {
                double ms = list[i];
                if (ms > MaxMs) continue;
                frames++;
                totalMs += ms;
                bins[(int)(ms / BinMs)]++;
                s.WorstMs = Math.Max(s.WorstMs, ms);
                secondWorst = Math.Max(secondWorst, ms);

                // Mesmo critério do alerta do overlay. Quadros lentos em sequência são uma travada só.
                bool slow = ms - normal > 8 && ms >= normal * 2;
                if (slow && sinceStutter > 250)
                {
                    s.Stutters++;
                    if (hits != null) hits.Add(i);
                }
                sinceStutter = slow ? 0 : sinceStutter + ms;

                secondMs += ms;
                if (secondMs >= 1000)
                {
                    worstPerSecond.Add(secondWorst);
                    secondMs = 0;
                    secondWorst = 0;
                }
            }
        }

        public void AddCause(Cause c) { s.Causes[Array.IndexOf(Cause.All, c)]++; }

        public void AddSensors(SensorData d)
        {
            samples++;
            gpuSum += d.GpuLoad;
            cpuSum += d.CpuLoad;
            s.MaxTemp = Math.Max(s.MaxTemp, d.GpuTemp);
            s.MaxVram = Math.Max(s.MaxVram, d.VramUsed);
            s.MaxRam = Math.Max(s.MaxRam, d.RamUsed);
        }

        public Session Finish()
        {
            int explained = 0;
            foreach (int n in s.Causes) explained += n;
            s.Causes[0] += Math.Max(0, s.Stutters - explained); // sem tempo de analisar
            s.Seconds = Seconds;
            s.AvgFps = Fps;
            if (samples > 0)
            {
                s.AvgGpu = gpuSum / samples;
                s.AvgCpu = cpuSum / samples;
            }

            long worst = Math.Max(1, frames / 100), left = worst;
            double sum = 0;
            for (int i = bins.Length - 1; i >= 0 && left > 0; i--)
            {
                long n = Math.Min(left, bins[i]);
                sum += n * (i + 0.5) * BinMs;
                left -= n;
            }
            s.Low1 = sum > 0 ? 1000 * (worst - left) / sum : 0;

            int count = Math.Min(180, worstPerSecond.Count);
            s.Slices = new double[count];
            for (int i = 0; i < worstPerSecond.Count; i++)
            {
                int k = (int)((long)i * count / worstPerSecond.Count);
                s.Slices[k] = Math.Max(s.Slices[k], worstPerSecond[i]);
            }
            return s;
        }
    }

    // Arquivo de texto separado por tabulação, ao lado do NovaPulse.ini.
    public class SessionStore
    {
        const int Limit = 200;
        public readonly List<Session> Items = new List<Session>(); // mais recente primeiro

        static string FilePath
        {
            get { return Path.Combine(Path.GetDirectoryName(Settings.FilePath), "sessoes.txt"); }
        }

        public SessionStore()
        {
            if (!File.Exists(FilePath)) return;
            foreach (string line in File.ReadAllLines(FilePath))
            {
                Session s = Parse(line);
                if (s != null) Items.Add(s);
            }
        }

        public void Add(Session s)
        {
            Items.Insert(0, s);
            if (Items.Count > Limit) Items.RemoveRange(Limit, Items.Count - Limit);
            Save();
        }

        public void Save()
        {
            List<string> lines = new List<string>();
            foreach (Session s in Items) lines.Add(Format(s));
            try { File.WriteAllLines(FilePath, lines.ToArray()); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static string Clean(string s) { return s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }

        static string F(double v) { return v.ToString("0.###", CultureInfo.InvariantCulture); }

        static string Format(Session s)
        {
            string[] slices = new string[s.Slices.Length];
            for (int i = 0; i < slices.Length; i++) slices[i] = F(s.Slices[i]);
            return string.Join("\t", new string[] {
                s.Start.ToString("s", CultureInfo.InvariantCulture), Clean(s.Exe), Clean(s.Name), Clean(s.Note),
                F(s.Seconds), F(s.AvgFps), F(s.Low1), s.Stutters.ToString(CultureInfo.InvariantCulture), F(s.WorstMs),
                F(s.MaxTemp), F(s.AvgGpu), F(s.MaxVram), F(s.AvgCpu), F(s.MaxRam), string.Join(" ", slices), string.Join(" ", s.Causes) });
        }

        static Session Parse(string line)
        {
            string[] p = line.Split('\t');
            if (p.Length != 15 && p.Length != 16) return null; // 15 = versão sem causas
            CultureInfo c = CultureInfo.InvariantCulture;
            try
            {
                Session s = new Session();
                s.Start = DateTime.Parse(p[0], c);
                s.Exe = p[1];
                s.Name = p[2];
                s.Note = p[3];
                s.Seconds = double.Parse(p[4], c);
                s.AvgFps = double.Parse(p[5], c);
                s.Low1 = double.Parse(p[6], c);
                s.Stutters = int.Parse(p[7], c);
                s.WorstMs = double.Parse(p[8], c);
                s.MaxTemp = double.Parse(p[9], c);
                s.AvgGpu = double.Parse(p[10], c);
                s.MaxVram = double.Parse(p[11], c);
                s.AvgCpu = double.Parse(p[12], c);
                s.MaxRam = double.Parse(p[13], c);
                string[] v = p[14].Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                s.Slices = new double[v.Length];
                for (int i = 0; i < v.Length; i++) s.Slices[i] = double.Parse(v[i], c);
                if (p.Length == 16)
                {
                    v = p[15].Split(new char[] { (char)32 }, StringSplitOptions.RemoveEmptyEntries);
                    for (int i = 0; i < v.Length && i < s.Causes.Length; i++) s.Causes[i] = int.Parse(v[i], c);
                }
                return s;
            }
            catch (FormatException) { return null; }
        }
    }

    // Decide quando uma sessão começa e termina, a partir da janela em foco.
    public class SessionRecorder
    {
        public static double MinSeconds = 60; // menos que isso não vira resumo
        const double MinFps = 20;             // programas comuns redesenham bem menos

        static readonly string[] Ignored = { "explorer", "dwm", "WindowsTerminal", "SearchHost",
            "StartMenuExperienceHost", "ShellExperienceHost", "ApplicationFrameHost" };

        class Live
        {
            public Process Process;
            public Diagnoser Diagnoser;
            public SessionBuilder Builder; // null = programa ignorado
            public long Cursor;
            public int Source;
            public DateTime LastSeen;
        }

        readonly Dictionary<int, Live> live = new Dictionary<int, Live>();
        readonly List<double> buffer = new List<double>();
        readonly List<long> ends = new List<long>();
        readonly List<int> hits = new List<int>();
        public event Action<Session> Finished;
        public event Action<Cause> Diagnosed;

        // Chamado a cada atualização, só com o jogo realmente em foco.
        public void Frames(int pid, FrameStats stats, FrameTracer tracer, Sensors sensors)
        {
            Live l;
            if (!live.TryGetValue(pid, out l))
            {
                l = Open(pid);
                if (l == null) return;
                live[pid] = l;
            }
            if (l.Builder == null) return;

            DateTime now = DateTime.UtcNow;
            // Voltou de outra janela: ignora o que aconteceu enquanto estava fora.
            bool resumed = (now - l.LastSeen).TotalSeconds > 1 || l.Source != stats.SourceIndex;
            l.LastSeen = now;
            l.Source = stats.SourceIndex;
            if (resumed) l.Diagnoser.Reset();
            l.Diagnoser.Sample(sensors);
            buffer.Clear();
            ends.Clear();
            hits.Clear();
            l.Cursor = tracer.Drain(pid, stats.SourceIndex, stats.Group, resumed ? -1 : l.Cursor, buffer, ends);
            foreach (Cause c in l.Diagnoser.Resolve(Stopwatch.GetTimestamp()))
            {
                l.Builder.AddCause(c);
                if (Diagnosed != null) Diagnosed(c);
            }
            if (buffer.Count == 0) return;

            double[] sorted = (double[])stats.Recent.Clone();
            Array.Sort(sorted);
            l.Builder.AddFrames(buffer, sorted[sorted.Length / 2], hits);
            foreach (int i in hits)
                l.Diagnoser.Stutter(ends[i] - (long)(buffer[i] * Stopwatch.Frequency / 1000), ends[i]);
        }

        // Uma vez por segundo.
        public void Second(int pid, bool focused, SensorData sensors)
        {
            Live l;
            if (focused && live.TryGetValue(pid, out l) && l.Builder != null &&
                (DateTime.UtcNow - l.LastSeen).TotalSeconds < 1) l.Builder.AddSensors(sensors);

            List<int> ended = null;
            foreach (KeyValuePair<int, Live> kv in live)
                if (HasExited(kv.Key, kv.Value.Process))
                {
                    if (ended == null) ended = new List<int>();
                    ended.Add(kv.Key);
                }
            if (ended != null) foreach (int p in ended) Close(p);
        }

        // O processo já se comportou como jogo por alguns segundos?
        public bool IsGame(int pid, out string exe, out string name)
        {
            exe = name = null;
            Live l;
            if (!live.TryGetValue(pid, out l) || l.Builder == null || l.Builder.Seconds < 3 || l.Builder.Fps < MinFps) return false;
            exe = l.Builder.Exe;
            name = l.Builder.Name;
            return true;
        }

        public void CloseAll()
        {
            foreach (int p in new List<int>(live.Keys)) Close(p);
        }

        void Close(int pid)
        {
            Live l = live[pid];
            live.Remove(pid);
            l.Process.Dispose();
            if (l.Diagnoser != null) l.Diagnoser.Dispose();
            if (l.Builder == null || l.Builder.Seconds < MinSeconds || l.Builder.Fps < MinFps) return;
            if (Finished != null) Finished(l.Builder.Finish());
        }

        static Live Open(int pid)
        {
            Live l = new Live();
            try { l.Process = Process.GetProcessById(pid); }
            catch (ArgumentException) { return null; }
            string exe, name;
            try { exe = l.Process.ProcessName; }
            catch (InvalidOperationException) { return null; }
            if (Array.Exists(Ignored, delegate(string x) { return string.Equals(x, exe, StringComparison.OrdinalIgnoreCase); }))
                return l;

            name = exe;
            try
            {
                FileVersionInfo v = l.Process.MainModule.FileVersionInfo;
                if (!string.IsNullOrWhiteSpace(v.ProductName)) name = v.ProductName.Trim();
            }
            catch (Win32Exception) { } // anti-cheat pode negar a leitura
            catch (InvalidOperationException) { }
            catch (FileNotFoundException) { }
            l.Builder = new SessionBuilder(exe, name, DateTime.Now);
            l.Diagnoser = new Diagnoser(pid);
            return l;
        }

        static bool HasExited(int pid, Process p)
        {
            try { return p.HasExited; }
            catch (Win32Exception)
            {
                try { Process.GetProcessById(pid).Dispose(); return false; }
                catch (ArgumentException) { return true; }
            }
        }
    }
}
