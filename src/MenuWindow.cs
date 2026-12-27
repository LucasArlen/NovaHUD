using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace NovaHud
{
    // Janela de personalização. O layout está em Menu.xaml; aqui fica a ligação com Settings.
    public class MenuWindow : Window
    {
        readonly Settings config;
        readonly Action changed;
        readonly FrameworkElement root;
        readonly HudView preview = new HudView();
        readonly DispatcherTimer animation = new DispatcherTimer();
        readonly DispatcherTimer saver = new DispatcherTimer();
        readonly Random random = new Random();
        readonly List<double> frames = new List<double>();
        long total;
        int sim;
        bool loading, pending;

        readonly Profiles profiles;
        readonly List<KeyValuePair<string, string>> games; // executável, nome
        public Action OpenSessions;

        public MenuWindow(Settings config, Profiles profiles, List<KeyValuePair<string, string>> games, Action changed)
        {
            this.profiles = profiles;
            this.games = games;
            this.config = config;
            this.changed = changed;
            Theme.Apply(Application.Current);
            Title = "Nova Pulse";
            Icon = Theme.WindowIcon;
            Width = 1150;
            Height = Math.Min(860, SystemParameters.WorkArea.Height - 20);
            MinWidth = 1040;
            MinHeight = 560;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            root = Theme.LoadLayout("Menu.xaml");
            Content = root;

            preview.Config = config;
            preview.Status = "sem jogo em foco";
            Get<Viewbox>("PreviewBox").Child = preview;

            BuildScopes();
            BuildColors();
            BuildFonts();
            NameControls(root);
            foreach (RadioButton r in Get<Panel>("NavBox").Children)
            {
                int n = int.Parse((string)r.Tag);
                r.Checked += delegate { ShowPage(n); };
            }
            Select("NavBox", 0);
            Radios("FontBox", delegate(int v) { config.Font = FontNames[v]; });
            Radios("LookBox", delegate(int v) { config.SetLook(v); SyncPlace(); });
            Radios("CornerBox", delegate(int v) { config.Corner = v; SyncPlace(); });
            Slide("PosX", delegate(double v) { config.PosX = v; SyncPlace(); });
            Slide("PosY", delegate(double v) { config.PosY = v; SyncPlace(); });
            Get<Viewbox>("PreviewBox").SizeChanged += delegate { MovePreview(); };
            Get<Border>("Scene").SizeChanged += delegate { MovePreview(); };
            Radios("Colors", delegate(int v) { config.Accent = v; });
            Slide("Scale", delegate(double v) { config.Scale = v / 100; });
            Slide("Back", delegate(double v) { config.Back = v / 100; });
            Slide("Glow", delegate(double v) { config.Glow = v / 100; });
            Slide("Flare", delegate(double v) { config.Flare = v / 100; });
            Slide("Gap", delegate(double v) { config.Margin = (int)v; });
            Slide("Temp", delegate(double v) { config.AlertTemp = (int)v; });
            Check("Gpu", delegate(bool v) { config.Gpu = v; });
            Check("Vram", delegate(bool v) { config.Vram = v; });
            Check("Cpu", delegate(bool v) { config.Cpu = v; });
            Check("Ram", delegate(bool v) { config.Ram = v; });
            Check("Tech", delegate(bool v) { config.Tech = v; });
            Check("Full", delegate(bool v) { config.Full = v; });
            Check("Slim", delegate(bool v) { config.Slim = v; });
            Check("Graph", delegate(bool v) { config.Graph = v; });
            Check("OnlyGames", delegate(bool v) { config.OnlyInGames = v; });
            Check("Summary", delegate(bool v) { config.Summary = v; });
            Check("Alert", delegate(bool v) { config.Alert = v; });
            Check("Why", delegate(bool v) { config.Why = v; });

            BuildCap();
            BuildKeys();
            foreach (string n in Numbers) BuildNumber(n);
            root.PreviewMouseDown += delegate(object o, MouseButtonEventArgs e)
            {
                if (box != null && !box.IsMouseOver) EndEdit(true);
            };

            CheckBox boot = Get<CheckBox>("Boot");
            boot.IsChecked = Startup.Enabled;
            boot.IsEnabled = Startup.IsAdmin; // sem admin não dá para criar a tarefa
            boot.Click += delegate
            {
                string error = boot.IsChecked == true ? Startup.Enable(profiles) : Startup.Disable();
                if (error == null) return;
                boot.IsChecked = Startup.Enabled;
                MessageBox.Show(this, "Não consegui mudar o início com o Windows.\n\n" + error, "Nova Pulse",
                    MessageBoxButton.OK, MessageBoxImage.Warning);
            };

            foreach (Button b in Get<Panel>("Presets").Children)
            {
                int n = int.Parse((string)b.Tag);
                b.Click += delegate { Preset(n); };
            }
            Get<HeaderedContentControl>("About").Header = "Nova Pulse " + Installer.Version;
            Get<Button>("Site").Click += delegate { Installer.OpenSite(Installer.Site); };
            Get<Button>("Driver").Click += delegate { Installer.OpenSite(CpuTemp.DriverSite); };
            Get<Button>("License").Visibility = License() == null ? Visibility.Collapsed : Visibility.Visible;
            Get<Button>("License").Click += delegate { ShowLicense(); };
            ShowDriver(CpuTemp.DriverMissing);
            Activated += delegate { ShowDriver(CpuTemp.DriverMissing); }; // some quando a pessoa volta com o PawnIO instalado
            Get<Button>("Sessions").Click += delegate { if (OpenSessions != null) OpenSessions(); };
            Get<Button>("Reset").Click += delegate { profiles.ResetActive(); DropCap(); Sync(); Changed(); if (ApplyKeys != null) ApplyKeys(); };

            // Só afetam a prévia, não são configurações.
            foreach (RadioButton r in Get<Panel>("SimBox").Children)
            {
                int n = int.Parse((string)r.Tag);
                r.Checked += delegate { sim = n; frames.Clear(); Animate(); };
            }
            foreach (RadioButton r in Get<Panel>("SceneBox").Children)
            {
                int n = int.Parse((string)r.Tag);
                r.Checked += delegate { Get<Border>("Scene").Background = Landscape(n); };
            }

            saver.Interval = TimeSpan.FromMilliseconds(500);
            saver.Tick += delegate { SaveNow(); };
            animation.Interval = TimeSpan.FromMilliseconds(100);
            animation.Tick += delegate { if (WindowState != WindowState.Minimized) Animate(); };
            Select("SimBox", 0);
            Select("SceneBox", 0);
            Sync();
        }

        public T Get<T>(string name) where T : class { return (T)root.FindName(name); }

        static readonly string[] PageNames = { "Aparência", "Tamanho e posição", "O que mostrar", "Comportamento" };

        void ShowPage(int n)
        {
            EndEdit(true);
            // Na página de posição a prévia fica menor, para dar para ver o overlay andando nos dois eixos.
            Get<Viewbox>("PreviewBox").MaxHeight = n == 1 ? 110 : double.PositiveInfinity;
            Get<TextBlock>("PageTitle").Text = PageNames[n];
            UIElementCollection pages = Get<Panel>("Pages").Children;
            for (int i = 0; i < pages.Count; i++) pages[i].Visibility = i == n ? Visibility.Visible : Visibility.Collapsed;
            Get<ScrollViewer>("Scroller").ScrollToTop();
            // A página entra subindo, como nas Configurações do Windows.
            Duration time = TimeSpan.FromMilliseconds(180);
            TranslateTransform move = new TranslateTransform();
            pages[n].RenderTransform = move;
            DoubleAnimation up = new DoubleAnimation(24, 0, time);
            up.EasingFunction = new CubicEase();
            if (!SystemParameters.ClientAreaAnimation) return;
            move.BeginAnimation(TranslateTransform.YProperty, up);
            pages[n].BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, time));
        }

        // O título de cada cartão vira o nome do controle, para leitores de tela.
        static void NameControls(DependencyObject parent)
        {
            foreach (object o in LogicalTreeHelper.GetChildren(parent))
            {
                DependencyObject child = o as DependencyObject;
                if (child == null) continue;
                HeaderedContentControl card = child as HeaderedContentControl;
                if (card != null)
                {
                    DependencyObject target = card.Content as Control;
                    Panel p = card.Content as Panel;
                    if (p != null) foreach (UIElement e in p.Children) if (e is Slider) target = e;
                    if (target != null && !(target is Button)) System.Windows.Automation.AutomationProperties.SetName(target, (string)card.Header);
                }
                RadioButton r = child as RadioButton;
                if (r != null && r.Content == null && r.ToolTip is string) System.Windows.Automation.AutomationProperties.SetName(r, (string)r.ToolTip);
                NameControls(child);
            }
        }

        // Os lugares prontos e os dois eixos mostram a mesma posição.
        void SyncPlace()
        {
            loading = true;
            Select("CornerBox", config.Spot);
            Get<Slider>("PosX").Value = config.PosX;
            Get<Slider>("PosY").Value = config.PosY;
            Get<Slider>("Back").Value = Math.Round(config.Back * 100); // muda junto com o visual
            loading = false;
        }

        void MovePreview()
        {
            Viewbox box = Get<Viewbox>("PreviewBox");
            Border scene = Get<Border>("Scene");
            double x = scene.ActualWidth - 34 - box.ActualWidth, y = scene.ActualHeight - 34 - box.ActualHeight; // margens e borda
            box.RenderTransform = new TranslateTransform(Math.Max(0, x) * config.PosX / 100, Math.Max(0, y) * config.PosY / 100);
        }

        // Copia a configuração para os controles (ao abrir, em estilos prontos e nos atalhos).
        public void Sync()
        {
            loading = true;
            Select("LookBox", config.Look);
            SyncPlace();
            loading = true;
            Select("Colors", config.Accent);
            Select("FontBox", Array.IndexOf(FontNames, config.Font));
            Get<Slider>("Scale").Value = Math.Round(config.Scale * 100);
            Get<Slider>("Glow").Value = Math.Round(config.Glow * 100);
            Get<Slider>("Flare").Value = Math.Round(config.Flare * 100);
            Get<Slider>("Gap").Value = config.Margin;
            Get<Slider>("Temp").Value = config.AlertTemp;
            Get<CheckBox>("Gpu").IsChecked = config.Gpu;
            Get<CheckBox>("Vram").IsChecked = config.Vram;
            Get<CheckBox>("Cpu").IsChecked = config.Cpu;
            Get<CheckBox>("Ram").IsChecked = config.Ram;
            Get<CheckBox>("Tech").IsChecked = config.Tech;
            Get<CheckBox>("Full").IsChecked = config.Full;
            Get<CheckBox>("Slim").IsChecked = config.Slim;
            Get<CheckBox>("Graph").IsChecked = config.Graph;
            Get<CheckBox>("OnlyGames").IsChecked = config.OnlyInGames;
            Get<CheckBox>("Summary").IsChecked = config.Summary;
            Get<CheckBox>("Alert").IsChecked = config.Alert;
            Get<CheckBox>("Why").IsChecked = config.Why;
            loading = false;
            UpdateUi();
            UpdateScope();
            LoadCap();
        }

        // ---- Atalhos: clica no botão e aperta a combinação nova ----

        public Action PauseKeys;       // solta os atalhos, para a combinação chegar até aqui
        public Func<bool[]> ApplyKeys; // registra os de config e diz quais o Windows aceitou
        static readonly string[] KeyNames = { "KeyMenu", "KeyShow", "KeyMove", "KeyLook" };
        int waiting = -1; // botão que espera uma combinação

        int KeyOf(int i) { return i == 0 ? config.KeyMenu : i == 1 ? config.KeyShow : i == 2 ? config.KeyMove : config.KeyLook; }

        void SetKey(int i, int s) { if (i == 0) config.KeyMenu = s; else if (i == 1) config.KeyShow = s; else if (i == 2) config.KeyMove = s; else config.KeyLook = s; }

        void BuildKeys()
        {
            for (int k = 0; k < KeyNames.Length; k++)
            {
                int i = k;
                Button b = Get<Button>(KeyNames[i]);
                b.Click += delegate
                {
                    bool again = waiting == i;
                    EndKey();
                    if (again) return;
                    waiting = i;
                    if (PauseKeys != null) PauseKeys();
                    b.Content = "Aperte as teclas...";
                    KeyNote("Esc cancela.");
                    b.Focus();
                };
                b.LostKeyboardFocus += delegate { if (IsActive && waiting == i) EndKey(); };
                b.PreviewKeyDown += delegate(object o, KeyEventArgs e)
                {
                    if (waiting != i) return;
                    e.Handled = true;
                    if (!e.IsRepeat) PressKey(e.Key == Key.System ? e.SystemKey : e.Key == Key.DeadCharProcessed ? e.DeadCharProcessedKey : e.Key, Keyboard.Modifiers);
                };
            }
            Deactivated += delegate { EndKey(); }; // fora desta janela os atalhos voltam a valer
            KeyNote("");
        }

        void KeyNote(string text) { Get<TextBlock>("KeyNote").Text = text == "" ? "Clique num atalho para trocar." : text; }

        public void PressKey(Key key, ModifierKeys with)
        {
            if (key >= Key.LeftShift && key <= Key.RightAlt || key == Key.LWin || key == Key.RWin) return; // falta a tecla principal
            if (key == Key.Escape) { EndKey(); return; }
            int i = waiting, s = Shortcut.Of(key, with), old = KeyOf(i);
            if (!Shortcut.Valid(s))
            {
                KeyNote("Sozinhas, só F1 a F11, Insert, Home, End, Page Up, Page Down, Pause e o teclado numérico. "
                    + "Teclas F também vão com Ctrl, Alt ou Shift; as outras pedem duas delas. Esc cancela.");
                return;
            }
            for (int j = 0; j < KeyNames.Length; j++)
                if (j != i && KeyOf(j) == s) { KeyNote(Shortcut.Text(s) + " já é outro atalho do Nova Pulse. Tente outra combinação."); return; }
            SetKey(i, s);
            if (ApplyKeys != null && !ApplyKeys()[i])
            {
                SetKey(i, old);
                PauseKeys();
                KeyNote(Shortcut.Text(s) + " já está em uso por outro programa. Tente outra combinação.");
                return;
            }
            waiting = -1;
            KeyNote(s >> 8 != 0 ? "" : "Com o Nova Pulse aberto, a tecla " + Shortcut.Text(s) + " sozinha não funciona mais nos jogos e nos outros programas.");
            Changed();
        }

        void EndKey()
        {
            if (waiting < 0) return;
            waiting = -1;
            if (ApplyKeys != null) ApplyKeys();
            KeyNote("");
            UpdateUi();
        }

        // ---- Dois cliques no número abrem a edição ----

        static readonly string[] Numbers = { "PosX", "PosY", "Scale", "Gap", "Back", "Glow", "Flare", "Temp", "Cap" };
        TextBox box;
        string editing, before;

        void BuildNumber(string name)
        {
            TextBlock label = Get<TextBlock>(name + "V");
            label.Background = Brushes.Transparent; // a área toda recebe o clique, não só as letras
            label.Cursor = Cursors.IBeam;
            label.ToolTip = "Dois cliques para digitar";
            label.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e)
            {
                if (e.ClickCount != 2) return;
                e.Handled = true;
                Edit(name);
            };
        }

        void Edit(string name)
        {
            EndEdit(true);
            TextBlock label = Get<TextBlock>(name + "V");
            double now = name == "Cap" ? cap : Get<Slider>(name).Value;
            editing = name;
            before = now.ToString("0.#");
            box = new TextBox();
            box.Text = before;
            box.MaxLength = 6;
            box.Width = Math.Max(60, label.ActualWidth);
            box.Margin = label.Margin;
            box.TextAlignment = TextAlignment.Right;
            box.VerticalAlignment = VerticalAlignment.Center;
            HeaderedContentControl card = ((FrameworkElement)label.Parent).Parent as HeaderedContentControl;
            if (card != null) System.Windows.Automation.AutomationProperties.SetName(box, (string)card.Header);
            TextBox mine = box;
            // Trocar de janela não fecha a edição, e uma caixa já fechada perde o foco com atraso.
            box.LostKeyboardFocus += delegate { if (IsActive && box == mine) EndEdit(true); };
            box.PreviewKeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.Key != Key.Enter && e.Key != Key.Escape) return;
                e.Handled = true;
                EndEdit(e.Key == Key.Enter);
            };
            Panel row = (Panel)label.Parent;
            row.Children.Insert(row.Children.IndexOf(label), box);
            label.Visibility = Visibility.Collapsed;
            box.SelectAll();
            box.Focus();
        }

        void EndEdit(bool keep)
        {
            if (box == null) return;
            TextBox done = box;
            box = null; // tirar a caixa da tela também tira o foco dela
            TextBlock label = Get<TextBlock>(editing + "V");
            ((Panel)label.Parent).Children.Remove(done);
            label.Visibility = Visibility.Visible;
            double v;
            string text = done.Text.Trim().TrimEnd('%', '°').Trim().Replace(',', '.');
            if (!keep || done.Text == before || !double.TryParse(text, System.Globalization.NumberStyles.AllowDecimalPoint | System.Globalization.NumberStyles.AllowLeadingSign,
                System.Globalization.CultureInfo.InvariantCulture, out v)) return;
            v = Math.Round(v, editing == "PosX" || editing == "PosY" ? 1 : 0);
            Slider bar = Get<Slider>(editing);
            // O limite de FPS aceita mais do que a barra mostra; 0 é sem limite.
            if (editing == "Cap") ChooseCap(v <= 0 ? 0 : (int)Math.Max(FpsCap.Min, Math.Min(FpsCap.Max, v)));
            else bar.Value = Math.Max(bar.Minimum, Math.Min(bar.Maximum, v));
        }

        // ---- Limite de FPS: mora no driver da NVIDIA, então é lido e gravado lá ----

        // Só o programa de verdade liga isto; os testes nunca mexem no driver.
        public static Func<string, FpsCap.State> ReadCap;
        public static Func<string, string, int, string> WriteCap;
        public static Func<string, string> ClearCap;

        public static void UseDriver() { ReadCap = FpsCap.Read; WriteCap = FpsCap.Write; ClearCap = FpsCap.Clear; }

        readonly DispatcherTimer capSaver = new DispatcherTimer();
        int cap, capAsk;
        bool capPending;

        void BuildCap()
        {
            int hz = GameInfo.ScreenHz();
            Slider bar = Get<Slider>("Cap");
            bar.Maximum = Math.Max(240, hz);
            bar.ValueChanged += delegate { if (!loading) ChooseCap(bar.Value < 30 ? 0 : (int)bar.Value); };
            Button gsync = Get<Button>("CapGsync");
            gsync.Visibility = hz >= 60 ? Visibility.Visible : Visibility.Collapsed;
            gsync.Tag = FpsCap.ForGsync(hz).ToString();
            gsync.Content = "G-SYNC (" + gsync.Tag + ")";
            foreach (Button b in Get<Panel>("CapPresets").Children)
            {
                int n = int.Parse((string)b.Tag);
                b.Click += delegate { ChooseCap(n); };
            }
            capSaver.Interval = TimeSpan.FromMilliseconds(500);
            capSaver.Tick += delegate { SaveCap(); };
        }

        void ShowCap(int value, string note)
        {
            cap = value;
            bool was = loading;
            loading = true;
            Get<Slider>("Cap").Value = value == 0 ? 29 : value;
            loading = was;
            Get<TextBlock>("CapV").Text = value == 0 ? "Sem limite" : value + " FPS";
            Get<TextBlock>("CapNote").Text = note;
        }

        void ChooseCap(int value)
        {
            ShowCap(value, "");
            capPending = true;
            capSaver.Stop();
            capSaver.Start(); // espera parar de arrastar
        }

        void SaveCap()
        {
            capSaver.Stop();
            if (!capPending || WriteCap == null) return;
            capPending = false;
            capAsk++; // uma leitura em andamento já ficou velha
            string error = WriteCap(profiles.Active, NameOf(profiles.Active), cap);
            Get<TextBlock>("CapNote").Text = error ?? "Salvo. Se o jogo estiver aberto, feche e abra de novo para valer.";
        }

        void DropCap()
        {
            capSaver.Stop();
            capPending = false;
            if (ClearCap != null) ClearCap(profiles.Active);
        }

        // O driver leva uns 0,2 s para responder, então a leitura não segura a janela.
        void LoadCap()
        {
            if (capPending) return;
            string exe = profiles.Active;
            int ask = ++capAsk;
            Get<UIElement>("CapRows").IsEnabled = false;
            Func<string, FpsCap.State> read = ReadCap;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                FpsCap.State s = read == null ? new FpsCap.State() : read(exe);
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (ask != capAsk) return;
                    Get<UIElement>("CapRows").IsEnabled = s.Ok;
                    ShowCap(s.Value, !s.Ok ? "O limite de FPS é só para placas NVIDIA. Nas AMD, use o Radeon Chill ou o FRTC, no Adrenalin."
                        : exe != "" && s.Own < 0 && s.Global > 0 ? "Seguindo o limite de todos os jogos." : "");
                }));
            });
        }

        void Changed()
        {
            if (loading) return;
            UpdateUi();
            changed();
            saver.Stop();
            pending = true;
            saver.Start(); // espera parar de arrastar antes de gravar
        }

        void UpdateUi()
        {
            Get<TextBlock>("ScaleV").Text = Math.Round(config.Scale * 100) + "%";
            Get<TextBlock>("BackV").Text = config.Back == 0 ? "Nenhum" : Math.Round(config.Back * 100) + "%";
            Get<TextBlock>("GlowV").Text = Math.Round(config.Glow * 100) + "%";
            Get<TextBlock>("FlareV").Text = Math.Round(config.Flare * 100) + "%";
            Get<TextBlock>("PosXV").Text = config.PosX.ToString("0.#") + "%";
            Get<TextBlock>("PosYV").Text = config.PosY.ToString("0.#") + "%";
            Get<TextBlock>("GapV").Text = config.Margin + " px";
            Get<TextBlock>("TempV").Text = config.AlertTemp + "°";
            Get<UIElement>("ShineRows").IsEnabled = config.Look >= 2 && config.Look <= 4;
            Get<UIElement>("Presets").IsEnabled = config.Look != 5;
            Get<UIElement>("SlimRow").IsEnabled = config.Look == 1 || config.Look == 3 || config.Look == 4; // os outros não têm duas colunas
            Get<UIElement>("ColorRow").IsEnabled = config.Look != 3 && config.Look != 4; // NVIDIA e AMD têm cor própria
            Get<UIElement>("TempRow").IsEnabled = config.Alert;

            for (int i = 0; i < KeyNames.Length; i++) if (i != waiting) Get<Button>(KeyNames[i]).Content = Shortcut.Text(KeyOf(i));
            System.Windows.Automation.AutomationProperties.SetHelpText(Get<UIElement>("CornerCard"),
                "Lugares prontos. No jogo, " + Shortcut.Text(config.KeyMove) + " passa para o próximo");

            MovePreview();
            preview.LayoutTransform = new ScaleTransform(config.Scale, config.Scale);
            preview.InvalidateMeasure();
            preview.InvalidateVisual();
        }

        void Preset(int n)
        {
            //                 sem fundo discreto forte máximo
            double[] back = { 0, 0.6, 0.75, 0.9 };
            double[] glow = { 0, 0, 0.5, 1 };
            double[] flare = { 0.6, 1, 1.2, 2 };
            config.Accent = n == 0 ? 1 : 0;
            config.Background = back[n];
            config.Glow = glow[n];
            config.Flare = flare[n];
            Sync();
            Changed();
        }

        void Animate()
        {
            SensorData s = new SensorData();
            s.HasGpu = true;
            s.GpuLoad = sim == 3 ? 4 : 91;
            s.GpuTemp = sim == 2 ? 89 : sim == 3 ? 42 : 66;
            s.GpuWatts = sim == 3 ? 38 : 214;
            s.GpuMhz = sim == 3 ? 1365 : 2790;
            preview.Cause = sim == 1 ? Cause.Vram : null;
            s.VramUsed = sim == 1 ? 11.7 : 8.2; s.VramTotal = 12;
            s.CpuLoad = 34; s.CoreLoad = 81; s.CpuTemp = 64; s.CpuWatts = 78;
            s.GpuFan = 46; s.GpuMemMhz = 14001; s.GpuPower = 86;
            preview.Limit = sim == 3 ? "" : "GPU";
            s.CpuGhz = 4.45;
            s.GpuName = "RTX 5070"; s.CpuName = "Ryzen 7 5800X";
            GameInfo g = new GameInfo();
            g.Api = "DX12"; g.Resolution = "3440×1440"; g.Hz = 165;
            g.Techs.Add("RT");
            g.Techs.Add("DLSS 5");
            g.Techs.Add("FG");
            preview.Game = sim == 3 ? null : g;
            s.RamUsed = 18.4; s.RamTotal = 48;
            preview.Sensors = s;

            if (sim == 3) preview.Frames = null;
            else
            {
                double ms = 1000.0 / 144;
                for (int i = frames.Count == 0 ? 180 : 14; i > 0; i--)
                {
                    double f = ms * (0.94 + 0.12 * random.NextDouble());
                    if (sim == 1 && random.Next(30) == 0) f *= 2 + 2.5 * random.NextDouble();
                    frames.Add(f);
                    total++;
                }
                if (frames.Count > 180) frames.RemoveRange(0, frames.Count - 180);
                FrameStats st = new FrameStats();
                st.Fps = sim == 1 ? 118 : 144;
                st.FrameMs = 1000 / st.Fps;
                st.RealFps = st.Fps / 2; // a prévia simula Frame Gen
                st.Low1 = sim == 1 ? 41 : 131;
                st.Low01 = sim == 1 ? 28 : 112;
                st.Latency = 21;
                st.Total = total;
                st.Recent = frames.ToArray();
                preview.Frames = st;
            }
            preview.InvalidateMeasure();
            preview.InvalidateVisual();
        }

        void SaveNow()
        {
            saver.Stop();
            pending = false;
            profiles.Save(NameOf(profiles.Active));
            UpdateScope();
        }

        string NameOf(string exe)
        {
            foreach (KeyValuePair<string, string> g in games)
                if (string.Equals(g.Key, exe, StringComparison.OrdinalIgnoreCase)) return g.Value;
            return exe;
        }

        void BuildScopes()
        {
            AddScope("", "Todos os jogos");
            foreach (KeyValuePair<string, string> g in games) AddScope(g.Key, g.Value);
            ComboBox box = Get<ComboBox>("ScopeBox");
            if (box.SelectedItem == null) box.SelectedIndex = 0;
            box.SelectionChanged += delegate
            {
                ComboBoxItem item = box.SelectedItem as ComboBoxItem;
                if (item == null) return;
                SaveCap();
                if (pending) SaveNow(); // o que mudou há pouco pertence ao perfil anterior
                profiles.Select((string)item.Tag);
                Sync();
                changed();
            };
            Get<Button>("DeleteProfile").Click += delegate
            {
                saver.Stop();
                pending = false;
                profiles.Delete(profiles.Active);
                DropCap();
                Sync();
                changed();
            };
        }

        void AddScope(string exe, string name)
        {
            ComboBox box = Get<ComboBox>("ScopeBox");
            ComboBoxItem item = new ComboBoxItem();
            item.Tag = exe;
            item.Content = name.Length > 28 ? name.Substring(0, 27) + "…" : name;
            if (exe != "") item.ToolTip = name + " (" + exe + ".exe)";
            box.Items.Add(item);
            if (string.Equals(exe, profiles.Active, StringComparison.OrdinalIgnoreCase)) box.SelectedItem = item;
        }

        void UpdateScope()
        {
            bool has = profiles.Active != "" && profiles.Has(profiles.Active);
            Get<TextBlock>("ScopeText").Text = profiles.Active == "" ? "Vale para todo jogo sem perfil próprio."
                : has ? "Este jogo tem um perfil próprio." : "Mude algo abaixo para criar um perfil só deste jogo.";
            Get<UIElement>("DeleteProfile").Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        }

        void BuildColors()
        {
            Style style = (Style)root.FindResource("Swatch");
            for (int i = 0; i <= HudView.Accents.Length; i++)
            {
                RadioButton r = new RadioButton();
                r.Style = style;
                r.Tag = i.ToString();
                if (i == 0)
                {
                    LinearGradientBrush g = new LinearGradientBrush();
                    g.GradientStops.Add(new GradientStop(Color.FromRgb(0xCF, 0xE4, 0xFF), 0.1));
                    g.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0xC8, 0x5A), 0.5));
                    g.GradientStops.Add(new GradientStop(Color.FromRgb(0xFF, 0x4D, 0x38), 0.9));
                    r.Background = g;
                }
                else r.Background = new SolidColorBrush(HudView.Accents[i - 1]);
                string name = i == 0 ? "Segue a temperatura da GPU" : HudView.AccentNames[i - 1];
                r.ToolTip = name;
                System.Windows.Automation.AutomationProperties.SetName(r, name);
                Get<Panel>("Colors").Children.Add(r);
            }
        }

        // Testadas no overlay: todas têm vírgula, % e ° legíveis em tamanho pequeno.
        // Qualquer outra instalada pode ser usada escrevendo "fonte=Nome" no NovaPulse.ini.
        static readonly string[] FontNames = { "Klavika", "NVIDIA Sans", "Segoe UI Variable Display", "FoundryMonoline ☞", "Bahnschrift" };
        static readonly string[] FontLabels = { "Klavika", "NVIDIA Sans", "Segoe", "Foundry", "Bahnschrift" };

        void BuildFonts()
        {
            List<string> installed = new List<string>();
            foreach (FontFamily f in Fonts.SystemFontFamilies) installed.Add(f.Source);
            for (int i = 0; i < FontNames.Length; i++)
            {
                if (!installed.Contains(FontNames[i])) continue;
                RadioButton r = new RadioButton();
                r.Style = (Style)root.FindResource("Seg");
                r.Tag = i.ToString();
                r.Content = FontLabels[i];
                r.FontFamily = new FontFamily(FontNames[i]);
                Get<Panel>("FontBox").Children.Add(r);
            }
        }

        // Paisagem simples em camadas, para julgar a leitura sobre fundos diferentes.
        static Brush Landscape(int n)
        {
            string[][] c = {
                new string[] { "#9DB7B0", "#6E8F7C", "#48694F", "#2C4631" },
                new string[] { "#E3ECF4", "#F6F9FC", "#D3DFEA", "#FFFFFF" },
                new string[] { "#141B30", "#0F1526", "#0A0F1C", "#060912" } };
            string[] ridges = {
                "M0,120 L60,70 110,105 180,40 250,110 320,62 380,100 432,75 432,270 0,270Z",
                "M0,180 L50,130 120,175 200,115 270,170 340,128 432,185 432,270 0,270Z",
                "M0,235 L70,190 150,225 230,180 310,228 390,195 432,215 432,270 0,270Z" };
            DrawingGroup d = new DrawingGroup();
            using (DrawingContext x = d.Open())
            {
                x.DrawRectangle(Hex(c[n][0]), null, new Rect(0, 0, 432, 270));
                for (int i = 0; i < 3; i++) x.DrawGeometry(Hex(c[n][i + 1]), null, Geometry.Parse(ridges[i]));
            }
            DrawingBrush b = new DrawingBrush(d);
            b.Stretch = Stretch.Fill;
            b.Freeze();
            return b;
        }

        static Brush Hex(string s) { return new SolidColorBrush((Color)ColorConverter.ConvertFromString(s)); }

        void Select(string panel, int tag)
        {
            foreach (RadioButton r in Get<Panel>(panel).Children)
                if ((string)r.Tag == tag.ToString()) r.IsChecked = true;
                else if (tag < 0) r.IsChecked = false;
        }

        void Radios(string panel, Action<int> set)
        {
            foreach (RadioButton r in Get<Panel>(panel).Children)
            {
                int n = int.Parse((string)r.Tag);
                r.Checked += delegate { if (!loading) { set(n); Changed(); } };
            }
        }

        void Slide(string name, Action<double> set)
        {
            Get<Slider>(name).ValueChanged += delegate(object o, RoutedPropertyChangedEventArgs<double> e)
            {
                if (!loading) { set(e.NewValue); Changed(); }
            };
        }

        void Check(string name, Action<bool> set)
        {
            CheckBox c = Get<CheckBox>(name);
            RoutedEventHandler h = delegate { if (!loading) { set(c.IsChecked == true); Changed(); } };
            c.Checked += h;
            c.Unchecked += h;
        }

        public void ShowDriver(bool missing) { Get<UIElement>("DriverRow").Visibility = missing ? Visibility.Visible : Visibility.Collapsed; }

        public static string License()
        {
            using (System.IO.Stream s = typeof(MenuWindow).Assembly.GetManifestResourceStream("PawnIO.Modules.txt"))
            {
                if (s == null) return null;
                using (System.IO.StreamReader r = new System.IO.StreamReader(s)) return r.ReadToEnd();
            }
        }

        void ShowLicense()
        {
            Window w = new Window();
            w.Title = "Licença do módulo do PawnIO";
            w.Owner = this;
            w.Width = 720; w.Height = 560;
            w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            w.Background = new SolidColorBrush(Theme.Solid);
            TextBox t = new TextBox();
            t.Text = License();
            t.IsReadOnly = true;
            t.TextWrapping = TextWrapping.Wrap;
            t.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            t.BorderThickness = new Thickness(0);
            t.Padding = new Thickness(16);
            t.Background = Brushes.Transparent;
            t.Foreground = (Brush)Application.Current.FindResource("TextMain");
            w.Content = t;
            w.SourceInitialized += delegate { Theme.Frame(w); };
            w.ShowDialog();
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Theme.Frame(this);
            animation.Start();
        }

        protected override void OnClosed(EventArgs e)
        {
            animation.Stop();
            EndKey();
            EndEdit(true);
            saver.Stop();
            if (pending) SaveNow();
            SaveCap();
            base.OnClosed(e);
        }
    }
}
