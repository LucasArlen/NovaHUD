using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace NovaHud
{
    // Desenha o painel. Só recebe dados prontos.
    public partial class HudView : FrameworkElement
    {
        public Settings Config;
        public FrameStats Frames;
        public SensorData Sensors;
        public string Status = "";
        public Cause Cause; // causa da última travada, enquanto estiver em destaque

        // O desenho foi medido com a Bahnschrift; as outras fontes são ajustadas à altura
        // das maiúsculas e à linha de base dela, para nada sair do lugar.
        static readonly FontFamily Reference = new FontFamily("Bahnschrift, Segoe UI");
        static readonly double ReferenceCaps = Face(Reference, FontWeights.Normal).CapsHeight;

        string fontName;
        Typeface Regular, Bold;
        double fontScale = 1, baseShift;

        static Typeface Face(FontFamily f, FontWeight w)
        {
            return new Typeface(f, FontStyles.Normal, w, FontStretches.Normal);
        }

        void UseFont()
        {
            if (fontName == Config.Font) return;
            fontName = Config.Font;
            FontFamily f = new FontFamily(fontName + ", Bahnschrift, Segoe UI");
            Regular = Face(f, FontWeights.Normal);
            Bold = Face(f, FontWeights.SemiBold);
            double caps = Bold.CapsHeight;
            fontScale = caps > 0 ? Math.Max(0.75, Math.Min(1.35, ReferenceCaps / caps)) : 1;
            baseShift = Reference.Baseline / (f.Baseline * fontScale) - 1;
        }

        void Put(DrawingContext dc, FormattedText t, Point at)
        {
            at.Y += t.Baseline * baseShift;
            // Só sem fundo (ou quase) as letras precisam de contorno para serem lidas.
            if (Config.Back < 0.25) dc.DrawGeometry(null, Outline, t.BuildGeometry(at));
            dc.DrawText(t, at);
        }

        static readonly Brush White = Solid(0xF4, 0xF6, 0xF8);
        static readonly Brush Dim = Solid(0xA9, 0xB2, 0xBC);
        static readonly Brush GpuColor = Solid(0x9B, 0xE3, 0x6B);
        static readonly Brush CpuColor = Solid(0x7C, 0xC4, 0xFF);
        static readonly Brush RamColor = Solid(0xFF, 0xC5, 0x6B);
        static readonly Brush Hot = Solid(0xFF, 0x7A, 0x66);

        static Brush Solid(byte r, byte g, byte b)
        {
            Brush x = new SolidColorBrush(Color.FromRgb(r, g, b));
            x.Freeze();
            return x;
        }

        public static readonly Color[] Accents = {
            Color.FromRgb(0xF3, 0xEC, 0xDC), Color.FromRgb(0xFF, 0xB3, 0x3D), Color.FromRgb(0x5E, 0xB8, 0xFF),
            Color.FromRgb(0x6F, 0xE3, 0x8A), Color.FromRgb(0xB0, 0x8C, 0xFF), Color.FromRgb(0xFF, 0x7F, 0xC4) };
        public static readonly string[] AccentNames = { "Lua", "Âmbar", "Azul", "Verde", "Violeta", "Rosa" };

        bool ShowVram { get { return Config.Vram && (Sensors == null || Sensors.HasGpu && Sensors.VramTotal > 0); } }
        bool ShowGpu { get { return Config.Gpu && (Sensors == null || Sensors.HasGpu); } }

        // Acende num grau e só apaga dois ou três abaixo, para não ficar trocando de cor no limite.
        bool gpuHot, cpuHot;
        bool GpuHot { get { return gpuHot = Config.Alert && Sensors != null && Sensors.GpuTemp >= Config.AlertTemp + (gpuHot ? 1 : 3); } }
        bool CpuHot { get { return cpuHot = Config.Alert && Sensors != null && Sensors.CpuTemp >= (cpuHot ? 87 : 90); } }

        protected override Size MeasureOverride(Size available)
        {
            UseFont();
            if (Config.Capsule) return CapsuleSize();
            if (IsNvidia || IsAmd) return BoxSize();
            if (Config.Eclipse) return EclipseSize();
            if (Config.Look == 5) return RetroSize();
            return new Size(ClassicW, ClassicContent(null));
        }

        protected override void OnRender(DrawingContext dc)
        {
            UseFont();
            if (Config.Capsule) { RenderCapsule(dc); return; }
            if (IsNvidia || IsAmd) { RenderBox(dc); return; }
            if (Config.Eclipse) { RenderEclipse(dc); return; }
            if (Config.Look == 5) RenderRetro(dc);
            else RenderClassic(dc);
        }

        void Graph(DrawingContext dc, Rect r, Brush color)
        {
            Pen baseline = new Pen(new SolidColorBrush(Color.FromArgb(60, 255, 255, 255)), 1);
            dc.DrawLine(baseline, r.BottomLeft, r.BottomRight);
            if (Frames == null || Frames.Recent == null || Frames.Recent.Length < 2) return;

            // Escala: a média fica a um terço da altura, então picos saltam à vista.
            double top = Math.Max(Frames.FrameMs * 3, 1);
            double[] v = Frames.Recent;
            double step = r.Width / 179.0;
            double x0 = r.Right - (v.Length - 1) * step;
            StreamGeometry g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                for (int i = 0; i < v.Length; i++)
                {
                    Point p = new Point(x0 + i * step, r.Bottom - Math.Min(1, v[i] / top) * r.Height);
                    if (i == 0) c.BeginFigure(p, false, false);
                    else c.LineTo(p, true, false);
                }
            }
            g.Freeze();
            dc.DrawGeometry(null, new Pen(color, 1.25), g);
        }

        FormattedText Text(string s, Typeface f, double size, Brush b)
        {
            return new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, f, size * fontScale, b,
                VisualTreeHelper.GetDpi(this).PixelsPerDip);
        }

        static string N(double v) { return Math.Round(v).ToString("0", CultureInfo.CurrentCulture); }

        static string Gb(double used, double total)
        {
            return used.ToString("0.0", CultureInfo.CurrentCulture) + "/" + N(total) + " GB";
        }
    }
}
