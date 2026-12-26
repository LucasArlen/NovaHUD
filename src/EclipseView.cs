using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace NovaHud
{
    // Eclipse: era um visual do overlay e hoje é o anel do resumo das sessões. O FPS fica no disco, a coroa é o frametime (um raio por quadro)
    // e cada sensor é uma lua cuja fase mostra o uso.
    public partial class HudView
    {
        const double Disc = 58, CoronaIn = 62, CoronaMax = 30, Orbit = 106, Center = 100, MoonR = 8.5, Step = 43, BodyR = 95, ArmH = 38;
        const int Rays = 180;

        static readonly Brush Soft = Solid(0xD0, 0xD6, 0xDE);
        static readonly Brush Ink = Solid(0x07, 0x08, 0x0C);
        static readonly Brush MoonLit = Solid(0xF3, 0xEC, 0xDC);
        static readonly Brush MoonDark = Solid(0x2B, 0x2E, 0x38);
        static readonly Pen Outline = MakeOutline();

        class Moon { public double Phase; public string Value, Label; public bool Hot, Alarm; }

        static Pen MakeOutline()
        {
            Pen p = new Pen(new SolidColorBrush(Color.FromArgb(215, 7, 8, 12)), 3.5);
            p.LineJoin = PenLineJoin.Round;
            p.Freeze();
            return p;
        }

        List<Moon> Moons()
        {
            List<Moon> list = new List<Moon>();
            SensorData s = Sensors;
            if (s == null) return list;
            if (ShowGpu)
            {
                Moon g = new Moon();
                g.Phase = s.GpuLoad / 100;
                g.Value = N(s.GpuLoad) + "%  " + N(s.GpuTemp) + "°";
                g.Label = "GPU  " + N(s.GpuMhz) + " MHz  " + N(s.GpuWatts) + " W";
                g.Hot = s.GpuTemp >= Config.AlertTemp + 3;
                list.Add(g);
            }
            if (ShowVram) list.Add(MemoryMoon("VRAM", s.VramUsed, s.VramTotal));
            if (Config.Cpu)
            {
                Moon c = new Moon();
                c.Phase = s.CpuLoad / 100;
                c.Value = N(s.CpuLoad) + "%" + (s.CpuTemp > 0 ? "  " + N(s.CpuTemp) + "°" : "");
                c.Label = "CPU" + (s.CpuGhz > 0 ? "  " + s.CpuGhz.ToString("0.00", CultureInfo.CurrentCulture) + " GHz" : "")
                    + (s.CpuWatts > 0 ? "  " + N(s.CpuWatts) + " W" : "");
                c.Hot = s.CpuTemp >= 90;
                list.Add(c);
            }
            if (Config.Ram) list.Add(MemoryMoon("RAM", s.RamUsed, s.RamTotal));
            // A lua responsável pela última travada troca a legenda pela causa.
            if (Config.Alert && Cause != null && Cause.Short != "")
                foreach (Moon m in list)
                    if ((m.Label + " ").StartsWith(Cause.Moon + " ", StringComparison.Ordinal))
                    {
                        m.Label = Cause.Short;
                        m.Hot = m.Alarm = true;
                    }
            return list;
        }

        static Moon MemoryMoon(string name, double used, double total)
        {
            Moon m = new Moon();
            m.Phase = total > 0 ? used / total : 0;
            m.Value = used.ToString("0.0", CultureInfo.CurrentCulture) + " GB";
            m.Label = name + "  de " + N(total) + " GB";
            return m;
        }

        Size EclipseSize()
        {
            double w = Center * 2;
            List<Moon> moons = Moons();
            for (int i = 0; i < moons.Count; i++)
                w = Math.Max(w, ArmEnd(new Point(Center, Center), moons, i, 1) + 4);
            return new Size(w, Center * 2);
        }

        static readonly Color Flare = Color.FromRgb(0xFF, 0x5A, 0x3C);

        // 0 = tudo bem, 1 = GPU muito quente ou travada agora há pouco (apaga em 1,5 s).
        double Alert()
        {
            double level = 0;
            if (!Config.Alert) return 0;
            if (Sensors != null && Sensors.HasGpu) level = Math.Max(0, Math.Min(1, (Sensors.GpuTemp - Config.AlertTemp) / 5));
            if (Frames == null || Frames.Recent == null || Frames.Recent.Length < 30) return level;
            double[] v = Frames.Recent;
            double[] sorted = (double[])v.Clone();
            Array.Sort(sorted);
            double normal = Math.Max(0.01, sorted[sorted.Length / 2]), elapsed = 0;
            for (int i = v.Length - 1; i >= 0 && elapsed < 1500; i--)
            {
                // Exige também 8 ms de atraso real, senão qualquer oscilação a 165 FPS acenderia.
                if (v[i] - normal > 8)
                    level = Math.Max(level, Math.Min(1, v[i] / normal - 1) * (1 - elapsed / 1500));
                elapsed += v[i];
            }
            return level;
        }

        // Frio = branco azulado, morno = dourado, quente = vermelho.
        Color CoronaColor()
        {
            Color cold = Color.FromRgb(0xCF, 0xE4, 0xFF), warm = Color.FromRgb(0xFF, 0xC8, 0x5A),
                hot = Color.FromRgb(0xFF, 0x4D, 0x38);
            if (Config.Accent > 0) return Accents[Config.Accent - 1];
            if (Sensors == null || !Sensors.HasGpu) return warm;
            double t = Sensors.GpuTemp;
            return t < 68 ? Mix(cold, warm, (t - 48) / 20) : Mix(warm, hot, (t - 68) / 17);
        }

        static Color Mix(Color a, Color b, double k)
        {
            k = Math.Max(0, Math.Min(1, k));
            return Color.FromRgb((byte)(a.R + (b.R - a.R) * k), (byte)(a.G + (b.G - a.G) * k), (byte)(a.B + (b.B - a.B) * k));
        }

        static Color Fade(Color c, double a)
        {
            return Color.FromArgb((byte)(255 * Math.Max(0, Math.Min(1, a))), c.R, c.G, c.B);
        }

        void RenderEclipse(DrawingContext dc)
        {
            bool mirror = Config.Corner == 1 || Config.Corner == 2; // luas sempre para dentro da tela
            Point o = new Point(mirror ? ActualWidth - Center : Center, Center);
            Color sun = CoronaColor();
            double alert = Alert();
            double lit = Math.Max(alert, Config.Glow);

            List<Moon> moons = Moons();
            int dir = mirror ? -1 : 1;
            if (Config.Background > 0)
            {
                Geometry body = Body(o, moons, dir);
                // Borda quase apagada em situação normal; acende conforme o alerta.
                dc.DrawGeometry(null, new Pen(new SolidColorBrush(Color.FromArgb((byte)(40 + 90 * lit), 0, 0, 0)), 4), body);
                byte a = (byte)(255 * (0.2 + 0.7 * Config.Background));
                dc.DrawGeometry(new SolidColorBrush(Color.FromArgb(a, 9, 10, 15)),
                    new Pen(new SolidColorBrush(Fade(Mix(sun, Flare, alert), 0.14 + 0.76 * lit)), 1 + 0.6 * lit), body);
            }
            if (Config.Graph) Corona(dc, o, sun, lit);

            byte disc = (byte)(Config.Background > 0 ? 60 + 130 * Config.Background : 0);
            dc.DrawEllipse(new SolidColorBrush(Color.FromArgb(disc, 7, 8, 12)),
                new Pen(new SolidColorBrush(Fade(sun, Frames == null ? 0.25 : 0.45 + 0.5 * lit)), 1.2), o, Disc, Disc);

            if (Frames != null)
            {
                string fps = N(Frames.Fps);
                Middle(dc, "FPS", 11, Dim, o.X, o.Y - 43);
                Middle(dc, fps, fps.Length > 3 ? 36 : 46, White, o.X, o.Y - 32);
                Middle(dc, Frames.RealFps > 0 ? BaseText() : One(Frames.FrameMs) + " ms", 13, White, o.X, o.Y + 17);
                // Se a lua da causa estiver escondida, a causa aparece aqui.
                bool inDisc = Config.Alert && Cause != null && Cause.Short != "" && !moons.Exists(delegate(Moon m) { return m.Alarm; });
                if (inDisc) Middle(dc, Cause.Short, 12, Hot, o.X, o.Y + 33);
                else Middle(dc, LowText(), 12, Dim, o.X, o.Y + 33);
            }
            else
            {
                Middle(dc, "--", 40, Dim, o.X, o.Y - 33);
                Middle(dc, Status.Replace(" em foco", ""), 12, Dim, o.X, o.Y + 17);
            }

            for (int i = 0; i < moons.Count; i++)
            {
                Point p = MoonAt(o, i, moons.Count, dir);
                DrawMoon(dc, p, moons[i].Phase);
                double tx = p.X + dir * (MoonR + 8);
                Side(dc, moons[i].Value, Bold, 17, moons[i].Hot ? Hot : White, tx, p.Y - 18, mirror);
                Side(dc, moons[i].Label, Regular, 12, moons[i].Alarm ? Hot : Soft, tx, p.Y + 2, mirror);
            }
        }

        static Point MoonAt(Point o, int i, int count, int dir)
        {
            double dy = (i - (count - 1) / 2.0) * Step;
            return new Point(o.X + dir * Math.Sqrt(Orbit * Orbit - dy * dy), o.Y + dy);
        }

        double ArmEnd(Point o, List<Moon> moons, int i, int dir)
        {
            double w = Math.Max(Text(moons[i].Value, Bold, 17, White).Width, Text(moons[i].Label, Regular, 12, White).Width);
            // Arredonda a largura para a borda não tremer quando os números mudam.
            return MoonAt(o, i, moons.Count, dir).X + dir * (MoonR + 8 + Math.Ceiling(w / 14) * 14 + 12);
        }

        Geometry cachedBody;
        string cachedKey;

        // Silhueta única: o sol com um braço arredondado para cada lua.
        Geometry Body(Point o, List<Moon> moons, int dir)
        {
            double[] ends = new double[moons.Count];
            string key = o + "/" + dir;
            for (int i = 0; i < moons.Count; i++)
            {
                ends[i] = ArmEnd(o, moons, i, dir);

                key += "/" + ends[i];
            }
            if (key == cachedKey) return cachedBody;

            Geometry g = new EllipseGeometry(o, BodyR, BodyR);
            for (int i = 0; i < moons.Count; i++)
            {
                double y = MoonAt(o, i, moons.Count, dir).Y;
                Rect r = new Rect(new Point(o.X, y - ArmH / 2), new Point(ends[i], y + ArmH / 2));
                g = Geometry.Combine(g, new RectangleGeometry(r, ArmH / 2, ArmH / 2), GeometryCombineMode.Union, null);
            }
            g.Freeze();
            cachedKey = key;
            cachedBody = g;
            return g;
        }

        void Corona(DrawingContext dc, Point o, Color sun, double lit)
        {
            if (Frames == null || Frames.Recent == null || Frames.Recent.Length < 2) return;
            double[] v = Frames.Recent;
            double[] sorted = (double[])v.Clone();
            Array.Sort(sorted);
            double normal = Math.Max(0.01, sorted[sorted.Length / 2]);
            int n = Math.Min(Rays, v.Length);

            for (int i = 0; i < n; i++)
            {
                // Cada quadro tem ângulo fixo; os novos sobrescrevem os antigos, como um radar.
                long frame = Frames.Total - 1 - i;
                double ang = (frame % Rays) * 2 * Math.PI / Rays - Math.PI / 2;
                double ratio = v[v.Length - 1 - i] / normal;
                double len = Math.Max(2, Math.Min(CoronaMax, 7 + (ratio - 1) * 12 * Config.Flare));
                double age = (double)i / Rays;
                Color c = Mix(sun, Flare, (ratio - 1.4) / 0.8);
                // Quadros normais ficam suaves; os lentos aparecem com força total.
                double strength = ratio > 1.6 ? 1 : 0.55 + 0.35 * lit;
                Pen pen = new Pen(new SolidColorBrush(Fade(c, strength * (1 - 0.65 * age))), ratio > 1.6 ? 2.4 : 1.4);
                Vector d = new Vector(Math.Cos(ang), Math.Sin(ang));
                dc.DrawLine(pen, o + d * CoronaIn, o + d * (CoronaIn + len));
                if (i == 0)
                {
                    // "Anel de diamante": o ponto de luz marca o quadro mais novo.
                    Point head = o + d * Disc;
                    RadialGradientBrush glow = new RadialGradientBrush(Fade(Colors.White, 0.5), Fade(sun, 0));
                    dc.DrawEllipse(glow, null, head, 8, 8);
                    dc.DrawEllipse(White, null, head, 2, 2);
                }
            }
        }

        static void DrawMoon(DrawingContext dc, Point c, double phase)
        {
            phase = Math.Max(0, Math.Min(1, phase));
            dc.DrawEllipse(Ink, null, c, MoonR + 2, MoonR + 2);
            dc.DrawEllipse(MoonDark, null, c, MoonR, MoonR);
            if (phase < 0.01) return;
            if (phase > 0.99) { dc.DrawEllipse(MoonLit, null, c, MoonR, MoonR); return; }
            Point top = new Point(c.X, c.Y - MoonR), bottom = new Point(c.X, c.Y + MoonR);
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext x = g.Open())
            {
                x.BeginFigure(top, true, true);
                x.ArcTo(bottom, new Size(MoonR, MoonR), 0, false, SweepDirection.Clockwise, true, false);
                double rx = Math.Max(0.01, MoonR * Math.Abs(1 - 2 * phase));
                x.ArcTo(top, new Size(rx, MoonR), 0, false,
                    phase < 0.5 ? SweepDirection.Counterclockwise : SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            dc.DrawGeometry(MoonLit, null, g);
        }

        void Middle(DrawingContext dc, string s, double size, Brush b, double cx, double y)
        {
            FormattedText t = Text(s, Bold, size, b);
            double max = size > 20 ? 100 : 86;
            if (t.Width > max) t.SetFontSize(size * fontScale * max / t.Width); // fontes largas
            Put(dc, t, new Point(cx - t.Width / 2, y));
        }

        void Side(DrawingContext dc, string s, Typeface f, double size, Brush b, double x, double y, bool mirror)
        {
            FormattedText t = Text(s, f, size, b);
            Put(dc, t, new Point(mirror ? x - t.Width : x, y));
        }
    }
}
