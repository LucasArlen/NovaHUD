using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace NovaHud
{
    // Resumo de uma sessão e comparação com outra do mesmo jogo.
    public class SessionWindow : Window
    {
        class Metric
        {
            public string Name, Unit, Format;
            public Func<Session, double> Get;
            public int Better;      // 1 = maior é melhor, -1 = menor é melhor, 0 = neutro
            public bool Percent;
        }

        static readonly Metric[] Metrics = {
            M("FPS médio", "", "0", 1, true, delegate(Session s) { return s.AvgFps; }),
            M("FPS nos piores momentos", "", "0", 1, true, delegate(Session s) { return s.Low1; }),
            M("Travadas por minuto", "", "0.0", -1, false, delegate(Session s) { return s.StuttersPerMinute; }),
            M("Pior travada", " ms", "0", -1, false, delegate(Session s) { return s.WorstMs; }),
            M("Temperatura máxima da GPU", "°", "0", -1, false, delegate(Session s) { return s.MaxTemp; }),
            M("Uso médio da GPU", "%", "0", 0, false, delegate(Session s) { return s.AvgGpu; }),
            M("VRAM máxima", " GB", "0.0", 0, false, delegate(Session s) { return s.MaxVram; }),
            M("Uso médio da CPU", "%", "0", 0, false, delegate(Session s) { return s.AvgCpu; }),
            M("RAM máxima", " GB", "0.0", 0, false, delegate(Session s) { return s.MaxRam; }) };

        static Brush Good, Bad;

        readonly SessionStore store;
        readonly FrameworkElement root;
        readonly Timeline time = new Timeline();
        Session current, other;
        bool loading;

        static Metric M(string name, string unit, string format, int better, bool percent, Func<Session, double> get)
        {
            Metric m = new Metric();
            m.Name = name; m.Unit = unit; m.Format = format; m.Better = better; m.Percent = percent; m.Get = get;
            return m;
        }

        public SessionWindow(SessionStore store, Settings config)
        {
            this.store = store;
            Theme.Apply(Application.Current);
            Title = "Sessões do Nova Pulse";
            Icon = Theme.WindowIcon;
            Width = 980;
            Height = Math.Min(980, SystemParameters.WorkArea.Height - 20);
            MinWidth = 820;
            MinHeight = 480;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            root = Theme.LoadLayout("Session.xaml");
            Good = (Brush)root.FindResource("Good");
            Bad = (Brush)root.FindResource("Bad");
            Content = root;

            time.Fill = (Brush)root.FindResource("Accent");
            time.Base = (Brush)root.FindResource("ControlLine");
            time.Text = (Brush)root.FindResource("Muted");
            Get<Border>("Time").Child = time;
            Get<Button>("More").Click += delegate
            {
                bool open = Get<UIElement>("Table").Visibility != Visibility.Visible;
                Get<UIElement>("Table").Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                Get<Button>("More").Content = open ? "Menos números" : "Mais números";
            };

            Get<TextBox>("Note").TextChanged += delegate
            {
                if (!loading && current != null) current.Note = Get<TextBox>("Note").Text.Trim();
            };
            Get<TextBox>("Note").LostFocus += delegate { store.Save(); BuildList(); };
            Get<Button>("Delete").Click += delegate
            {
                if (MessageBox.Show(this, "Apagar esta partida de " + current.Name + "? Não dá para desfazer.", "Nova Pulse",
                    MessageBoxButton.YesNo, MessageBoxImage.Question) == MessageBoxResult.Yes) Remove();
            };
            Show(store.Items.Count > 0 ? store.Items[0] : null);
        }

        public T Get<T>(string name) where T : class { return (T)root.FindName(name); }

        public void Remove()
        {
            store.Items.Remove(current);
            store.Save();
            Show(store.Items.Count > 0 ? store.Items[0] : null);
        }

        public void Show(Session s)
        {
            current = s;
            other = null;
            Get<UIElement>("Empty").Visibility = s == null ? Visibility.Visible : Visibility.Collapsed;
            Get<UIElement>("Body").Visibility = s == null ? Visibility.Collapsed : Visibility.Visible;
            BuildList();
            if (s == null) return;

            loading = true;
            Get<TextBox>("Note").Text = s.Note;
            loading = false;
            Get<TextBlock>("Game").Text = s.Name;
            Get<TextBlock>("Verdict").Text = Verdict(s);
            Get<TextBlock>("When").Text = s.Start.ToString("d MMM, HH:mm", CultureInfo.CurrentCulture) + "  ·  " + Duration(s.Seconds) + " de jogo" +
                (s.Seconds < 180 && s.Stutters > 0 ? "  ·  Partida curta: menus e carregamentos pesam mais nos números" : "");
            Get<TextBlock>("Fps").Text = Math.Round(s.AvgFps).ToString();
            Get<TextBlock>("FpsT").Text = "FPS em média";
            Get<TextBlock>("Low").Text = Math.Round(s.Low1).ToString();
            Get<TextBlock>("LowT").Text = "nos piores momentos (1% low)";
            Get<TextBlock>("Stops").Text = s.Stutters.ToString();
            Get<TextBlock>("StopsT").Text = (s.Stutters == 1 ? "travada" : "travadas") + (s.Stutters > 1 ? ", uma a cada " + Duration(s.Seconds / s.Stutters) : "");
            Get<UIElement>("TimeRow").Visibility = s.Stutters > 0 && s.Slices.Length > 1 ? Visibility.Visible : Visibility.Collapsed;
            Get<TextBlock>("TimeNote").Text = "Cada risco é um momento em que o jogo travou. Quanto mais alto, mais tempo parado.";
            time.Set(s, Duration(s.Seconds));

            BuildWhy();
            BuildOthers();
            BuildTable();
        }

        // Em uma frase, o que interessa saber antes de qualquer número.
        public static string Verdict(Session s)
        {
            bool low = s.AvgFps < 45;
            if (s.Stutters == 0) return low ? "Sem travadas, mas com FPS baixo." : "Rodou liso do começo ao fim.";
            double rate = s.StuttersPerMinute;
            if (rate < 0.5) return low ? "FPS baixo, com poucas travadas." : "Rodou bem, com poucas travadas.";
            if (rate < 3) return low ? "FPS baixo, com algumas travadas." : "Rodou bem, mas com algumas travadas.";
            return low ? "FPS baixo e muitas travadas." : "Bom FPS, mas travou bastante.";
        }

        void BuildList()
        {
            Panel list = Get<Panel>("List");
            list.Children.Clear();
            foreach (Session item in store.Items)
            {
                Session s = item;
                StackPanel p = new StackPanel();
                p.Children.Add(Label(s.Name, null, 14, true));
                p.Children.Add(Label(Caption(s) + "  " + Math.Round(s.AvgFps) + " FPS", (Brush)root.FindResource("Muted"), 12, false));
                RadioButton r = new RadioButton();
                r.Style = (Style)root.FindResource("Row");
                r.GroupName = "sessoes";
                r.Content = p;
                r.IsChecked = s == current;
                r.Click += delegate { Show(s); };
                list.Children.Add(r);
            }
        }

        void BuildWhy()
        {
            Grid g = Get<Grid>("Why");
            g.Children.Clear();
            g.RowDefinitions.Clear();
            g.ColumnDefinitions.Clear();
            foreach (GridLength w in new GridLength[] { new GridLength(230), new GridLength(1, GridUnitType.Star), new GridLength(50) })
            {
                ColumnDefinition c = new ColumnDefinition();
                c.Width = w;
                g.ColumnDefinitions.Add(c);
            }
            List<int> order = new List<int>();
            int total = 0;
            for (int i = 0; i < current.Causes.Length; i++)
                if (current.Causes[i] > 0) { order.Add(i); total += current.Causes[i]; }
            // Sessões antigas não têm causas gravadas.
            Get<UIElement>("WhyRow").Visibility = total > 0 ? Visibility.Visible : Visibility.Collapsed;
            if (total == 0) return;
            order.Sort(delegate(int a, int b) { return current.Causes[b].CompareTo(current.Causes[a]); });

            for (int row = 0; row < order.Count && row < 3; row++)
            {
                RowDefinition r = new RowDefinition();
                r.Height = new GridLength(26);
                g.RowDefinitions.Add(r);
                int n = current.Causes[order[row]];
                Cell(g, row, 0, Cause.All[order[row]].Name, null, row == 0);
                Cell(g, row, 2, n.ToString(), null, row == 0);

                // Barra proporcional ao total de travadas.
                Grid bar = new Grid();
                foreach (double part in new double[] { n, total - n })
                {
                    ColumnDefinition c = new ColumnDefinition();
                    c.Width = new GridLength(part, GridUnitType.Star);
                    bar.ColumnDefinitions.Add(c);
                }
                Border fill = new Border();
                fill.Height = 8;
                fill.CornerRadius = new CornerRadius(4);
                fill.Background = (Brush)root.FindResource(row == 0 ? "Accent" : "ControlLine");
                bar.Children.Add(fill);
                Grid.SetRow(bar, row);
                Grid.SetColumn(bar, 1);
                g.Children.Add(bar);
            }
            Get<TextBlock>("Tip").Text = Cause.All[order[0]].Tip;
        }

        void BuildOthers()
        {
            Panel box = Get<Panel>("Others");
            box.Children.Clear();
            // Sugere a sessão anterior; se esta for a mais antiga, a seguinte.
            List<Session> same = store.Items.FindAll(delegate(Session s) { return s != current && s.Exe == current.Exe; });
            other = same.Find(delegate(Session s) { return s.Start < current.Start; });
            if (other == null && same.Count > 0) other = same[same.Count - 1];
            for (int i = 0; i < same.Count && i < 8; i++)
            {
                Session s = same[i];
                RadioButton r = new RadioButton();
                r.Style = (Style)root.FindResource("Seg");
                r.GroupName = "comparar";
                r.Content = Caption(s);
                r.IsChecked = s == other;
                r.Checked += delegate { other = s; BuildTable(); };
                box.Children.Add(r);
            }
            Get<UIElement>("CompareRow").Visibility = same.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            Get<UIElement>("Alone").Visibility = same.Count > 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        void BuildTable()
        {
            Fill(Get<Grid>("Short"), 0, other == null ? 0 : 3);
            Fill(Get<Grid>("Table"), other == null ? 0 : 3, Metrics.Length);
        }

        void Fill(Grid g, int from, int to)
        {
            g.Children.Clear();
            g.RowDefinitions.Clear();
            g.ColumnDefinitions.Clear();
            foreach (double w in new double[] { 1.6, 1, 1, 1 })
            {
                ColumnDefinition c = new ColumnDefinition();
                c.Width = new GridLength(w, GridUnitType.Star);
                g.ColumnDefinitions.Add(c);
            }
            Brush muted = (Brush)root.FindResource("Muted");
            int row = 0;
            if (other != null && from == 0)
            {
                Line(g, row);
                Cell(g, row, 1, "Esta", muted, false);
                Cell(g, row, 2, Caption(other), muted, false);
                Cell(g, row, 3, "Diferença", muted, false);
                row++;
            }
            for (int i = from; i < to; i++)
            {
                Metric m = Metrics[i];
                Line(g, row);
                Cell(g, row, 0, m.Name, null, false);
                Cell(g, row, 1, Value(m, current), null, true);
                if (other != null)
                {
                    Cell(g, row, 2, Value(m, other), muted, false);
                    Brush color;
                    string diff = Difference(m, current, other, out color);
                    Cell(g, row, 3, diff, color ?? muted, color != null);
                }
                row++;
            }
        }

        // Diferenças pequenas entre duas partidas são ruído, por isso viram "igual".
        static string Difference(Metric m, Session a, Session b, out Brush color)
        {
            double x = m.Get(a), y = m.Get(b), d = x - y;
            color = null;
            string text;
            if (m.Percent)
            {
                if (y <= 0) return "";
                double p = 100 * d / y;
                if (Math.Abs(p) < 3) return "igual";
                text = Signed(p, "0") + "%";
            }
            else
            {
                double noise = m.Format == "0" ? (m.Unit == " ms" ? 5 : 2) : 0.3;
                if (Math.Abs(d) < noise) return "igual";
                text = Signed(d, m.Format) + m.Unit;
            }
            if (m.Better != 0) color = (d > 0) == (m.Better > 0) ? Good : Bad;
            return text;
        }

        static string Signed(double v, string format)
        {
            return (v > 0 ? "+" : "−") + Math.Abs(v).ToString(format, CultureInfo.CurrentCulture);
        }

        static string Value(Metric m, Session s)
        {
            double v = m.Get(s);
            if (v == 0 && (m.Name.StartsWith("Temperatura") || m.Name.StartsWith("VRAM"))) return "—"; // a placa não informa
            return v.ToString(m.Format, CultureInfo.CurrentCulture) + m.Unit;
        }

        static string Caption(Session s)
        {
            return s.Note.Length > 0 ? s.Note : s.Start.ToString("dd/MM HH:mm", CultureInfo.CurrentCulture);
        }

        static string Duration(double seconds)
        {
            TimeSpan t = TimeSpan.FromSeconds(seconds);
            if (t.TotalHours >= 1) return (int)t.TotalHours + " h " + t.Minutes + " min";
            return t.TotalMinutes >= 1 ? (int)t.TotalMinutes + " min" : (int)t.TotalSeconds + " s";
        }

        static TextBlock Label(string s, Brush b, double size, bool bold)
        {
            TextBlock t = new TextBlock();
            t.Text = s;
            t.FontSize = size;
            t.TextTrimming = TextTrimming.CharacterEllipsis;
            if (b != null) t.Foreground = b;
            if (bold) t.FontWeight = FontWeights.SemiBold;
            return t;
        }

        void Line(Grid g, int row)
        {
            RowDefinition r = new RowDefinition();
            r.Height = new GridLength(31);
            g.RowDefinitions.Add(r);
            if (row == 0) return;
            Border b = new Border();
            b.BorderBrush = (Brush)root.FindResource("Line");
            b.BorderThickness = new Thickness(0, 1, 0, 0);
            Grid.SetRow(b, row);
            Grid.SetColumnSpan(b, 4);
            g.Children.Add(b);
        }

        static void Cell(Grid g, int row, int col, string text, Brush b, bool bold)
        {
            TextBlock t = Label(text, b, 14, bold);
            t.VerticalAlignment = VerticalAlignment.Center;
            t.Margin = new Thickness(col == 0 ? 0 : 12, 0, 0, 0);
            if (col > 0) t.TextAlignment = TextAlignment.Right;
            Grid.SetRow(t, row);
            Grid.SetColumn(t, col);
            g.Children.Add(t);
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Theme.Frame(this);
        }

        protected override void OnClosed(EventArgs e)
        {
            store.Save();
            base.OnClosed(e);
        }
    }

    // A partida da esquerda para a direita: a linha é o jogo correndo, e cada risco é uma travada.
    class Timeline : FrameworkElement
    {
        public Brush Fill, Base, Text;
        Session s;
        string end = "";

        public void Set(Session session, string length) { s = session; end = length; InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            if (s == null || s.Slices.Length < 2 || ActualWidth < 50) return;
            double w = ActualWidth, floor = ActualHeight - 22, top = 20, normal = s.AvgFps > 0 ? 1000 / s.AvgFps : 16;
            Pen line = new Pen(Base, 2);
            dc.DrawLine(line, new Point(0, floor), new Point(w, floor));
            Pen pen = new Pen(Fill, 3);
            pen.StartLineCap = pen.EndLineCap = PenLineCap.Round;
            int worst = 0;
            for (int i = 1; i < s.Slices.Length; i++) if (s.Slices[i] > s.Slices[worst]) worst = i;
            double max = Math.Max(100, s.Slices[worst]);
            for (int i = 0; i < s.Slices.Length; i++)
            {
                double ms = s.Slices[i];
                if (ms - normal <= 8 || ms < normal * 2) continue; // o mesmo critério que conta as travadas
                double x = At(i, w), h = (floor - top) * Math.Sqrt(ms / max);
                dc.DrawLine(pen, new Point(x, floor - 3), new Point(x, floor - h));
            }
            double y = floor + 5;
            dc.DrawText(Say("Início"), new Point(0, y));
            FormattedText e = Say(end);
            dc.DrawText(e, new Point(w - e.Width, y));
            double top1 = s.Slices[worst];
            FormattedText t = Say(top1 >= 1000 ? (top1 / 1000).ToString("0.0", CultureInfo.CurrentCulture) + " s parado" : Math.Round(top1) + " ms parado");
            dc.DrawText(t, new Point(Math.Max(0, Math.Min(w - t.Width, At(worst, w) - t.Width / 2)), 0));
        }

        double At(int i, double w) { return 2 + (w - 4) * (i + 0.5) / s.Slices.Length; }

        FormattedText Say(string text)
        {
            return new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Text, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }
    }
}
