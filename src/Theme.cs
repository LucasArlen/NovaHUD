using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace NovaHud
{
    // Aparência do Windows 11: tema claro ou escuro, cor de destaque e fundo Mica do próprio sistema.
    public static class Theme
    {
        public static void Apply(Application app)
        {
            app.Resources = (ResourceDictionary)Load("Theme.xaml");
        }

        // As cores do Nova Orbit: os dois programas são irmãos, e seguem a mesma paleta em vez da do Windows.
        static readonly string[] Colors = {
            "Text", "#FFF3F2EE", "Text2", "#FFA3A6A6", "Card", "#00FFFFFF", "CardLine", "#00FFFFFF", "Lit", "#FF16191B", "Divider", "#FF25292B",
            "Control", "#FF1C1F21", "ControlHover", "#FF272B2E", "ControlDown", "#FF15181A", "ControlLine", "#FF2E3336", "Strong", "#FF6C7071", "Subtle", "#FF16191B",
            "Popup", "#FF121416", "PopupLine", "#FF2E3336", "Knob", "#FF0B0C0D", "Moon", "#FFF3ECDC", "Accent", "#FFF2B84B", "Rim", "#8CF2B84B", "Glow", "#FFF2B84B", "OnAccent", "#FF17130A",
            "Good", "#FF7FC98A", "Bad", "#FFF0604D" };

        public static FrameworkElement LoadLayout(string name) { return (FrameworkElement)Load(name); }

        static object Load(string name)
        {
            string xaml;
            using (StreamReader r = new StreamReader(typeof(Theme).Assembly.GetManifestResourceStream(name), Encoding.UTF8)) xaml = r.ReadToEnd();
            for (int i = 0; i < Colors.Length; i += 2) xaml = xaml.Replace("$" + Colors[i] + "$", Colors[i + 1]);
            return XamlReader.Parse(xaml);
        }

        public static Color Solid { get { return Color.FromRgb(0x0B, 0x0C, 0x0D); } }

        // Barra de título da cor da janela. Chamar em OnSourceInitialized.
        public static void Frame(Window w)
        {
            IntPtr h = new WindowInteropHelper(w).Handle;
            int dark = 1, bar = 0x0D0C0B;
            DwmSetWindowAttribute(h, 20, ref dark, 4);
            DwmSetWindowAttribute(h, 35, ref bar, 4); // o Windows 10 não conhece este, e fica só com a barra escura
            w.Background = new SolidColorBrush(Solid);
        }

        // Eclipse com a coroa dourada, igual ao primeiro visual do overlay.
        public static Drawing.Icon Icon()
        {
            using (Drawing.Bitmap b = new Drawing.Bitmap(32, 32))
            {
                using (Drawing.Graphics g = Drawing.Graphics.FromImage(b))
                using (Drawing.Brush sun = new Drawing.SolidBrush(Drawing.Color.FromArgb(255, 200, 90)))
                using (Drawing.Brush glow = new Drawing.SolidBrush(Drawing.Color.FromArgb(70, 255, 150, 60)))
                using (Drawing.Brush moon = new Drawing.SolidBrush(Drawing.Color.FromArgb(16, 18, 26)))
                {
                    g.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    g.FillEllipse(glow, 0, 0, 31, 31);
                    g.FillEllipse(sun, 3, 3, 25, 25);
                    g.FillEllipse(moon, 7, 5, 20, 20);
                }
                return Drawing.Icon.FromHandle(b.GetHicon());
            }
        }

        static ImageSource windowIcon;
        public static ImageSource WindowIcon
        {
            get
            {
                if (windowIcon == null)
                    windowIcon = Imaging.CreateBitmapSourceFromHIcon(Icon().Handle, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                return windowIcon;
            }
        }

        // Menu do ícone perto do relógio, com cantos redondos e cores do tema.
        public static void Style(Forms.ToolStripDropDown menu)
        {
            menu.Renderer = new MenuRenderer();
            menu.BackColor = Drawing.Color.FromArgb(0x12, 0x14, 0x16);
            menu.ForeColor = Drawing.Color.White;
            menu.Font = new Drawing.Font("Segoe UI", 9.5f);
            int round = 2;
            DwmSetWindowAttribute(menu.Handle, 33, ref round, 4);
            foreach (Forms.ToolStripItem i in menu.Items)
            {
                i.Padding = new Forms.Padding(4, 5, 4, 5);
                Forms.ToolStripMenuItem m = i as Forms.ToolStripMenuItem;
                if (m != null && m.HasDropDownItems) Style(m.DropDown);
            }
        }

        class MenuRenderer : Forms.ToolStripProfessionalRenderer
        {
            readonly Drawing.Color hover, line, text;

            public MenuRenderer()
            {
                hover = Drawing.Color.FromArgb(0x27, 0x2B, 0x2E);
                line = Drawing.Color.FromArgb(0x2E, 0x33, 0x36);
                text = Drawing.Color.White;
            }

            protected override void OnRenderToolStripBackground(Forms.ToolStripRenderEventArgs e) { e.Graphics.Clear(e.ToolStrip.BackColor); }
            protected override void OnRenderToolStripBorder(Forms.ToolStripRenderEventArgs e) { }
            protected override void OnRenderImageMargin(Forms.ToolStripRenderEventArgs e) { }

            protected override void OnRenderMenuItemBackground(Forms.ToolStripItemRenderEventArgs e)
            {
                if (!e.Item.Selected || !e.Item.Enabled) return;
                Drawing.Rectangle r = new Drawing.Rectangle(4, 1, e.Item.Width - 9, e.Item.Height - 3);
                const int d = 8;
                using (Drawing.Drawing2D.GraphicsPath p = new Drawing.Drawing2D.GraphicsPath())
                using (Drawing.Brush b = new Drawing.SolidBrush(hover))
                {
                    p.AddArc(r.Left, r.Top, d, d, 180, 90);
                    p.AddArc(r.Right - d, r.Top, d, d, 270, 90);
                    p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
                    p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
                    p.CloseFigure();
                    e.Graphics.SmoothingMode = Drawing.Drawing2D.SmoothingMode.AntiAlias;
                    e.Graphics.FillPath(b, p);
                }
            }

            protected override void OnRenderSeparator(Forms.ToolStripSeparatorRenderEventArgs e)
            {
                using (Drawing.Pen p = new Drawing.Pen(line)) e.Graphics.DrawLine(p, 0, e.Item.Height / 2, e.Item.Width, e.Item.Height / 2);
            }

            protected override void OnRenderArrow(Forms.ToolStripArrowRenderEventArgs e) { e.ArrowColor = text; base.OnRenderArrow(e); }

            protected override void OnRenderItemCheck(Forms.ToolStripItemImageRenderEventArgs e)
            {
                using (Drawing.Font f = new Drawing.Font("Segoe Fluent Icons", 9f))
                    Forms.TextRenderer.DrawText(e.Graphics, "\uE73E", f, e.ImageRectangle, text,
                        Forms.TextFormatFlags.HorizontalCenter | Forms.TextFormatFlags.VerticalCenter | Forms.TextFormatFlags.NoPadding);
            }
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
    }
}
