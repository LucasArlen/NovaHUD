using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;
using Microsoft.Win32;

namespace NovaHud
{
    // Carregando uma tela, o jogo pode passar vários segundos sem desenhar nada. Enquanto ele continuar na
    // frente, valem os últimos números: o overlay não some nem muda de tamanho.
    public class SteadyFrames
    {
        uint game;
        FrameStats last;

        // "now" são os quadros medidos agora (null = nenhum) e "isGame", se esse programa é um jogo.
        public FrameStats Next(uint pid, FrameStats now, ref bool isGame)
        {
            if (now != null)
            {
                if (isGame) { game = pid; last = now; }
                return now;
            }
            if (pid == 0 || pid != game) return null;
            isGame = true;
            return last;
        }
    }

    // Enquanto um jogo abre, ele e o launcher trocam de lugar na frente várias vezes por segundo. O contador
    // só aparece quando o jogo se firma, para não piscar; ao sair do jogo, some na hora.
    public class Settled
    {
        public const int Wait = 1000;
        long since = -1;

        public bool Next(bool isGame, long ms)
        {
            if (!isGame) { since = -1; return false; }
            if (since < 0) since = ms;
            return ms - since >= Wait;
        }
    }

    // Diz se a janela em foco é um jogo. Desenhar com a placa de vídeo não basta: navegador, Discord e
    // até as Configurações do Windows fazem isso.
    public class GameDetector
    {
        // Pastas onde as lojas instalam jogos.
        static readonly string[] Libraries = { @"\steamapps\common\", @"\epic games\", @"\xboxgames\", @"\gog games\",
            @"\gog galaxy\games\", @"\riot games\", @"\ea games\", @"\origin games\", @"\ubisoft game launcher\games\" };

        // Programas que moram nessas pastas, ou que ficam em tela cheia, sem serem jogos.
        static readonly string[] NotFolders = { @"\wallpaper_engine\", @"\steamvr\", @"\epic games\launcher\", @"\riot client\", @"\windowsapps\claude_" };
        static readonly HashSet<string> NotGames = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "arc", "zen", "msedgewebview2",
            "discord", "spotify", "steam", "steamwebhelper", "claude", "code", "devenv", "obs64", "obs32",
            "vlc", "mpc-hc64", "mpc-be64", "mpv", "potplayermini64", "stremio", "whatsapp", "telegram", "teams", "ms-teams",
            "slack", "zoom", "photoshop", "resolve", "blender", "aseprite", "parsecd", "moonlight", "mstsc", "powerpnt",
            // Quem abre jogos em tela cheia não é jogo; os que têm "launcher" no nome já saem em Excluded.
            "NovaOrbit", "NovaPulse", "Playnite.FullscreenApp", "Playnite.DesktopApp", "LaunchBox", "BigBox", "Hydra", "Heroic",
            "GalaxyClient", "EADesktop", "upc", "Battle.net", "XboxPcApp", "ES-DE", "EmulationStation", "RetroBat", "pegasus-fe" };

        uint pid;
        string path = "";
        bool known;
        // Jogo reconhecido pela tela cheia continua valendo se depois for para janela.
        readonly HashSet<string> seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        public bool IsGame(uint id, IntPtr window, IEnumerable<KeyValuePair<string, string>> profiles)
        {
            if (id == 0) return false;
            if (id != pid)
            {
                pid = id;
                path = PathOf(id);
                known = InLibrary(path) || seen.Contains(path) || (!Excluded(path) && WindowsKnows(path));
            }
            if (known) return true;
            if (Excluded(path)) return false;
            string exe = Path.GetFileNameWithoutExtension(path);
            foreach (KeyValuePair<string, string> p in profiles)
                if (string.Equals(p.Key, exe, StringComparison.OrdinalIgnoreCase)) return true;
            if (!FillsScreen(window)) return false;
            if (path != "") { seen.Add(path); known = true; }
            return true;
        }

        // Abrir uma janela agora atrapalharia? Sim com um jogo na frente ou com qualquer programa em tela cheia,
        // como o Orbit no modo console. Não guarda nada, para não influenciar o que está sendo medido.
        public static bool Busy(IEnumerable<KeyValuePair<string, string>> profiles)
        {
            IntPtr w = GetForegroundWindow();
            uint id;
            GetWindowThreadProcessId(w, out id);
            return w != IntPtr.Zero && (new GameDetector().IsGame(id, w, profiles) || Covers(PathOf(id), FillsScreen(w)));
        }

        // A área de trabalho também ocupa a tela inteira, mas é do Windows.
        public static bool Covers(string path, bool fills)
        {
            return fills && !path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\", StringComparison.OrdinalIgnoreCase);
        }

        public static bool InLibrary(string path)
        {
            if (Excluded(path)) return false;
            foreach (string l in Libraries) if (path.IndexOf(l, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return false;
        }

        public static bool Excluded(string path)
        {
            if (path == "") return false; // anti-cheat pode esconder o caminho; aí decide a tela cheia
            string windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows) + "\\";
            if (path.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) return true;
            foreach (string f in NotFolders) if (path.IndexOf(f, StringComparison.OrdinalIgnoreCase) >= 0) return true;
            string exe = Path.GetFileNameWithoutExtension(path);
            return NotGames.Contains(exe) || exe.IndexOf("launcher", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        // A lista de jogos que a Barra de Jogos do Windows mantém.
        public static bool WindowsKnows(string path)
        {
            if (path == "") return false;
            try
            {
                using (RegistryKey root = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children"))
                {
                    if (root == null) return false;
                    foreach (string name in root.GetSubKeyNames())
                        using (RegistryKey k = root.OpenSubKey(name))
                            if (k != null && string.Equals(k.GetValue("MatchedExeFullPath") as string, path, StringComparison.OrdinalIgnoreCase))
                                return true;
                }
            }
            catch (SecurityException) { }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            return false;
        }

        static bool FillsScreen(IntPtr window)
        {
            Rect32 w;
            MonitorInfo m = new MonitorInfo();
            m.Size = Marshal.SizeOf(typeof(MonitorInfo));
            if (!GetWindowRect(window, out w) || !GetMonitorInfoW(MonitorFromWindow(window, 2), ref m)) return false;
            return w.L <= m.Monitor.L && w.T <= m.Monitor.T && w.R >= m.Monitor.R && w.B >= m.Monitor.B &&
                (GetWindowLongW(window, -16) & 0x00C00000) != 0x00C00000; // janela maximizada comum tem barra de título
        }

        static string PathOf(uint id)
        {
            IntPtr h = OpenProcess(0x1000, false, id);
            if (h == IntPtr.Zero) return "";
            StringBuilder s = new StringBuilder(1024);
            int n = s.Capacity;
            bool ok = QueryFullProcessImageNameW(h, 0, s, ref n);
            CloseHandle(h);
            return ok ? s.ToString() : "";
        }

        [StructLayout(LayoutKind.Sequential)] struct Rect32 { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public Rect32 Monitor, Work; public int Flags; }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect32 r);
        [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr h, int i);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
        [DllImport("user32.dll")] static extern bool GetMonitorInfoW(IntPtr m, ref MonitorInfo mi);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(uint access, bool inherit, uint id);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, uint flags, StringBuilder s, ref int n);
    }
}
