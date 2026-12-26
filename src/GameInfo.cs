using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace NovaHud
{
    // O que dá para saber de fora: a janela do jogo, as DLLs que ele carregou e quais estão trabalhando.
    // Jogos carregam DLSS, FSR e XeSS juntos, mesmo desligados, então a lista de DLLs sozinha não basta.
    // Quem decide é o ActivitySampler. Se ele não puder rodar, vale o plano B: só a DLL que já foi usada
    // tem os modelos lidos para a memória (no F1 25, 1 a 6% nas desligadas contra 19 a 87% nas ligadas),
    // mas isso não volta atrás quando o recurso é desligado.
    public class GameInfo
    {
        public string Api = "", Resolution = "";
        public int Hz;
        public List<string> Techs = new List<string>(); // só o que está em uso

        public bool Live;               // selos acompanhados pelo ActivitySampler
        Dictionary<string, string> labels = new Dictionary<string, string>();

        // O Ray Reconstruction faz o upscaling e o DLSS 5 trabalha sobre a saída do DLSS, então os dois já
        // dizem que há DLSS. O Frame Gen não: ele também roda sem DLSS.
        public static void Simplify(ICollection<string> on)
        {
            if (on.Contains("RR") || on.Contains("DLSS 5")) on.Remove("DLSS");
        }

        // Devolve true se algum selo mudou.
        public bool SetActive(HashSet<string> on)
        {
            List<string> now = new List<string>();
            foreach (string tech in Order)
                if (on.Contains(tech)) now.Add(labels.ContainsKey(tech) ? labels[tech] : tech);
            if (string.Join("|", now.ToArray()) == string.Join("|", Techs.ToArray())) return false;
            Techs = now;
            return true;
        }

        // Com o recurso atualizado pelo driver, o módulo vem de ProgramData\NVIDIA\NGX\models\<recurso>.
        static readonly Regex DriverModel = new Regex(@"\\ngx\\models\\(dlss[a-z]*)(_|\\)", RegexOptions.IgnoreCase);

        public static GameInfo Read(int pid, IntPtr window, ActivitySampler activity)
        {
            GameInfo g = new GameInfo();
            Rect32 r;
            if (GetClientRect(window, out r) && r.R > 0) g.Resolution = r.R + "×" + r.B;
            g.Hz = RefreshRate(window);

            HashSet<string> names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> used = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, string> paths = new Dictionary<string, string>();
            List<ActivitySampler.Module> modules = new List<ActivitySampler.Module>();
            HashSet<int> threads = new HashSet<int>();
            bool live = activity != null && activity.Start();
            string game;
            try
            {
                using (Process p = Process.GetProcessById(pid))
                {
                    game = pid + "/" + p.StartTime.Ticks;
                    foreach (ProcessModule m in p.Modules)
                    {
                        string name = m.ModuleName, path = m.FileName;
                        names.Add(name);
                        string tech = TechOf(name, path);
                        if (tech == null) continue;
                        if (live)
                        {
                            ActivitySampler.Module a = new ActivitySampler.Module();
                            a.Tech = tech;
                            a.Start = m.BaseAddress.ToInt64();
                            a.End = a.Start + m.ModuleMemorySize;
                            modules.Add(a);
                            paths[tech] = path;
                            continue;
                        }
                        // O FSR não tem modelo grande: em uso, só o código e alguns shaders são lidos.
                        if (Resident(p.Handle, m) > (tech == "FSR" ? 0.04 : 0.12)) used[tech] = path;
                    }
                    if (live) foreach (ProcessThread t in p.Threads) threads.Add(t.Id);
                }
            }
            catch (Win32Exception) { return g; } // anti-cheat pode negar
            catch (ArgumentException) { return g; }
            catch (InvalidOperationException) { return g; }

            if (names.Contains("D3D12Core.dll")) g.Api = "DX12";
            else if (names.Contains("vulkan-1.dll") && !names.Contains("d3d11.dll")) g.Api = "Vulkan";
            else if (names.Contains("d3d11.dll")) g.Api = "DX11";
            else if (names.Contains("d3d9.dll")) g.Api = "DX9";
            else if (names.Contains("opengl32.dll")) g.Api = "OpenGL";

            if (live)
            {
                activity.Watch(pid, modules, threads);
                foreach (string tech in paths.Keys) g.labels[tech] = Label(tech, paths);
                g.Live = true;
                return g;
            }

            // O Windows pode tirar da memória as páginas de um jogo minimizado, então o que já foi visto
            // em uso continua valendo até o jogo fechar.
            lock (seen)
            {
                if (seenGame != game) { seen.Clear(); seenGame = game; }
                foreach (KeyValuePair<string, string> u in used) seen[u.Key] = u.Value;
                HashSet<string> on = new HashSet<string>(seen.Keys);
                Simplify(on);
                foreach (string tech in Order)
                    if (on.Contains(tech)) g.Techs.Add(Label(tech, seen));
            }
            return g;
        }

        static string Label(string tech, Dictionary<string, string> paths)
        {
            string path;
            // A versão só diz algo no FSR 4; a das DLLs antigas é a do pacote da AMD, não a do FSR.
            return tech == "FSR" && paths.TryGetValue(tech, out path) &&
                Path.GetFileName(path).StartsWith("amd_fidelityfx_upscaler", StringComparison.OrdinalIgnoreCase) ? (tech + " " + Version(path)).Trim() : tech;
        }

        static readonly string[] Order = { "RT", "DLSS 5", "DLSS", "FG", "RR", "FSR", "XeSS", "XeSS FG" };
        static readonly Dictionary<string, string> seen = new Dictionary<string, string>();
        static string seenGame;

        static string TechOf(string name, string path)
        {
            name = Path.GetFileNameWithoutExtension(name).ToLowerInvariant();
            Match driver = DriverModel.Match(path);
            if (driver.Success) name = "nvngx_" + driver.Groups[1].Value.ToLowerInvariant();
            if (name.StartsWith("amd_fidelityfx_upscaler") || name == "amd_fidelityfx_dx12" || name == "amd_fidelityfx_vk") return "FSR";
            switch (name)
            {
                case "nvrtum64": return "RT"; // ray tracing do driver NVIDIA
                case "nvngx_dlss": return "DLSS";
                case "nvngx_dlssnr": return "DLSS 5";
                case "nvngx_dlssg": return "FG";
                case "nvngx_dlssd": return "RR";
                case "libxess": return "XeSS";
                case "libxess_fg": return "XeSS FG";
            }
            return null;
        }

        // Fração da DLL que está de fato na memória do jogo.
        static double Resident(IntPtr process, ProcessModule m)
        {
            int pages = m.ModuleMemorySize / 4096, on = 0;
            long[] q = new long[pages * 2];
            for (int i = 0; i < pages; i++) q[i * 2] = m.BaseAddress.ToInt64() + i * 4096L;
            if (pages == 0 || !QueryWorkingSetEx(process, q, q.Length * 8)) return 0;
            for (int i = 0; i < pages; i++) if ((q[i * 2 + 1] & 1) != 0) on++;
            return (double)on / pages;
        }

        static string Version(string path)
        {
            try
            {
                FileVersionInfo v = FileVersionInfo.GetVersionInfo(path);
                return v.FileMajorPart > 0 ? v.FileMajorPart + "." + v.FileMinorPart : "";
            }
            catch (FileNotFoundException) { return ""; }
        }

        // Taxa da tela principal.
        public static int ScreenHz() { return RefreshRate(IntPtr.Zero); }

        static int RefreshRate(IntPtr window)
        {
            MonitorInfoEx mi = new MonitorInfoEx();
            mi.Size = Marshal.SizeOf(typeof(MonitorInfoEx));
            if (!GetMonitorInfoW(MonitorFromWindow(window, 1), ref mi)) return 0;
            byte[] mode = new byte[220]; // DEVMODEW
            BitConverter.GetBytes((short)220).CopyTo(mode, 68);
            return EnumDisplaySettingsW(mi.Device, -1, mode) ? BitConverter.ToInt32(mode, 184) : 0;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Rect32 { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MonitorInfoEx
        {
            public int Size;
            public Rect32 Monitor, Work;
            public int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Device;
        }

        [DllImport("psapi.dll")] static extern bool QueryWorkingSetEx(IntPtr process, [In, Out] long[] info, int bytes);
        [DllImport("user32.dll")] static extern bool GetClientRect(IntPtr h, out Rect32 r);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr m, ref MonitorInfoEx mi);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool EnumDisplaySettingsW(string device, int mode, [In, Out] byte[] dm);
    }
}
