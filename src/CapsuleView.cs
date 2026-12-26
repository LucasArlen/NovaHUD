using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace NovaHud
{
    // Cápsula: ilha central com o FPS e uma asa de cada lado. O frametime nasce na ilha
    // e corre para as pontas, então uma travada vira uma onda se afastando do FPS.
    public partial class HudView
    {
        const double WingH = 58, IslandW = 140, IslandH = 72, CapW = 44, CellGap = 22, TrayH = 26, TrayGap = 5;
        static readonly Color Nvidia = Color.FromRgb(0x76, 0xB9, 0x00);
        static readonly Color Amd = Color.FromRgb(0xF2, 0x4A, 0x2A);

        public GameInfo Game; // nulo sem jogo em foco
        public string Limit = ""; // o que segura o FPS

        class Cell
        {
            public string Value, Label, Part, Widest; // Widest reserva espaço para a caixa não tremer
            public bool Hot;
            public double Width;
        }

        bool IsNvidia { get { return Config.Look == 3; } }
        bool IsAmd { get { return Config.Look == 4; } }

        Cell NewCell(string part, string value, string label, string widest)
        {
            Cell c = new Cell();
            c.Part = part; c.Value = value; c.Label = label; c.Widest = widest;
            c.Hot = Blamed(part);
            c.Width = Math.Max(Math.Max(Text(c.Value, Bold, 17, White).Width, Text(widest, Bold, 17, White).Width),
                Math.Max(Text(c.Label, Regular, 11.5, White).Width, Text("000 W", Regular, 11.5, White).Width));
            c.Width = Math.Ceiling(c.Width / 8) * 8;
            return c;
        }

        static string One(double v) { return v.ToString("0.0", CultureInfo.CurrentCulture); }

        // Da ilha para fora: o mais importante fica perto do FPS.
        void Wings(List<Cell> left, List<Cell> right)
        {
            SensorData s = Sensors;
            if (s == null) return;
            List<Cell> gpu = left, cpu = right;
            if (ShowGpu)
            {
                Cell load = NewCell("GPU", N(s.GpuLoad) + "%", "GPU", "100%");
                gpu.Add(load);
                if (s.GpuTemp > 0)
                {
                    Cell temp = NewCell("", N(s.GpuTemp) + "°", s.GpuWatts > 0 ? N(s.GpuWatts) + " W" : "GPU", "100°");
                    temp.Hot = GpuHot;
                    gpu.Add(temp);
                }
            }
            if (ShowVram) gpu.Add(NewCell("VRAM", One(s.VramUsed), "VRAM " + N(s.VramTotal) + " GB", "00,0"));
            // Os dois lados seguem a mesma ordem: uso, temperatura, memória e clock.
            if (ShowGpu && s.GpuMhz > 0) gpu.Add(Clock(N(s.GpuMhz), "0000", "MHz", s.GpuName));
            if (Config.Cpu)
            {
                cpu.Add(NewCell("CPU", N(s.CpuLoad) + "%", "CPU", "100%"));
                if (s.CpuTemp > 0)
                {
                    Cell temp = NewCell("", N(s.CpuTemp) + "°", s.CpuWatts > 0 ? N(s.CpuWatts) + " W" : "CPU", "100°");
                    temp.Hot = CpuHot;
                    cpu.Add(temp);
                }
            }
            if (Config.Ram) cpu.Add(NewCell("RAM", One(s.RamUsed), "RAM " + N(s.RamTotal) + " GB", "00,0"));
            if (Config.Cpu && s.CpuGhz > 0) cpu.Add(Clock(s.CpuGhz.ToString("0.00", CultureInfo.CurrentCulture), "0,00", "GHz", s.CpuName));
        }

        // O modelo da peça fica embaixo do clock.
        Cell Clock(string value, string widest, string unit, string model)
        {
            return model != "" ? NewCell("", value + " " + unit, model, widest + " " + unit) : NewCell("", value, unit, widest);
        }

        static double Sum(List<Cell> cells)
        {
            double w = 0;
            foreach (Cell c in cells) w += c.Width + CellGap;
            return w;
        }

        public bool hasLatency; // o jogo em foco já informou a latência

        // Linha do modo Completo. Só entra o que tem leitura.
        List<Cell> Details()
        {
            List<Cell> d = new List<Cell>();
            if (!Config.Full || Frames == null || Sensors == null) return d;
            SensorData s = Sensors;
            // Um valor que falta por um instante vira "--", para o overlay não mudar de tamanho no meio do jogo.
            Detail(d, "Gargalo", Limit != "" ? Limit : "--", "limite FPS");
            if (Frames.Latency > 0) hasLatency = true;
            if (hasLatency) Detail(d, "Latência", Frames.Latency > 0 ? N(Frames.Latency) + " ms" : "--", "000 ms");
            Detail(d, "0,1% low", Frames.Low01 > 0 ? N(Frames.Low01) : "--", "000");
            if (Config.Cpu && s.CoreLoad > 0) Detail(d, "Núcleo máx.", N(s.CoreLoad) + "%", "100%");
            if (ShowGpu)
            {
                if (s.GpuFan >= 0) Detail(d, "Ventoinha", N(s.GpuFan) + "%", "100%");
                else if (s.GpuFanRpm > 0) Detail(d, "Ventoinha", N(s.GpuFanRpm) + " RPM", "0000 RPM");
                if (s.GpuPower > 0) Detail(d, "Power limit", N(s.GpuPower) + "%", "100%");
            }
            if (ShowVram && s.GpuMemMhz > 0) Detail(d, ClockVram, N(s.GpuMemMhz) + " MHz", "00000 MHz");
            return d;
        }

        const string ClockVram = "Clock VRAM";

        void Detail(List<Cell> d, string label, string value, string widest)
        {
            Cell c = new Cell();
            c.Label = label; c.Value = value;
            c.Width = Text(label, Regular, 11.5, White).Width + 5 +
                Math.Max(Text(value, Bold, 11.5, White).Width, Text(widest, Bold, 11.5, White).Width);
            d.Add(c);
        }

        const double DetailGap = 16;

        static double DetailsWidth(List<Cell> d)
        {
            double w = 28 - DetailGap;
            foreach (Cell c in d) w += c.Width + DetailGap;
            return w;
        }

        void DrawDetails(DrawingContext dc, List<Cell> d, Point o, Color accent)
        {
            double w = DetailsWidth(d), x = o.X - w / 2;
            TrayBox(dc, x, w, o.Y, accent);
            x += 14;
            foreach (Cell c in d)
            {
                DrawDetail(dc, c, x, o.Y);
                x += c.Width + DetailGap;
            }
        }

        void DrawDetail(DrawingContext dc, Cell c, double x, double y)
        {
            FormattedText l = Text(c.Label, Regular, 11.5, Soft);
            Put(dc, l, new Point(x, y - 7));
            Put(dc, Text(c.Value, Bold, 11.5, White), new Point(x + l.Width + 5, y - 7));
        }

        void Chip(DrawingContext dc, string t, double x, double y, Color accent)
        {
            dc.DrawGeometry(new SolidColorBrush(accent), null, Shape(new Rect(x, y - 8.5, ChipWidth(t), 17), 8.5));
            FormattedText label = Text(t, Bold, 11.5, Ink);
            dc.DrawText(label, new Point(x + 8, y - 7 + label.Baseline * baseShift));
        }

        bool HasTray { get { return Config.Tech && Game != null && (Game.Api != "" || Game.Techs.Count > 0 || Game.Resolution != ""); } }

        Size CapsuleSize()
        {
            List<Cell> l = new List<Cell>(), r = new List<Cell>();
            Wings(l, r);
            double wing = Math.Max(Sum(l), Sum(r));
            double w = IslandW + (wing > 0 ? 2 * (wing + CapW) : 0);
            if (HasTray) w = Math.Max(w, TrayWidth());
            List<Cell> details = Details();
            if (details.Count > 0) w = Math.Max(w, DetailsWidth(details));
            int trays = (HasTray ? 1 : 0) + (details.Count > 0 ? 1 : 0);
            return new Size(w + 6, IslandH + 6 + trays * (TrayH + TrayGap));
        }

        void RenderCapsule(DrawingContext dc)
        {
            List<Cell> left = new List<Cell>(), right = new List<Cell>();
            Wings(left, right);
            double wing = Math.Max(Sum(left), Sum(right));
            bool bottom = Config.Corner == 2 || Config.Corner == 3 || Config.Corner == 5;
            // As bandejas ficam do lado de dentro da tela.
            List<Cell> details = Details();
            int trays = (HasTray ? 1 : 0) + (details.Count > 0 ? 1 : 0);
            Point o = new Point(ActualWidth / 2, 3 + IslandH / 2 + (bottom ? trays * (TrayH + TrayGap) : 0));
            Color accent = CoronaColor();
            double alert = Alert(), lit = Math.Max(alert, Config.Glow);

            if (Config.Background > 0)
            {
                Geometry body = CapsuleBody(o, wing);
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(40 + 90 * lit), 0, 0, 0)), 4), body);
                byte a = (byte)(255 * (0.2 + 0.7 * Config.Background));
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(a, 9, 10, 15)),
                    new Pen(new SolidColorBrush(Fade(Mix(accent, Flare, alert), 0.22 + 0.7 * lit)), 1 + 0.6 * lit), body);
            }
            if (wing > 0)
            {
                if (Config.Graph) Ripple(dc, o, wing, accent, lit);
                Caps(dc, o, wing);
            }

            Geometry island = Shape(new Rect(o.X - IslandW / 2 + 5, o.Y - IslandH / 2 + 5, IslandW - 10, IslandH - 10), 22);
            byte fill = (byte)(Config.Background > 0 ? 60 + 130 * Config.Background : 0);
            dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(fill, 7, 8, 12)),
                new Pen(new SolidColorBrush(Fade(accent, Frames == null ? 0.25 : 0.5 + 0.45 * lit)), 1.3), island);
            Island(dc, o);

            Spread(dc, left, o, wing, -1);
            Spread(dc, right, o, wing, 1);
            double first = IslandH / 2 + TrayGap + TrayH / 2, side = bottom ? -1 : 1;
            if (HasTray) Tray(dc, new Point(o.X, o.Y + side * first), accent);
            if (details.Count > 0) DrawDetails(dc, details, new Point(o.X, o.Y + side * (first + (HasTray ? TrayH + TrayGap : 0))), accent);
        }

        void Island(DrawingContext dc, Point o)
        {
            if (Frames == null)
            {
                Middle(dc, "--", 32, Dim, o.X, o.Y - 27);
                Middle(dc, Status.Replace(" em foco", ""), 11.5, Dim, o.X, o.Y + 11);
                return;
            }
            Middle(dc, N(Frames.Fps), 36, White, o.X, o.Y - 30);
            bool here = Config.Why && Cause != null && Cause.Short != "";
            FormattedText t = here ? Text(Cause.Short, Bold, 11.5, Hot)
                : Text(Pace() + "   " + LowText(), Regular, 11.5, Soft);
            if (t.Width > IslandW - 28) t.SetFontSize(11.5 * fontScale * (IslandW - 28) / t.Width);
            Put(dc, t, new Point(o.X - t.Width / 2, o.Y + 12));
        }

        void Spread(DrawingContext dc, List<Cell> cells, Point o, double wing, int dir)
        {
            if (cells.Count == 0) return;
            // As asas têm a mesma largura; a sobra da menor vira respiro entre as células.
            double extra = (wing - Sum(cells)) / cells.Count;
            double x = o.X + dir * IslandW / 2;
            foreach (Cell c in cells)
            {
                double slot = c.Width + CellGap + extra;
                double cx = x + dir * slot / 2;
                FormattedText v = Text(c.Value, Bold, 17, c.Hot ? Hot : White), l = Text(c.Label, Regular, 11.5, Soft);
                Put(dc, v, new Point(cx - v.Width / 2, o.Y - 20));
                Put(dc, l, new Point(cx - l.Width / 2, o.Y + 1));
                x += dir * slot;
            }
        }

        // Usado também nos selos. NVIDIA: cantos cortados. AMD: pontas em seta. Demais: pílula.
        Geometry Shape(Rect r, double cut)
        {
            if (!IsNvidia && !IsAmd) return new RectangleGeometry(r, Math.Min(cut, r.Height / 2), Math.Min(cut, r.Height / 2));
            Point[] p;
            if (IsNvidia)
            {
                double c = Math.Min(cut * 0.75, r.Height / 2);
                p = new Point[] { new Point(r.Left + c, r.Top), r.TopRight, new Point(r.Right, r.Bottom - c),
                    new Point(r.Right - c, r.Bottom), r.BottomLeft, new Point(r.Left, r.Top + c) };
            }
            else
            {
                double c = Math.Min(cut * 0.7, r.Height / 2), y = r.Top + r.Height / 2;
                p = new Point[] { new Point(r.Left + c, r.Top), new Point(r.Right - c, r.Top), new Point(r.Right, y),
                    new Point(r.Right - c, r.Bottom), new Point(r.Left + c, r.Bottom), new Point(r.Left, y) };
            }
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext x = g.Open())
            {
                x.BeginFigure(p[0], true, true);
                for (int i = 1; i < p.Length; i++) x.LineTo(p[i], true, true);
            }
            g.Freeze();
            return g;
        }

        Geometry CapsuleBody(Point o, double wing)
        {
            string key = "capsula/" + Config.Look + "/" + o + "/" + wing;
            if (key == cachedKey) return cachedBody;
            Geometry g = Shape(new Rect(o.X - IslandW / 2, o.Y - IslandH / 2, IslandW, IslandH), 27);
            if (wing > 0)
            {
                double half = IslandW / 2 + wing + CapW;
                g = Geometry.Combine(Shape(new Rect(o.X - half, o.Y - WingH / 2, half * 2, WingH), 29), g, GeometryCombineMode.Union, null);
            }
            g.Freeze();
            cachedKey = key;
            cachedBody = g;
            return g;
        }

        void Ripple(DrawingContext dc, Point o, double wing, Color accent, double lit)
        {
            if (Frames == null || Frames.Recent == null || Frames.Recent.Length < 2) return;
            double[] v = Frames.Recent;
            double[] sorted = (double[])v.Clone();
            Array.Sort(sorted);
            double normal = Math.Max(0.01, sorted[sorted.Length / 2]);
            const int count = 90;
            double step = (wing - 4) / count, y = o.Y + WingH / 2 - 2;
            for (int i = 0; i < count && i < v.Length; i++)
            {
                double ratio = v[v.Length - 1 - i] / normal;
                bool slow = ratio > 1.6;
                double len = Math.Max(1.5, Math.Min(11, 4 + (ratio - 1) * 5 * Config.Flare));
                double strength = (slow ? 1 : 0.5 + 0.35 * lit) * (1 - 0.75 * i / count);
                Pen pen = new Pen(new SolidColorBrush(Fade(Mix(accent, Flare, (ratio - 1.4) / 0.8), strength)), slow ? 2.4 : 1.5);
                foreach (int dir in new int[] { -1, 1 })
                {
                    double x = o.X + dir * (IslandW / 2 + 4 + i * step);
                    dc.DrawLine(pen, new Point(x, y), new Point(x, y - len));
                }
            }
        }

        // Pontas: a fase da lua mostra o uso da GPU e da CPU.
        void Caps(DrawingContext dc, Point o, double wing)
        {
            if (Sensors == null) return;
            double x = IslandW / 2 + wing + CapW / 2 - 3;
            DrawMoon(dc, new Point(o.X - x, o.Y), Sensors.GpuLoad / 100);
            DrawMoon(dc, new Point(o.X + x, o.Y), Sensors.CpuLoad / 100);
        }

        string TrayFacts()
        {
            List<string> f = new List<string>();
            if (Game.Api != "") f.Add(Game.Api);
            if (Game.Resolution != "") f.Add(Game.Resolution);
            if (Game.Hz > 0) f.Add(Game.Hz + " Hz");
            return string.Join("   ", f.ToArray());
        }

        double ChipWidth(string t) { return Text(t, Bold, 11.5, White).Width + 16; }

        double TrayWidth()
        {
            double w = 28 + Text(TrayFacts(), Regular, 11.5, White).Width;
            foreach (string t in Game.Techs) w += ChipWidth(t) + 6;
            return w + (Game.Techs.Count > 0 ? 6 : 0);
        }

        void TrayBox(DrawingContext dc, double x, double w, double y, Color accent)
        {
            if (Config.Background > 0)
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb((byte)(255 * (0.2 + 0.7 * Config.Background)), 9, 10, 15)),
                    new Pen(new SolidColorBrush(Fade(accent, 0.18)), 1), Shape(new Rect(x, y - TrayH / 2, w, TrayH), 13));
        }

        void Tray(DrawingContext dc, Point o, Color accent)
        {
            double w = TrayWidth(), x = o.X - w / 2;
            TrayBox(dc, x, w, o.Y, accent);
            x += 14;
            FormattedText facts = Text(TrayFacts(), Regular, 11.5, Soft);
            Put(dc, facts, new Point(x, o.Y - 7));
            x += facts.Width + 12;
            foreach (string t in Game.Techs)
            {
                Chip(dc, t, x, o.Y, accent);
                x += ChipWidth(t) + 6;
            }
        }
    }
}
