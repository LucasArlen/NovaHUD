using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace NovaHud
{
    // Janela do instalador. O NovaPulse.exe vai embutido neste programa.
    public class Setup : Window
    {
        readonly FrameworkElement root;
        bool done;

        public Setup()
        {
            Title = "Instalar o Nova Pulse";
            Icon = Theme.WindowIcon;
            Width = 560;
            SizeToContent = SizeToContent.Height;
            ResizeMode = ResizeMode.NoResize;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            root = Theme.LoadLayout("Setup.xaml");
            Content = root;
            bool old = File.Exists(Startup.OldExe), update = old || File.Exists(Startup.InstalledExe);
            Get<Image>("Logo").Source = Theme.WindowIcon;
            Get<TextBlock>("About").Text = "Versão " + Installer.Version + (old ? ". O NovaHud agora é Nova Pulse. Seus ajustes, perfis e sessões vêm junto." : update ? ". Seus ajustes e sessões são mantidos." : "");
            Get<Button>("Go").Content = update ? "Atualizar" : "Instalar";
            Get<CheckBox>("Boot").IsChecked = !update || Startup.Enabled || old && Startup.OldEnabled;
            Get<CheckBox>("Desktop").IsChecked = Installer.HasDesktopLink || Installer.HasOldDesktopLink;
            if (!CpuTemp.DriverMissing) Get<UIElement>("DriverRow").Visibility = Visibility.Collapsed;
            Get<Button>("Go").Click += delegate { if (done) Finish(); else Install(); };
        }

        public T Get<T>(string name) where T : class { return (T)root.FindName(name); }

        void Install()
        {
            bool boot = Get<CheckBox>("Boot").IsChecked == true, desktop = Get<CheckBox>("Desktop").IsChecked == true;
            Get<UIElement>("Options").IsEnabled = Get<Button>("Go").IsEnabled = false;
            Get<TextBlock>("State").Text = "Instalando...";
            ThreadPool.QueueUserWorkItem(delegate
            {
                string error;
                try
                {
                    Program.CloseOthers("NovaPulse");
                    Program.CloseOthers("NovaHud");
                    error = Installer.Install(Payload(), boot, desktop);
                }
                catch (System.ComponentModel.Win32Exception e) { error = e.Message; }
                catch (InvalidOperationException e) { error = e.Message; }
                Dispatcher.BeginInvoke(new Action(delegate { Show(error); }));
            });
        }

        void Show(string error)
        {
            done = error == null;
            Button go = Get<Button>("Go");
            go.IsEnabled = true;
            Get<UIElement>("Options").IsEnabled = !done;
            go.Content = done ? "Abrir o Nova Pulse" : "Tentar de novo";
            if (done && Get<CheckBox>("Driver").IsChecked == true) Installer.OpenSite(CpuTemp.DriverSite);
            Get<TextBlock>("State").Text = done ? "Pronto! O Nova Pulse está no menu Iniciar." : "Não consegui instalar. " + error;
        }

        void Finish()
        {
            ProcessStartInfo psi = new ProcessStartInfo(Startup.InstalledExe, "--menu");
            psi.UseShellExecute = false;
            Process.Start(psi).Dispose();
            Close();
        }

        public static byte[] Payload()
        {
            using (Stream s = typeof(Setup).Assembly.GetManifestResourceStream("NovaPulse.exe"))
            using (MemoryStream m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
        }

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);
            Theme.Frame(this);
        }

        [STAThread]
        public static void Main()
        {
            Application app = new Application();
            Theme.Apply(app);
            app.Run(new Setup());
        }
    }
}
