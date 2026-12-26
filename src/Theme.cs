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
        public static bool Light { get; private set; }
        internal static bool? ForceLight = null; // para testar o outro tema
        static Color accent;

        // Chamado antes de abrir cada janela, para seguir o que estiver escolhido no Windows.
        public static void Apply(Application app)
        {
            object v = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "AppsUseLightTheme", 1);
            Light = ForceLight ?? (!(v is int) || (int)v != 0);
            // A paleta tem 8 cores RGBA, da mais clara para a mais escura; a 4ª é a escolhida pelo usuário.
            byte[] p = Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", "AccentPalette", null) as byte[];
            int i = Light ? 16 : 4;
            accent = p != null && p.Length >= 32 ? Color.FromRgb(p[i], p[i + 1], p[i + 2])
                : Light ? Color.FromRgb(0x00, 0x5F, 0xB8) : Color.FromRgb(0x60, 0xCD, 0xFF);
            app.Resources = (ResourceDictionary)Load("Theme.xaml");
        }

        // Cores do WinUI 3: nome, escuro, claro.
        static readonly string[] Colors = {
            "Text", "#FFFFFFFF", "#E4000000", "Text2", "#C5FFFFFF", "#9E000000",
            "Card", "#0DFFFFFF", "#B3FFFFFF", "CardLine", "#19000000", "#0F000000", "Divider", "#15FFFFFF", "#0F000000",
            "Control", "#0FFFFFFF", "#B3FFFFFF", "ControlHover", "#18FFFFFF", "#F0FFFFFF", "ControlDown", "#08FFFFFF", "#4DF9F9F9",
            "ControlLine", "#18FFFFFF", "#1F000000", "Strong", "#8BFFFFFF", "#72000000", "Subtle", "#0FFFFFFF", "#0A000000",
            "Popup", "#FF2C2C2C", "#FFFCFCFC", "PopupLine", "#FF3D3D3D", "#FFDADADA", "Knob", "#FF454545", "#FFFFFFFF",
            "Good", "#FF6CCB5F", "#FF0F7B0F", "Bad", "#FFFF99A4", "#FFC42B1C" };

        public static FrameworkElement LoadLayout(string name) { return (FrameworkElement)Load(name); }

        static object Load(string name)
        {
            string xaml;
            using (StreamReader r = new StreamReader(typeof(Theme).Assembly.GetManifestResourceStream(name), Encoding.UTF8)) xaml = r.ReadToEnd();
            for (int i = 0; i < Colors.Length; i += 3) xaml = xaml.Replace("$" + Colors[i] + "$", Colors[i + (Light ? 2 : 1)]);
            // Texto preto ou branco sobre o destaque, o que contrastar mais.
            double lum = 0.2126 * Linear(accent.R) + 0.7152 * Linear(accent.G) + 0.0722 * Linear(accent.B);
            xaml = xaml.Replace("$Accent$", accent.ToString()).Replace("$OnAccent$", lum > 0.179 ? "#FF000000" : "#FFFFFFFF");
            return XamlReader.Parse(xaml);
        }

        static double Linear(byte c)
        {
            double v = c / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        public static Color Solid { get { return Light ? Color.FromRgb(0xF3, 0xF3, 0xF3) : Color.FromRgb(0x20, 0x20, 0x20); } }

        // Barra de título do tema e fundo Mica. Chamar em OnSourceInitialized.
        public static void Frame(Window w)
        {
            IntPtr h = new WindowInteropHelper(w).Handle;
            int dark = Light ? 0 : 1, mica = 2;
            DwmSetWindowAttribute(h, 20, ref dark, 4);
            w.Background = new SolidColorBrush(Solid);
            Margins all = new Margins();
            all.L = all.R = all.T = all.B = -1;
            // Windows sem Mica recusa o atributo e fica com a cor sólida.
            if (DwmSetWindowAttribute(h, 38, ref mica, 4) != 0 || DwmExtendFrameIntoClientArea(h, ref all) != 0) return;
            HwndSource.FromHwnd(h).CompositionTarget.BackgroundColor = System.Windows.Media.Colors.Transparent;
            w.Background = Brushes.Transparent;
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
            menu.Renderer = new MenuRenderer(Light);
            menu.BackColor = Light ? Drawing.Color.FromArgb(0xF9, 0xF9, 0xF9) : Drawing.Color.FromArgb(0x2C, 0x2C, 0x2C);
            menu.ForeColor = Light ? Drawing.Color.FromArgb(0x1A, 0x1A, 0x1A) : Drawing.Color.White;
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

            public MenuRenderer(bool light)
            {
                hover = light ? Drawing.Color.FromArgb(0xEB, 0xEB, 0xEB) : Drawing.Color.FromArgb(0x3A, 0x3A, 0x3A);
                line = light ? Drawing.Color.FromArgb(0xE0, 0xE0, 0xE0) : Drawing.Color.FromArgb(0x44, 0x44, 0x44);
                text = light ? Drawing.Color.FromArgb(0x1A, 0x1A, 0x1A) : Drawing.Color.White;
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

        [StructLayout(LayoutKind.Sequential)] struct Margins { public int L, R, T, B; }
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref Margins m);
    }
}
