using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace NovaHud
{
    // Clássico: uma tabela com uma coluna para a placa de vídeo e outra para o processador,
    // ou, na coluna única, uma lista embaixo da outra.
    // Retrô: texto colorido solto sobre o jogo, como nos monitores de antigamente.
    // Os métodos de conteúdo recebem dc nulo para só medir a altura.
    public partial class HudView
    {
        double ClassicW { get { return Config.Slim ? SlimW : 288; } }
        const double Pad = 12, LabelCol = 68, TableRow = 19;

        // Selos das tecnologias divididos em linhas que cabem na largura.
        List<List<string>> ChipLines(double width)
        {
            List<List<string>> lines = new List<List<string>>();
            double x = 0;
            if (HasTray)
                foreach (string t in Game.Techs)
                {
                    double w = ChipWidth(t);
                    if (lines.Count == 0 || x + w > width) { lines.Add(new List<string>()); x = 0; }
                    lines[lines.Count - 1].Add(t);
                    x += w + 5;
                }
            return lines;
        }

        void RenderClassic(DrawingContext dc)
        {
            dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb((byte)(Config.Background * 255), 10, 12, 15)), null,
                new Rect(0, 0, ActualWidth, ActualHeight), 8, 8);
            ClassicContent(dc);
        }

        double ClassicContent(DrawingContext dc)
        {
            double w = ClassicW, right = w - Pad, y = Pad, side = Config.Slim ? 62 : 90;
            bool blamed = Config.Why && Cause != null && Cause.Short != "";
            double end = Label(dc, Frames == null ? "--" : N(Frames.Fps), Bold, 42, White, Pad - 1, y - 7, -1, Config.Slim ? 77 : 130);
            Label(dc, "FPS", Regular, 12, Dim, end + 6, y + 22, -1, 40);
            if (Frames == null) Label(dc, Status, Regular, 13, Dim, right, y + (Config.Slim ? 4 : 21), 1, Config.Slim ? 85 : 130);
            else
            {
                Label(dc, Pace(), Regular, 13, White, right, y + 1, 1, side);
                Label(dc, blamed ? Cause.Short : LowText(), Regular, 13, blamed ? Hot : Dim, right, y + 21, 1, side);
            }
            y += 46;
            if (Config.Graph)
            {
                if (dc != null) Graph(dc, new Rect(Pad, y, w - Pad * 2, 32), White);
                y += 42;
            }
            SensorData s = Sensors;
            if (s == null) return y + 4;

            Color accent = CoronaColor();
            bool gpu = ShowGpu || ShowVram, cpu = Config.Cpu || Config.Ram;
            if (Config.Slim)
            {
                List<Stat> g = new List<Stat>(), c = new List<Stat>();
                if (ShowGpu)
                {
                    g.Add(NewStat(N(s.GpuLoad) + "%", "Uso", Blamed("GPU")));
                    if (s.GpuTemp > 0) g.Add(NewStat(N(s.GpuTemp) + "°", "Temp.", GpuHot));
                    if (s.GpuWatts > 0) g.Add(NewStat(N(s.GpuWatts) + " W", "Consumo", false));
                    if (s.GpuMhz > 0) g.Add(NewStat(N(s.GpuMhz) + " MHz", "Clock", false));
                }
                if (ShowVram) g.Add(Memory("VRAM", s.VramUsed, s.VramTotal));
                if (Config.Cpu)
                {
                    c.Add(NewStat(N(s.CpuLoad) + "%", "Uso", Blamed("CPU")));
                    if (s.CpuTemp > 0) c.Add(NewStat(N(s.CpuTemp) + "°", "Temp.", CpuHot));
                    if (s.CpuWatts > 0) c.Add(NewStat(N(s.CpuWatts) + " W", "Consumo", false));
                    if (s.CpuGhz > 0) c.Add(NewStat(Ghz(s.CpuGhz), "Clock", false));
                }
                if (Config.Ram) c.Add(Memory("RAM", s.RamUsed, s.RamTotal));
                y = ClassicPart(dc, y, w, s.GpuName != "" ? s.GpuName : "GPU", accent, g);
                y = ClassicPart(dc, y, w, s.CpuName != "" ? s.CpuName : "CPU", accent, c);
            }
            else if (gpu || cpu)
            {
                double col = (w - 2 * Pad - LabelCol) / 2, gx = cpu ? right - col : right;
                Brush name = new SolidColorBrush(accent);
                if (gpu) Label(dc, s.GpuName != "" ? s.GpuName : "GPU", Bold, 12.5, name, gx, y, 1, col - 6);
                if (cpu) Label(dc, s.CpuName != "" ? s.CpuName : "CPU", Bold, 12.5, name, right, y, 1, col - 6);
                y += TableRow + 1;
                if (ShowGpu || Config.Cpu)
                {
                    y = TableLine(dc, y, "Uso", gx, right, ShowGpu ? N(s.GpuLoad) + "%" : "", Blamed("GPU"),
                        Config.Cpu ? N(s.CpuLoad) + "%" : "", Blamed("CPU"));
                    y = TableLine(dc, y, "Temp.", gx, right, ShowGpu && s.GpuTemp > 0 ? N(s.GpuTemp) + "°" : "", GpuHot,
                        Config.Cpu && s.CpuTemp > 0 ? N(s.CpuTemp) + "°" : "", CpuHot);
                    y = TableLine(dc, y, "Consumo", gx, right, ShowGpu && s.GpuWatts > 0 ? N(s.GpuWatts) + " W" : "", false,
                        Config.Cpu && s.CpuWatts > 0 ? N(s.CpuWatts) + " W" : "", false);
                    y = TableLine(dc, y, "Clock", gx, right, ShowGpu && s.GpuMhz > 0 ? N(s.GpuMhz) + " MHz" : "", false,
                        Config.Cpu && s.CpuGhz > 0 ? Ghz(s.CpuGhz) : "", false);
                }
                y = TableLine(dc, y, "Memória", gx, right, ShowVram ? Gb(s.VramUsed, s.VramTotal) : "", Blamed("VRAM"),
                    Config.Ram ? Gb(s.RamUsed, s.RamTotal) : "", Blamed("RAM"));
                y += 5;
            }
            return BoxExtras(dc, Pad, y, w - 2 * Pad, accent) + 7;
        }

        double ClassicPart(DrawingContext dc, double y, double w, string name, Color accent, List<Stat> stats)
        {
            if (stats.Count == 0) return y;
            Label(dc, name, Bold, 12.5, new SolidColorBrush(accent), Pad, y, -1, w - 2 * Pad);
            y += TableRow;
            foreach (Stat s in stats)
            {
                StatRow(dc, s, Pad, y, w - 2 * Pad);
                y += SlimRow;
            }
            return y + 7;
        }

        // Linha sem nenhum valor não ocupa espaço.
        double TableLine(DrawingContext dc, double y, string label, double gx, double cx, string gpu, bool gpuHot, string cpu, bool cpuHot)
        {
            if (gpu == "" && cpu == "") return y;
            Label(dc, label, Regular, 12.5, Dim, Pad, y, -1, LabelCol);
            Label(dc, gpu, Bold, 13, gpuHot ? Hot : White, gx, y, 1, 88);
            Label(dc, cpu, Bold, 13, cpuHot ? Hot : White, cx, y, 1, 88);
            return y + TableRow;
        }

        // ---- Retrô ----

        const double RetroRow = 21, RetroNumbers = 268;
        static readonly double[] RetroEnds = { 56, 112, 202, RetroNumbers }; // onde termina cada coluna: %, °C, MHz, W
        static readonly Brush Gold = Solid(0xFF, 0xC8, 0x5A);

        string GpuTitle { get { return Sensors.GpuName != "" ? Sensors.GpuName : "GPU"; } }
        string CpuTitle { get { return Sensors.CpuName != "" ? Sensors.CpuName : "CPU"; } }

        List<Cell> RetroDetails()
        {
            List<Cell> d = Details();
            d.RemoveAll(delegate(Cell c) { return c.Label == ClockVram; }); // já está na linha da VRAM
            return d;
        }

        double RetroLabels()
        {
            double w = Text("1% low", Bold, 15, White).Width;
            if (Sensors != null)
            {
                if (ShowGpu) w = Math.Max(w, Text(GpuTitle, Bold, 15, White).Width);
                if (Config.Cpu) w = Math.Max(w, Text(CpuTitle, Bold, 15, White).Width);
            }
            foreach (Cell c in RetroDetails()) w = Math.Max(w, Text(c.Label, Bold, 15, White).Width);
            return Math.Ceiling(w / 8) * 8 + 4;
        }

        // Com fundo, o texto ganha uma folga em volta.
        double RetroPad { get { return Config.Back > 0 ? 8 : 0; } }

        Size RetroSize() { return new Size(RetroLabels() + RetroNumbers + 8 + 2 * RetroPad, RetroContent(null) + 2 * RetroPad); }

        void RenderRetro(DrawingContext dc)
        {
            if (Config.Back > 0)
                dc.DrawRoundedRectangle(new SolidColorBrush(Color.FromArgb((byte)(Config.Back * 255), 10, 12, 15)), null,
                    new Rect(0, 0, ActualWidth, ActualHeight), 8, 8);
            dc.PushTransform(new TranslateTransform(RetroPad, RetroPad));
            RetroContent(dc);
            dc.Pop();
        }

        double RetroContent(DrawingContext dc)
        {
            const double x = 4;
            double numbers = x + RetroLabels(), y = 2, full = numbers + RetroNumbers - x;
            Brush own = Config.Accent > 0 ? new SolidColorBrush(Accents[Config.Accent - 1]) : null;
            Brush green = own ?? GpuColor, blue = own ?? CpuColor, orange = own ?? RamColor, gold = own ?? Gold;
            SensorData s = Sensors;
            if (s != null)
            {
                if (ShowGpu)
                {
                    RetroLabel(dc, GpuTitle, green, x, y);
                    RetroValue(dc, N(s.GpuLoad), "%", green, numbers + RetroEnds[0], y, Blamed("GPU"));
                    if (s.GpuTemp > 0) RetroValue(dc, N(s.GpuTemp), "°C", green, numbers + RetroEnds[1], y, GpuHot);
                    if (s.GpuMhz > 0) RetroValue(dc, N(s.GpuMhz), "MHz", green, numbers + RetroEnds[2], y, false);
                    if (s.GpuWatts > 0) RetroValue(dc, N(s.GpuWatts), "W", green, numbers + RetroEnds[3], y, false);
                    y += RetroRow;
                }
                if (ShowVram)
                {
                    RetroLabel(dc, "VRAM", green, x, y);
                    RetroValue(dc, N(s.VramUsed * 1024), "MB", green, numbers + RetroEnds[1], y, Blamed("VRAM"));
                    if (s.GpuMemMhz > 0) RetroValue(dc, N(s.GpuMemMhz), "MHz", green, numbers + RetroEnds[2], y, false);
                    y += RetroRow;
                }
                if (Config.Cpu)
                {
                    RetroLabel(dc, CpuTitle, blue, x, y);
                    RetroValue(dc, N(s.CpuLoad), "%", blue, numbers + RetroEnds[0], y, Blamed("CPU"));
                    if (s.CpuTemp > 0) RetroValue(dc, N(s.CpuTemp), "°C", blue, numbers + RetroEnds[1], y, CpuHot);
                    if (s.CpuGhz > 0) RetroValue(dc, N(s.CpuGhz * 1000), "MHz", blue, numbers + RetroEnds[2], y, false);
                    if (s.CpuWatts > 0) RetroValue(dc, N(s.CpuWatts), "W", blue, numbers + RetroEnds[3], y, false);
                    y += RetroRow;
                }
                if (Config.Ram)
                {
                    RetroLabel(dc, "RAM", orange, x, y);
                    RetroValue(dc, N(s.RamUsed * 1024), "MB", orange, numbers + RetroEnds[1], y, Blamed("RAM"));
                    y += RetroRow;
                }
            }

            // Nossa assinatura: o eclipse dourado ao lado do FPS.
            if (dc != null)
            {
                Point c = new Point(x + 8, y + 11);
                dc.DrawEllipse(Ink, null, c, 9, 9);
                dc.DrawEllipse(null, new Pen(gold, 2.2), c, 6.5, 6.5);
            }
            RetroLabel(dc, "FPS", gold, x + 23, y);
            if (Frames == null) Label(dc, Status, Bold, 14, White, numbers + 14, y + 1, -1, RetroNumbers - 14);
            else
            {
                RetroValue(dc, N(Frames.Fps), "FPS", gold, numbers + RetroEnds[1], y, false);
                RetroValue(dc, One(Frames.FrameMs), "ms", gold, numbers + RetroEnds[2], y, false);
                if (Frames.RealFps > 0) Label(dc, BaseText(), Bold, 14, White, numbers + RetroEnds[3], y + 1, 1, 60);
                y += RetroRow;
                RetroLabel(dc, "1% low", gold, x, y);
                RetroValue(dc, Frames.Low1 > 0 ? N(Frames.Low1) : "--", "FPS", gold, numbers + RetroEnds[1], y, false);
                if (Config.Why && Cause != null && Cause.Short != "")
                    Label(dc, Cause.Short, Bold, 14, Hot, numbers + RetroEnds[3], y + 1, 1, RetroNumbers - RetroEnds[1] - 8);
            }
            y += RetroRow;

            foreach (Cell d in RetroDetails())
            {
                RetroLabel(dc, d.Label, gold, x, y);
                Label(dc, d.Value, Bold, 15, White, numbers + 14, y, -1, RetroNumbers - 14);
                y += RetroRow;
            }
            if (HasTray)
            {
                Label(dc, TrayFacts(), Bold, 13, White, x, y + 1, -1, full);
                y += RetroRow - 2;
                string line = "";
                foreach (string t in Game.Techs)
                {
                    string next = line == "" ? t : line + "   " + t;
                    if (line != "" && Text(next, Bold, 13, White).Width > full)
                    {
                        Label(dc, line, Bold, 13, gold, x, y + 1, -1, full);
                        y += RetroRow - 2;
                        next = t;
                    }
                    line = next;
                }
                if (line != "")
                {
                    Label(dc, line, Bold, 13, gold, x, y + 1, -1, full);
                    y += RetroRow - 2;
                }
            }
            if (Config.Graph)
            {
                if (dc != null) Graph(dc, new Rect(x, y + 6, full, 34), gold);
                y += 44;
            }
            return y + 2;
        }

        void RetroLabel(DrawingContext dc, string s, Brush b, double x, double y) { Label(dc, s, Bold, 15, b, x, y, -1, 200); }

        // Número branco com a unidade pequena, no alto e na cor da linha. "right" é onde a unidade termina.
        void RetroValue(DrawingContext dc, string value, string unit, Brush color, double right, double y, bool hot)
        {
            if (dc == null) return;
            FormattedText u = Text(unit, Bold, 9.5, hot ? Hot : color);
            Put(dc, u, new Point(right - u.Width, y + 1));
            Label(dc, value, Bold, 16, hot ? Hot : White, right - u.Width - 2, y - 1, 1, 80);
        }
    }
}
