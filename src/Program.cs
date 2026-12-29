using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace NovaHud
{
    public class HudWindow : Window
    {
        readonly Settings config = Settings.Load();
        readonly Profiles profiles;
        readonly HudView view = new HudView();
        readonly FrameTracer tracer = new FrameTracer();
        readonly Sensors sensors = new Sensors();
        readonly DispatcherTimer timer = new DispatcherTimer(DispatcherPriority.Render);
        readonly string logPath;
        readonly uint ownPid = (uint)Process.GetCurrentProcess().Id;
        Forms.NotifyIcon tray;
        IntPtr hwnd;
        uint profilePid; // última janela cujo perfil foi conferido
        KeyValuePair<string, string> lastGame;
        bool userHidden;
        bool closing;
        DateTime nextSlow, causeUntil, nextInfo;
        uint infoPid, capPid;
        int cap; // limite de FPS que o driver aplica ao jogo em foco
        readonly GameDetector detector = new GameDetector();
        readonly Limiter limiter = new Limiter();
        readonly ActivitySampler activity = new ActivitySampler();
        bool readingInfo;
        DateTime infoWanted, nextTechs;
        int seconds;
        MenuWindow menuWindow;
        IntPtr lastWindow, orbitMenu;
        Remote remote;
        readonly SessionRecorder recorder = new SessionRecorder();
        readonly SteadyFrames steady = new SteadyFrames();
        readonly Settled settled = new Settled();
        readonly SessionStore store = new SessionStore();
        SessionWindow sessionWindow;

        public HudWindow(string logPath)
        {
            this.logPath = logPath;
            profiles = new Profiles(config);
            Title = "Nova Pulse";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = null;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            IsHitTestVisible = false;
            SizeToContent = SizeToContent.WidthAndHeight;
            view.Config = config;
            view.LayoutTransform = new ScaleTransform(config.Scale, config.Scale);
            Content = view;
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            hwnd = new WindowInteropHelper(this).Handle;
            // Cliques atravessam, nunca recebe foco, fora do Alt+Tab.
            SetWindowLong(hwnd, -20, GetWindowLong(hwnd, -20) | 0x20 | 0x80 | 0x08000000);
            HwndSource.FromHwnd(hwnd).AddHook(Hook);
            bool[] keys = ApplyKeys();

            tracer.Start();
            if (tracer.Running) view.Status = "sem jogo em foco";
            else view.Status = tracer.ErrorCode == 5 ? "requer admin" : "erro ETW " + tracer.ErrorCode;

            recorder.Finished += OnSessionFinished;
            recorder.Diagnosed += delegate(Cause c)
            {
                view.Cause = c;
                causeUntil = DateTime.UtcNow.AddSeconds(3);
                view.InvalidateMeasure();
            };
            remote = new Remote(delegate(string what) { Dispatcher.BeginInvoke(new Action(delegate { FromOrbit(what); })); });
            BuildTray();
            if (Array.IndexOf(keys, false) >= 0)
                tray.ShowBalloonTip(5000, "Nova Pulse", "Um atalho já está em uso por outro programa. Troque em Personalizar, Comportamento.",
                    Forms.ToolTipIcon.Info);

            timer.Tick += delegate { Refresh(); };
            timer.Start();
            Refresh();
        }

        // Registra os atalhos escolhidos e diz quais o Windows aceitou: menu, mostrar, posição, visual.
        bool[] ApplyKeys()
        {
            PauseKeys();
            int[] keys = { config.KeyMenu, config.KeyShow, config.KeyMove, config.KeyLook };
            bool[] ok = new bool[keys.Length];
            for (int i = 0; i < keys.Length; i++)
                ok[i] = RegisterHotKey(hwnd, i + 1, 0x4000 | (uint)(keys[i] >> 8), (uint)(keys[i] & 255)); // 0x4000: segurar não repete
            return ok;
        }

        void PauseKeys() { for (int i = 1; i <= 4; i++) UnregisterHotKey(hwnd, i); }

        void Refresh()
        {
            // Os gráficos da cápsula e das caixas se movem, então precisam de mais atualizações.
            timer.Interval = TimeSpan.FromMilliseconds(config.Look == 1 || config.Look == 5 ? 250 : 100);
            tracer.Flush();
            IntPtr fg = GetForegroundWindow();
            uint pid;
            GetWindowThreadProcessId(fg, out pid);
            // Com o menu em foco, continua medindo e acompanhando o jogo que estava aberto.
            // O menu rápido do Nova Orbit abre por cima do jogo: para o overlay, o jogo continua na frente.
            orbitMenu = pid != ownPid && fg != IntPtr.Zero && IsOrbitMenu(fg) ? fg : IntPtr.Zero;
            bool gameFocused = pid != ownPid && orbitMenu == IntPtr.Zero;
            // Numa troca de tela, o Windows pode ficar um instante sem janela em foco: vale a última.
            if ((pid == ownPid || fg == IntPtr.Zero || orbitMenu != IntPtr.Zero) && lastWindow != IntPtr.Zero)
            {
                fg = lastWindow;
                GetWindowThreadProcessId(fg, out pid);
            }
            else lastWindow = fg;

            if (gameFocused && menuWindow == null && pid != 0 && pid != profilePid)
            {
                profilePid = pid;
                if (profiles.Follow(ProcessName((int)pid))) ApplyLook();
            }

            FrameStats measured = pid == 0 ? null : tracer.Get((int)pid);
            bool isGame = measured != null && detector.IsGame(pid, fg, profiles.All);
            view.Frames = steady.Next(pid, measured, ref isGame);
            if (gameFocused && isGame && measured != null) recorder.Frames((int)pid, view.Frames, tracer, sensors);
            if (view.Cause != null && DateTime.UtcNow > causeUntil)
            {
                view.Cause = null;
                view.InvalidateMeasure();
            }
            if (pid != infoPid) { view.Limit = ""; view.hasLatency = false; limiter.Reset(); view.Game = null; infoPid = pid; nextInfo = DateTime.MinValue; }
            if (view.Game != null && view.Game.Live && DateTime.UtcNow >= nextTechs)
            {
                nextTechs = DateTime.UtcNow.AddMilliseconds(100);
                if (view.Game.SetActive(activity.Active((int)pid))) view.InvalidateMeasure();
            }
            if (isGame && capPid != pid)
            {
                capPid = pid;
                cap = 0;
                uint asked = pid;
                string exe = ProcessName((int)pid);
                ThreadPool.QueueUserWorkItem(delegate
                {
                    int found = FpsCap.Read(exe).Value;
                    Dispatcher.BeginInvoke(new Action(delegate { if (capPid == asked) cap = found; }));
                });
            }
            bool wantInfo = config.Tech && isGame;
            if (wantInfo) infoWanted = DateTime.UtcNow;
            else if (activity.Running && !readingInfo && (DateTime.UtcNow - infoWanted).TotalSeconds > 30) activity.Stop();
            if (wantInfo && !readingInfo && DateTime.UtcNow >= nextInfo)
            {
                readingInfo = true;
                // A lista de módulos pode demorar, então é lida fora da thread do desenho.
                nextInfo = DateTime.UtcNow.AddSeconds(3);
                IntPtr window = fg;
                uint target = pid;
                ThreadPool.QueueUserWorkItem(delegate
                {
                    GameInfo info = GameInfo.Read((int)target, window, activity);
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        readingInfo = false;
                        if (target != infoPid) return;
                        if (info.Live) info.SetActive(activity.Active((int)target));
                        view.Game = info;
                        view.InvalidateMeasure();
                    }));
                });
            }
            if (DateTime.UtcNow >= nextSlow)
            {
                nextSlow = DateTime.UtcNow.AddMilliseconds(950);
                seconds++;
                sensors.WantCpuTemp = isGame && config.Cpu;
                view.Sensors = sensors.Read();
                if (isGame && measured != null && view.Sensors.HasGpu)
                    view.Limit = limiter.Add(view.Frames.Fps, view.Sensors.GpuLoad, view.Game == null ? 0 : view.Game.Hz, cap);
                else if (!isGame) { limiter.Reset(); view.Limit = ""; }
                recorder.Second((int)pid, gameFocused, view.Sensors);
                string exe, name;
                if (recorder.IsGame((int)pid, out exe, out name)) lastGame = new KeyValuePair<string, string>(exe, name);
                view.InvalidateMeasure();
                tracer.ActivePids(); // também descarta processos encerrados
                if (logPath != null) WriteLog((int)pid);
            }

            bool firm = settled.Next(isGame, Stopwatch.GetTimestamp() * 1000 / Stopwatch.Frequency);
            if (remote != null) remote.Tell(Remote.Line(config, !userHidden));
            bool visible = !userHidden && !(menuWindow == null && config.OnlyInGames && tracer.Running && !firm);
            // Confere na janela de verdade: na abertura, o WPF a mostra depois da primeira passagem por aqui.
            if (visible != IsWindowVisible(hwnd))
            {
                ShowWindow(hwnd, visible ? 8 : 0); // SW_SHOWNA / SW_HIDE
            }
            if (!visible) return;
            view.InvalidateVisual();
            Place(fg);
        }

        void Place(IntPtr fg)
        {
            MonitorInfo mi = new MonitorInfo();
            mi.Size = Marshal.SizeOf(typeof(MonitorInfo));
            if (!GetMonitorInfo(MonitorFromWindow(fg, 1), ref mi)) return;
            Rect32 win, me;
            Rect32 area = mi.Work;
            if (GetWindowRect(fg, out win) && win.L <= mi.Monitor.L && win.T <= mi.Monitor.T &&
                win.R >= mi.Monitor.R && win.B >= mi.Monitor.B) area = mi.Monitor;
            if (!GetWindowRect(hwnd, out me)) return;
            int w = me.R - me.L, h = me.B - me.T, gap = config.Margin;
            int x = area.L + gap + (int)Math.Round((area.R - area.L - w - 2 * gap) * config.PosX / 100);
            int y = area.T + gap + (int)Math.Round((area.B - area.T - h - 2 * gap) * config.PosY / 100);
            // Embaixo, ele ficaria por cima das opções do menu do Orbit: enquanto o menu está aberto, sobe.
            Rect32 menu;
            if (orbitMenu != IntPtr.Zero && GetWindowRect(orbitMenu, out menu) && menu.L <= area.L && menu.R >= area.R && y + h > menu.T) y = Math.Max(area.T + gap, menu.T - h);
            // HWND_TOPMOST de novo a cada vez: alguns jogos se colocam por cima.
            SetWindowPos(hwnd, new IntPtr(-1), x, y, 0, 0, 0x1 | 0x10);
        }

        void WriteLog(int fgPid)
        {
            using (StreamWriter w = new StreamWriter(logPath, true))
            {
                w.WriteLine("t={0} etw={1} err={2} foco={3}", seconds, tracer.Running, tracer.ErrorCode, fgPid);
                foreach (int p in tracer.ActivePids())
                {
                    FrameStats f = tracer.Get(p);
                    if (f != null) w.WriteLine("  pid={0} src={1} fps={2:0.0} low={3:0.0}", p, f.Source, f.Fps, f.Low1);
                }
            }
        }

        IntPtr Hook(IntPtr h, int msg, IntPtr wp, IntPtr lp, ref bool handled)
        {
            if (msg == 0x312)
            {
                if (wp.ToInt32() == 2) userHidden = !userHidden;
                else if (wp.ToInt32() == 1) OpenMenu();
                else if (wp.ToInt32() == 4)
                {
                    config.NextLook();
                    ApplyLook();
                    profiles.Save();
                    if (menuWindow != null) menuWindow.Sync();
                }
                else
                {
                    config.NextCorner(1);
                    profiles.Save();
                    if (menuWindow != null) menuWindow.Sync();
                }
                Refresh();
                handled = true;
            }
            return IntPtr.Zero;
        }

        // Um toque vindo do menu do Orbit. Vale para o jogo aberto, como nos atalhos.
        void FromOrbit(string what)
        {
            if (what == "Mostrar") userHidden = !userHidden;
            else
            {
                Remote.Apply(what, config);
                userHidden = false; // quem troca quer ver
                ApplyLook();
                profiles.Save();
                if (menuWindow != null) menuWindow.Sync();
            }
            Refresh();
        }

        // A janela do menu rápido, e só ela: a Órbita continua não sendo um jogo.
        static bool IsOrbitMenu(IntPtr w)
        {
            System.Text.StringBuilder s = new System.Text.StringBuilder(16);
            return GetClassName(w, s, s.Capacity) > 0 && s.ToString() == OrbitMenu;
        }
        public static string OrbitMenu = "NovaMenu";

        void OnSessionFinished(Session s)
        {
            store.Add(s);
            if (closing || !config.Summary) return;
            // O Orbit leva um instante para voltar à tela depois do jogo: só então dá para saber o que está na frente.
            DispatcherTimer wait = new DispatcherTimer();
            wait.Interval = TimeSpan.FromSeconds(4);
            wait.Tick += delegate
            {
                wait.Stop();
                // Com outro jogo ou algo em tela cheia, o resumo não aparece por cima: fica em Sessões.
                if (closing || !store.Items.Contains(s) || GameDetector.Busy(profiles.All)) return;
                // Aparece sem roubar o foco de quem já abriu outra coisa.
                OpenSessions(false);
                sessionWindow.Show(s);
            };
            wait.Start();
        }

        void OpenSessions(bool activate)
        {
            if (sessionWindow == null)
            {
                sessionWindow = new SessionWindow(store, config);
                sessionWindow.ShowActivated = activate;
                sessionWindow.Closed += delegate { sessionWindow = null; };
                sessionWindow.Show();
            }
            if (sessionWindow.WindowState == WindowState.Minimized) sessionWindow.WindowState = WindowState.Normal;
            if (activate) sessionWindow.Activate();
        }

        public void OpenMenu()
        {
            if (menuWindow == null)
            {
                menuWindow = new MenuWindow(config, profiles, KnownGames(), ApplyConfig);
                menuWindow.OpenSessions = delegate { OpenSessions(true); };
                menuWindow.PauseKeys = PauseKeys;
                menuWindow.ApplyKeys = ApplyKeys;
                menuWindow.Closed += delegate { menuWindow = null; profilePid = 0; };
                menuWindow.Show();
            }
            if (menuWindow.WindowState == WindowState.Minimized) menuWindow.WindowState = WindowState.Normal;
            menuWindow.Activate();
        }

        void ApplyConfig()
        {
            ApplyLook();
            Refresh();
        }

        void ApplyLook()
        {
            view.LayoutTransform = new ScaleTransform(config.Scale, config.Scale);
            view.InvalidateMeasure();
        }

        static string ProcessName(int pid)
        {
            try { using (Process p = Process.GetProcessById(pid)) return p.ProcessName; }
            catch (ArgumentException) { return ""; }
            catch (InvalidOperationException) { return ""; }
        }

        // Para o menu: o jogo atual, os que têm perfil e os jogados por último.
        List<KeyValuePair<string, string>> KnownGames()
        {
            List<KeyValuePair<string, string>> all = new List<KeyValuePair<string, string>>();
            if (lastGame.Key != null) all.Add(lastGame);
            all.AddRange(profiles.All);
            int recent = 0;
            foreach (Session s in store.Items)
                if (!all.Exists(delegate(KeyValuePair<string, string> g) { return string.Equals(g.Key, s.Exe, StringComparison.OrdinalIgnoreCase); })
                    && recent++ < 4) all.Add(new KeyValuePair<string, string>(s.Exe, s.Name));
            List<KeyValuePair<string, string>> unique = new List<KeyValuePair<string, string>>();
            foreach (KeyValuePair<string, string> x in all)
                if (!unique.Exists(delegate(KeyValuePair<string, string> g) { return string.Equals(g.Key, x.Key, StringComparison.OrdinalIgnoreCase); }))
                    unique.Add(x);
            return unique;
        }

        void BuildTray()
        {
            Forms.ContextMenuStrip menu = new Forms.ContextMenuStrip();
            menu.Opening += delegate { FillMenu(menu); Theme.Style(menu); };
            FillMenu(menu);

            tray = new Forms.NotifyIcon();
            tray.Icon = Theme.Icon();
            tray.Text = "Nova Pulse";
            tray.ContextMenuStrip = menu;
            tray.DoubleClick += delegate { OpenMenu(); };
            tray.Visible = true;
        }

        static string Keys(int s) { return Shortcut.Text(s).Replace(" + ", "+").Replace("&", "&&"); }

        void FillMenu(Forms.ContextMenuStrip menu)
        {
            menu.Items.Clear();
            menu.Items.Add("Personalizar... (" + Keys(config.KeyMenu) + ")", null, delegate { OpenMenu(); });
            menu.Items.Add("Sessões...", null, delegate { OpenSessions(true); });
            menu.Items.Add(new Forms.ToolStripSeparator());
            Item(menu.Items, "Mostrar overlay (" + Keys(config.KeyShow) + ")", !userHidden, delegate { userHidden = !userHidden; });
            Item(menu.Items, "Só mostrar em jogos", config.OnlyInGames, delegate { config.OnlyInGames = !config.OnlyInGames; });
            menu.Items.Add(new Forms.ToolStripSeparator());

            Forms.ToolStripMenuItem look = new Forms.ToolStripMenuItem("Visual (" + Keys(config.KeyLook) + ")");
            string[] looks = { "Cápsula", "NVIDIA", "AMD", "Clássico", "Retrô" };
            for (int i = 0; i < looks.Length; i++)
            {
                int n = Settings.Looks[i];
                Item(look.DropDownItems, looks[i], config.Look == n, delegate { config.SetLook(n); });
            }
            menu.Items.Add(look);

            Forms.ToolStripMenuItem pos = new Forms.ToolStripMenuItem("Posição (" + Keys(config.KeyMove) + ")");
            string[] names = { "Superior esquerdo", "Superior direito", "Inferior direito", "Inferior esquerdo", "Centro em cima", "Centro embaixo" };
            for (int i = 0; i < names.Length; i++)
            {
                int c = i;
                Item(pos.DropDownItems, names[i], config.Spot == c, delegate { config.Corner = c; });
            }
            menu.Items.Add(pos);

            menu.Items.Add(new Forms.ToolStripSeparator());
            menu.Items.Add("Sair", null, delegate { Close(); });
        }

        void Item(Forms.ToolStripItemCollection to, string text, bool on, Action act)
        {
            Forms.ToolStripMenuItem it = new Forms.ToolStripMenuItem(text);
            it.Checked = on;
            it.Click += delegate
            {
                act();
                profiles.Save();
                ApplyConfig();
                if (menuWindow != null) menuWindow.Sync();
            };
            to.Add(it);
        }

        protected override void OnClosed(EventArgs e)
        {
            timer.Stop();
            closing = true;
            recorder.CloseAll(); // guarda a partida em andamento
            PauseKeys();
            if (remote != null) remote.Dispose();
            tray.Visible = false;
            tray.Dispose();
            tracer.Dispose();
            activity.Dispose();
            sensors.Dispose();
            base.OnClosed(e);
        }

        [StructLayout(LayoutKind.Sequential)]
        struct Rect32 { public int L, T, R, B; }
        [StructLayout(LayoutKind.Sequential)]
        struct MonitorInfo { public int Size; public Rect32 Monitor, Work; public int Flags; }

        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int max);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint f);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Rect32 r);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, uint f);
        [DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref MonitorInfo mi);
        [DllImport("user32.dll")] static extern bool RegisterHotKey(IntPtr h, int id, uint mod, uint vk);
        [DllImport("user32.dll")] static extern bool UnregisterHotKey(IntPtr h, int id);
    }

    // Uma campainha: quem abre o programa de novo pede ao que já está aberto que mostre o menu.
    // O aberto roda como administrador, então a permissão tem de ser dada; ela só serve para tocar.
    public class MenuCall : IDisposable
    {
        public static string Name = "NovaPulseMenu"; // os testes trocam
        readonly EventWaitHandle bell;
        readonly RegisteredWaitHandle wait;

        public MenuCall(Action open)
        {
            EventWaitHandleSecurity who = new EventWaitHandleSecurity();
            who.AddAccessRule(new EventWaitHandleAccessRule(System.Security.Principal.WindowsIdentity.GetCurrent().User,
                EventWaitHandleRights.FullControl, AccessControlType.Allow));
            bool made;
            try { bell = new EventWaitHandle(false, EventResetMode.AutoReset, Name, out made, who); }
            catch (UnauthorizedAccessException) { return; } // sem campainha, o resto funciona
            wait = ThreadPool.RegisterWaitForSingleObject(bell, delegate { open(); }, null, -1, false);
        }

        // Toca, esperando até "ms" que alguém esteja lá para ouvir.
        public static bool Ring(int ms)
        {
            for (int t = 0; ; t += 200)
            {
                try { using (EventWaitHandle b = EventWaitHandle.OpenExisting(Name, EventWaitHandleRights.Modify)) return b.Set(); }
                catch (WaitHandleCannotBeOpenedException) { }
                catch (UnauthorizedAccessException) { return false; }
                if (t >= ms) return false;
                Thread.Sleep(200);
            }
        }

        public void Dispose()
        {
            if (bell == null) return;
            wait.Unregister(null);
            bell.Dispose();
        }
    }

    public static class Program
    {
        // --sem-admin   não pede elevação (fica sem FPS)
        // --desinstalar remove o programa (usado por "Aplicativos instalados")
        // --menu        já abre a janela de personalização
        // --instalar    liga o início com o Windows e continua aberto
        // --log ARQUIVO grava a cada segundo o FPS de todos os processos (diagnóstico)
        // --teste PASTA usa os dados dessa pasta e aceita sessões de 5 s
        // --segundos N  fecha sozinho depois de N segundos
        [STAThread]
        public static void Main(string[] args)
        {
            bool elevate = Array.IndexOf(args, "--sem-admin") < 0;
            string log = Arg(args, "--log");
            string secs = Arg(args, "--segundos");
            string test = Arg(args, "--teste");
            if (test != null)
            {
                Settings.FilePath = Path.Combine(test, "NovaPulse.ini");
                SessionRecorder.MinSeconds = 5;
            }

            bool admin = Startup.IsAdmin;
            if (!admin && args.Length == 0 && Startup.IsCurrent)
            {
                // Quem clica no programa quer ver alguma coisa: o menu do que já está aberto ou do que vai abrir, sem UAC.
                if (MenuCall.Ring(0)) return;
                if (Startup.RunViaTask()) { MenuCall.Ring(15000); return; }
            }
            if (elevate && !admin)
            {
                try
                {
                    ProcessStartInfo psi = new ProcessStartInfo(typeof(Program).Assembly.Location);
                    psi.UseShellExecute = true;
                    psi.Verb = "runas";
                    psi.Arguments = args.Length == 0 ? "" : "\"" + string.Join("\" \"", args) + "\"";
                    Process.Start(psi);
                    return;
                }
                catch (Win32Exception) { } // recusou o UAC: segue sem FPS
            }
            if (Array.IndexOf(args, "--desinstalar") >= 0)
            {
                if (admin) Uninstall();
                return;
            }

            // Abrir de novo substitui a instância anterior.
            try { CloseOthers(Process.GetCurrentProcess().ProcessName); CloseOthers("NovaPulse"); CloseOthers("NovaHud"); }
            catch (Win32Exception) { return; } // a outra é admin e esta não

            if (admin) Startup.UpdateInstalled();

            bool first;
            using (Mutex m = new Mutex(true, "NovaPulseSingleInstance", out first))
            {
                if (!first) return;
                Application app = new Application();
                Theme.Apply(app);
                MenuWindow.UseDriver();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                if (admin && Array.IndexOf(args, "--instalar") >= 0)
                {
                    string error = Startup.Enable(new Profiles(Settings.Load()));
                    if (error != null) MessageBox.Show(error, "Nova Pulse");
                }
                HudWindow w = new HudWindow(log);
                if (secs != null)
                {
                    DispatcherTimer t = new DispatcherTimer();
                    t.Interval = TimeSpan.FromSeconds(int.Parse(secs));
                    t.Tick += delegate { w.Close(); };
                    t.Start();
                }
                using (MenuCall call = new MenuCall(delegate { w.Dispatcher.BeginInvoke(new Action(w.OpenMenu)); }))
                {
                if (Array.IndexOf(args, "--menu") >= 0) w.Loaded += delegate { w.OpenMenu(); };
                app.Run(w);
                }
            }
        }

        public static void CloseOthers(string name)
        {
            int self = Process.GetCurrentProcess().Id;
            foreach (Process old in Process.GetProcessesByName(name))
            {
                if (old.Id == self) continue;
                try { CloseInstance(old); }
                catch (InvalidOperationException) { } // já tinha fechado
            }
        }

        static void Uninstall()
        {
            MessageBoxResult r = MessageBox.Show("Apagar também suas configurações, perfis e sessões?\n\n" +
                "Sim: remove tudo.\nNão: remove só o programa.\n\n" +
                "Limites de FPS que você definiu ficam no driver da NVIDIA. Para tirá-los, cancele e use o menu do Nova Pulse antes.",
                "Desinstalar o Nova Pulse", MessageBoxButton.YesNoCancel, MessageBoxImage.Question, MessageBoxResult.Cancel);
            if (r == MessageBoxResult.Cancel) return;
            CloseOthers("NovaPulse");
            string error = Installer.Uninstall(r == MessageBoxResult.Yes);
            MessageBox.Show(error == null ? "O Nova Pulse foi removido." : "Não consegui remover. " + error, "Nova Pulse");
            if (error == null) Installer.DeleteProgramLater(); // só depois da mensagem: com ela aberta o .exe está em uso
        }

        // Pede para fechar normalmente, o que salva a sessão em andamento; só força se não responder.
        static void CloseInstance(Process old)
        {
            foreach (string title in new string[] { "Nova Pulse", "NovaHud" })
            {
                IntPtr h = IntPtr.Zero;
                while ((h = FindWindowEx(IntPtr.Zero, h, null, title)) != IntPtr.Zero)
                {
                    uint pid;
                    GetWindowThreadProcessId(h, out pid);
                    if (pid == old.Id) PostMessage(h, 0x10, IntPtr.Zero, IntPtr.Zero); // WM_CLOSE
                }
            }
            if (old.WaitForExit(3000)) return;
            old.Kill();
            old.WaitForExit(3000);
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr h, uint msg, IntPtr w, IntPtr l);

        static string Arg(string[] args, string name)
        {
            int i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
    }
}
