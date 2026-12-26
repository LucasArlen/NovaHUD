using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace NovaHud
{
    // Caixas NVIDIA e AMD. Cada uma tem silhueta e montagem próprias: na NVIDIA as peças ficam
    // empilhadas, com cortes e barras inclinadas; na AMD ficam lado a lado, com setas.
    // Os métodos de conteúdo recebem dc nulo para só medir a altura.
    public partial class HudView
    {
        const double NvidiaW = 312, AmdW = 348, SlimW = 208, BoxPad = 18;

        double BoxW { get { return Config.Slim ? SlimW : IsNvidia ? NvidiaW : AmdW; } }

        class Stat { public string Value, Label; public bool Hot; }

        static Stat NewStat(string value, string label, bool hot)
        {
            Stat s = new Stat();
            s.Value = value; s.Label = label; s.Hot = hot;
            return s;
        }

        // Na coluna única há espaço para "usado/total"; nas colunas curtas o total vai na legenda.
        Stat Memory(string name, double used, double total)
        {
            return Config.Slim ? NewStat(Gb(used, total), name, Blamed(name)) : NewStat(One(used) + " GB", name + " " + N(total) + " GB", Blamed(name));
        }

        bool Blamed(string part) { return Config.Why && Cause != null && Cause.Short != "" && Cause.Moon == part; }

        static string Ghz(double v) { return v.ToString("0.00", CultureInfo.CurrentCulture) + " GHz"; }

        Size BoxSize()
        {
            return new Size(BoxW, IsNvidia ? NvidiaContent(null) : AmdContent(null));
        }

        void RenderBox(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight, alert = Alert(), lit = Math.Max(alert, Config.Glow);
            Color accent = IsNvidia ? Nvidia : Amd;
            if (Config.Background > 0)
            {
                Geometry body = IsNvidia
                    ? Polygon(17, 1, w - 1, 1, w - 1, h - 17, w - 17, h - 1, 1, h - 1, 1, 17)
                    : Polygon(1, 1, w - 1, 1, w - 1, h - 21, w - 21, h - 1, 21, h - 1, 1, h - 21);
                byte a = (byte)(255 * (0.2 + 0.7 * Config.Background));
                Color fill = IsNvidia ? Color.FromArgb(a, 8, 10, 9) : Color.FromArgb(a, 18, 10, 9);
                dc.DrawGeometry(new SolidColorBrush(fill),
                    new Pen(new SolidColorBrush(Fade(Mix(accent, Flare, alert), 0.22 + 0.7 * lit)), 1 + 0.8 * lit), body);
            }
            // Marca de cada caixa: faixa lateral verde ou topo vermelho com os lados em ponta.
            Brush mark = new SolidColorBrush(accent);
            if (IsNvidia) dc.DrawGeometry(mark, null, Polygon(1, 22, 5, 18, 5, 74, 1, 78));
            else dc.DrawGeometry(mark, null, Polygon(w / 2 - 74, 1, w / 2 + 74, 1, w / 2 + 68, 5, w / 2 - 68, 5));
            if (IsNvidia) NvidiaContent(dc);
            else AmdContent(dc);
        }

        double NvidiaContent(DrawingContext dc)
        {
            double w = BoxW, right = w - BoxPad, y = 10, side = Config.Slim ? 62 : 130;
            double end = Label(dc, Frames == null ? "--" : N(Frames.Fps), Bold, 44, White, BoxPad - 1, y - 6, -1, Config.Slim ? 77 : 140);
            Label(dc, "FPS", Regular, 12, Dim, end + 6, y + 25, -1, 40);
            bool blamed = Config.Why && Cause != null && Cause.Short != "";
            if (Frames == null) Label(dc, Status, Regular, 13, Dim, right, y + (Config.Slim ? 6 : 24), 1, Config.Slim ? 85 : 130);
            else
            {
                Label(dc, Pace(), Regular, 13, White, right, y + 3, 1, side);
                Label(dc, blamed ? Cause.Short : LowText(), Regular, 13, blamed ? Hot : Dim, right, y + 23, 1, side);
            }
            y += 52;
            if (Config.Graph)
            {
                if (dc != null) SlashGraph(dc, new Rect(BoxPad, y, w - 2 * BoxPad, 26));
                y += 36;
            }
            SensorData s = Sensors;
            if (s == null) return y + 8;

            if (ShowGpu || ShowVram)
            {
                List<Stat> l = new List<Stat>();
                if (ShowGpu)
                {
                    l.Add(NewStat(N(s.GpuLoad) + "%", "Uso", Blamed("GPU")));
                    if (s.GpuTemp > 0) l.Add(NewStat(N(s.GpuTemp) + "°", "Temp.", GpuHot));
                    if (s.GpuWatts > 0) l.Add(NewStat(N(s.GpuWatts) + " W", "Consumo", false));
                }
                if (ShowVram) l.Add(Memory("VRAM", s.VramUsed, s.VramTotal));
                y = NvidiaPart(dc, y, s.GpuName != "" ? s.GpuName : "GPU", ShowGpu && s.GpuMhz > 0 ? N(s.GpuMhz) + " MHz" : "", s.GpuLoad, l, true);
            }
            if (Config.Cpu || Config.Ram)
            {
                List<Stat> l = new List<Stat>();
                if (Config.Cpu)
                {
                    l.Add(NewStat(N(s.CpuLoad) + "%", "Uso", Blamed("CPU")));
                    if (s.CpuTemp > 0) l.Add(NewStat(N(s.CpuTemp) + "°", "Temp.", CpuHot));
                    if (s.CpuWatts > 0) l.Add(NewStat(N(s.CpuWatts) + " W", "Consumo", false));
                }
                if (Config.Ram) l.Add(Memory("RAM", s.RamUsed, s.RamTotal));
                y = NvidiaPart(dc, y, s.CpuName != "" ? s.CpuName : "CPU", Config.Cpu && s.CpuGhz > 0 ? Ghz(s.CpuGhz) : "", s.CpuLoad, l, false);
            }
            return BoxExtras(dc, BoxPad, y, w - 2 * BoxPad, Nvidia) + 8;
        }

        // Nome da peça numa etiqueta inclinada, clock à direita, barra de uso e os números em colunas.
        double NvidiaPart(DrawingContext dc, double y, string name, string clock, double load, List<Stat> stats, bool main)
        {
            double w = BoxW - 2 * BoxPad;
            bool slim = Config.Slim;
            if (slim && clock != "") stats.Insert(Math.Min(3, stats.Count), NewStat(clock, "Clock", false));
            double room = slim ? w - 20 : w - 90;
            if (dc != null)
            {
                double tag = Math.Min(room, Text(name, Bold, 12.5, White).Width) + 20;
                dc.DrawGeometry(main ? new SolidColorBrush(Nvidia) : new SolidColorBrush(Config.Background < 0.25 ? Color.FromArgb(215, 38, 42, 40) : Color.FromArgb(46, 255, 255, 255)), null,
                    Polygon(BoxPad + 5, y, BoxPad + tag, y, BoxPad + tag - 5, y + 19, BoxPad, y + 19));
                FormattedText t = Text(name, Bold, 12.5, main ? Ink : White);
                if (t.Width > room) t.SetFontSize(12.5 * fontScale * room / t.Width);
                dc.DrawText(t, new Point(BoxPad + 10, y + 2 + t.Baseline * baseShift));
                if (!slim) Label(dc, clock, Bold, 13, White, BoxW - BoxPad, y + 1, 1, 80);

                int parts = (int)(w / 9.2);
                double step = w / parts;
                for (int i = 0; i < parts; i++)
                {
                    double x = BoxPad + i * step;
                    dc.DrawGeometry(new SolidColorBrush(i < load / 100 * parts ? Nvidia : Color.FromArgb(38, 255, 255, 255)), null,
                        Polygon(x + 2.5, y + 25, x + step - 0.5, y + 25, x + step - 3, y + 30, x, y + 30));
                }
                for (int i = 0; i < stats.Count; i++)
                {
                    if (slim)
                    {
                        StatRow(dc, stats[i], BoxPad, y + 35 + i * SlimRow, w);
                        continue;
                    }
                    double x = BoxPad + i * w / 4;
                    Label(dc, stats[i].Value, Bold, 16, stats[i].Hot ? Hot : White, x, y + 35, -1, w / 4 - 4);
                    Label(dc, stats[i].Label, Regular, 11, stats[i].Hot ? Hot : Soft, x, y + 54, -1, w / 4 - 4);
                }
            }
            return slim ? y + 45 + stats.Count * SlimRow : y + 78;
        }

        const double SlimRow = 18;

        void StatRow(DrawingContext dc, Stat s, double x, double y, double w)
        {
            Label(dc, s.Label, Regular, 12, s.Hot ? Hot : Soft, x, y + 1, -1, w);
            Label(dc, s.Value, Bold, 13, s.Hot ? Hot : White, x + w, y, 1, w - 30);
        }

        double AmdContent(DrawingContext dc)
        {
            double w = BoxW, mid = w / 2, y = 10;
            bool slim = Config.Slim;
            Label(dc, Frames == null ? "--" : N(Frames.Fps), Bold, 44, White, mid, y - 5, 0, 100);
            bool blamed = Config.Why && Cause != null && Cause.Short != "";
            Label(dc, Frames == null ? Status : blamed ? Cause.Short : "FPS", Regular, 12, blamed && Frames != null ? Hot : Dim, mid, y + 42, 0, slim ? 170 : 190);
            if (Frames != null)
            {
                Label(dc, Pace(), Regular, 13, White, BoxPad, y + (slim ? 60 : 13), -1, slim ? 80 : 64);
                Label(dc, LowText(), Regular, 13, White, w - BoxPad, y + (slim ? 60 : 13), 1, slim ? 80 : 64);
            }
            SensorData s = Sensors;
            if (dc != null && s != null)
            {
                Chevrons(dc, mid - 57, y + 22, -1, 3, s.CpuLoad, 7);
                if (s.HasGpu) Chevrons(dc, mid + 57, y + 22, 1, 3, s.GpuLoad, 7);
            }
            y += slim ? 90 : 64;
            if (Config.Graph)
            {
                if (dc != null) AreaGraph(dc, new Rect(BoxPad, y, w - 2 * BoxPad, 28));
                y += 38;
            }
            if (s == null) return y + 8;

            bool cpu = Config.Cpu || Config.Ram, gpu = ShowGpu || ShowVram;
            double col = cpu && gpu && !slim ? (w - 2 * BoxPad - 26) / 2 : w - 2 * BoxPad, top = y;
            if (cpu)
            {
                List<Stat> l = new List<Stat>();
                if (Config.Cpu && s.CpuTemp > 0) l.Add(NewStat(N(s.CpuTemp) + "°", "Temp.", CpuHot));
                if (Config.Cpu && s.CpuWatts > 0) l.Add(NewStat(N(s.CpuWatts) + " W", "Consumo", false));
                if (Config.Cpu && s.CpuGhz > 0) l.Add(NewStat(Ghz(s.CpuGhz), "Clock", false));
                if (Config.Ram) l.Add(NewStat(Gb(s.RamUsed, s.RamTotal), "RAM", Blamed("RAM")));
                y = AmdPart(dc, BoxPad, top, col, s.CpuName != "" ? s.CpuName : "CPU", Config.Cpu, s.CpuLoad, Blamed("CPU"), l);
            }
            if (slim && cpu && gpu)
            {
                if (dc != null)
                    dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)), 1), new Point(BoxPad, y), new Point(w - BoxPad, y));
                top = y + 7;
            }
            if (gpu)
            {
                List<Stat> l = new List<Stat>();
                if (ShowGpu)
                {
                    if (s.GpuTemp > 0) l.Add(NewStat(N(s.GpuTemp) + "°", "Temp.", GpuHot));
                    if (s.GpuWatts > 0) l.Add(NewStat(N(s.GpuWatts) + " W", "Consumo", false));
                    if (s.GpuMhz > 0) l.Add(NewStat(N(s.GpuMhz) + " MHz", "Clock", false));
                }
                if (ShowVram) l.Add(NewStat(Gb(s.VramUsed, s.VramTotal), "VRAM", Blamed("VRAM")));
                y = Math.Max(y, AmdPart(dc, w - BoxPad - col, top, col, s.GpuName != "" ? s.GpuName : "GPU", ShowGpu, s.GpuLoad, Blamed("GPU"), l));
            }
            if (dc != null && cpu && gpu && !slim)
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(45, 255, 255, 255)), 1), new Point(mid, top + 2), new Point(mid, y - 8));
            return BoxExtras(dc, BoxPad, y, w - 2 * BoxPad, Amd) + 12;
        }

        double AmdPart(DrawingContext dc, double x, double y, double w, string name, bool showLoad, double load, bool hot, List<Stat> stats)
        {
            Label(dc, name, Bold, 13, AmdText, x, y, -1, w);
            y += 19;
            if (showLoad)
            {
                Label(dc, N(load) + "%", Bold, 24, hot ? Hot : White, x, y, -1, 66);
                if (dc != null) Chevrons(dc, x + w - 50, y + 16, 1, 5, load, 6);
                y += 32;
            }
            foreach (Stat s in stats)
            {
                StatRow(dc, s, x, y, w);
                y += 18;
            }
            return y + 8;
        }

        static readonly Brush AmdText = Solid(0xFF, 0x7C, 0x5E); // o vermelho da marca, mais claro para dar leitura

        // Setas acesas conforme o uso; crescem para o lado indicado.
        void Chevrons(DrawingContext dc, double x, double y, int dir, int count, double load, double size)
        {
            for (int i = 0; i < count; i++)
            {
                double on = Math.Max(0, Math.Min(1, load / 100 * count - i));
                Pen pen = new Pen(new SolidColorBrush(Fade(Amd, 0.22 + 0.78 * on)), size * 0.42);
                double px = x + dir * i * size * 1.35;
                dc.DrawLine(pen, new Point(px, y - size), new Point(px + dir * size * 0.75, y));
                dc.DrawLine(pen, new Point(px + dir * size * 0.75, y), new Point(px, y + size));
            }
        }

        // Tecnologias e modo Completo, iguais nas caixas e no Clássico.
        double BoxExtras(DrawingContext dc, double x, double y, double w, Color accent)
        {
            List<Cell> details = Details();
            if (!HasTray && details.Count == 0) return y;
            if (dc != null)
                dc.DrawLine(new Pen(new SolidColorBrush(Color.FromArgb(40, 255, 255, 255)), 1), new Point(x, y), new Point(x + w, y));
            y += 7;
            if (HasTray)
            {
                Label(dc, TrayFacts(), Regular, 12, Soft, x, y, -1, w);
                y += 20;
                foreach (List<string> line in ChipLines(w))
                {
                    double cx = x;
                    foreach (string t in line)
                    {
                        if (dc != null) Chip(dc, t, cx, y + 9, accent);
                        cx += ChipWidth(t) + 5;
                    }
                    y += 22;
                }
                y += 2;
            }
            // Duas colunas; o que não cabe, ou sobra sozinho no fim, ocupa a linha toda.
            double col = Config.Slim ? w : (w - 24) / 2;
            int slot = 0;
            foreach (Cell d in details)
            {
                // O Gargalo sempre divide a linha: o texto dele muda, e se for grande encolhe.
                bool wide = Config.Slim || (d.Label != "Gargalo" && d.Width * 12 / 11.5 + 4 > col) || (slot % 2 == 0 && d == details[details.Count - 1]);
                if (wide && slot % 2 == 1) { slot++; y += 18; }
                double dx = x + (slot % 2) * (col + 24), dw = wide ? w : col;
                double lw = Text(d.Label, Regular, 12, Soft).Width;
                Label(dc, d.Label, Regular, 12, Soft, dx, y, -1, dw);
                Label(dc, d.Value, Bold, 12, White, dx + dw, y, 1, Math.Max(20, dw - lw - 6));
                slot += wide ? 2 : 1;
                if (slot % 2 == 0) y += 18;
            }
            return slot % 2 == 1 ? y + 18 : y;
        }

        // FPS base: os quadros que o jogo desenhou, sem os do Frame Gen.
        string BaseText() { return "Base " + N(Frames.RealFps); }
        string Pace() { return Frames.RealFps > 0 ? BaseText() : One(Frames.FrameMs) + " ms"; }
        string LowText() { return "1% low " + (Frames.Low1 > 0 ? N(Frames.Low1) : "--"); }

        // Texto que encolhe para caber. align: -1 esquerda, 0 centro, 1 direita. Devolve onde ele termina.
        double Label(DrawingContext dc, string s, Typeface f, double size, Brush b, double x, double y, int align, double max)
        {
            if (dc == null || s == "") return x;
            FormattedText t = Text(s, f, size, b);
            if (t.Width > max) t.SetFontSize(size * fontScale * max / t.Width);
            double left = align < 0 ? x : align == 0 ? x - t.Width / 2 : x - t.Width;
            Put(dc, t, new Point(left, y));
            return left + t.Width;
        }

        static Geometry Polygon(params double[] p)
        {
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(new Point(p[0], p[1]), true, true);
                for (int i = 2; i < p.Length; i += 2) c.LineTo(new Point(p[i], p[i + 1]), true, false);
            }
            g.Freeze();
            return g;
        }

        // Duração de cada quadro em relação à mediana, do mais antigo ao mais novo.
        double[] Ratios(int count)
        {
            if (Frames == null || Frames.Recent == null || Frames.Recent.Length < 2) return new double[0];
            double[] sorted = (double[])Frames.Recent.Clone();
            Array.Sort(sorted);
            double normal = Math.Max(0.01, sorted[sorted.Length / 2]);
            int n = Math.Min(count, Frames.Recent.Length);
            double[] r = new double[n];
            for (int i = 0; i < n; i++) r[i] = Frames.Recent[Frames.Recent.Length - n + i] / normal;
            return r;
        }

        void SlashGraph(DrawingContext dc, Rect r)
        {
            int count = (int)(r.Width / 4);
            double[] v = Ratios(count);
            double step = r.Width / count;
            for (int i = 0; i < v.Length; i++)
            {
                bool slow = v[i] > 1.6;
                double h = Math.Max(2, Math.Min(r.Height, 9 + (v[i] - 1) * 12 * Config.Flare));
                double x = r.Right - (v.Length - i) * step;
                Pen pen = new Pen(new SolidColorBrush(Fade(Mix(Nvidia, Flare, (v[i] - 1.4) / 0.8), slow ? 1 : 0.35 + 0.5 * i / v.Length)), slow ? 2.6 : 1.8);
                dc.DrawLine(pen, new Point(x, r.Bottom), new Point(x + h * 0.3, r.Bottom - h));
            }
        }

        void AreaGraph(DrawingContext dc, Rect r)
        {
            double[] v = Ratios(180);
            dc.DrawLine(new Pen(new SolidColorBrush(Fade(Amd, 0.5)), 1), r.BottomLeft, r.BottomRight);
            if (v.Length < 2) return;
            StreamGeometry line = new StreamGeometry(), area = new StreamGeometry();
            using (StreamGeometryContext a = area.Open())
            using (StreamGeometryContext l = line.Open())
            {
                double step = r.Width / 179, x = r.Right - (v.Length - 1) * step;
                a.BeginFigure(new Point(x, r.Bottom), true, true);
                for (int i = 0; i < v.Length; i++)
                {
                    double h = Math.Max(1, Math.Min(r.Height, 9 + (v[i] - 1) * 12 * Config.Flare));
                    Point p = new Point(x + i * step, r.Bottom - h);
                    a.LineTo(p, false, false);
                    if (i == 0) l.BeginFigure(p, false, false); else l.LineTo(p, true, false);
                }
                a.LineTo(r.BottomRight, false, false);
            }
            line.Freeze();
            area.Freeze();
            dc.DrawGeometry(new LinearGradientBrush(Fade(Amd, 0.55), Fade(Amd, 0.08), 90), null, area);
            dc.DrawGeometry(null, new Pen(new SolidColorBrush(Amd), 1.4), line);
        }
    }
}
