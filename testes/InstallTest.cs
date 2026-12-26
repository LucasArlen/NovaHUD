using System; using System.IO; using System.Text; using System.Windows; using System.Windows.Controls; using System.Windows.Media; using System.Windows.Media.Imaging; using Microsoft.Win32; using NovaHud;
// Instala e remove de mentira: pasta, registro e atalhos de teste, sem tocar na instalação de verdade.
static class InstallTest {
  static void Is(string n, object a, object b) { bool ok = Equals(a, b); Console.WriteLine((ok ? "ok    " : "FALHA ") + n + " = " + a + (ok ? "" : " (esperado " + b + ")")); }
  [STAThread] static void Main(string[] a) {
    string dir = Path.Combine(a[0], "instalar " + Guid.NewGuid().ToString("N")), key = @"Software\NovaHudTeste"; Directory.CreateDirectory(dir + "\\menu"); Directory.CreateDirectory(dir + "\\mesa");
    Startup.Folder = dir + "\\Nova Hud"; Startup.TaskName = "NovaHudTeste" + Guid.NewGuid().ToString("N"); Installer.Root = Registry.CurrentUser.CreateSubKey(key); Installer.MenuFolder = dir + "\\menu"; Installer.DesktopFolder = dir + "\\mesa";
    string un = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\NovaHud", exe = Startup.InstalledExe, ini = Startup.InstalledIni, prof = Path.Combine(Startup.Folder, "perfis"); byte[] p1 = Encoding.ASCII.GetBytes("versao 1"), p2 = Encoding.ASCII.GetBytes("versao 22");
    try {
      Is("instalar", Installer.Install(p1, false, true), null); Is("programa", File.ReadAllText(exe), "versao 1"); Is("menu iniciar", File.Exists(dir + "\\menu\\NovaHud.lnk"), true); Is("area de trabalho", Installer.HasDesktopLink, true);
      using (RegistryKey k = Installer.Root.OpenSubKey(un)) { Is("desinstalar por", k.GetValue("UninstallString"), "\"" + exe + "\" --desinstalar"); Is("versao", k.GetValue("DisplayVersion"), Installer.Version); }
      File.WriteAllText(ini, "x"); Directory.CreateDirectory(prof); File.WriteAllText(prof + "\\jogo.ini", "x"); File.WriteAllText(Startup.Folder + "\\foto.txt", "do usuario");
      Is("atualizar", Installer.Install(p2, false, false), null); Is("programa novo", File.ReadAllText(exe), "versao 22"); Is("configuracao fica", File.ReadAllText(ini), "x"); Is("tira da area de trabalho", Installer.HasDesktopLink, false);
      Is("remover so o programa", Installer.Uninstall(false), null); Is("configuracao continua", File.Exists(ini), true); Is("registro limpo", Installer.Root.OpenSubKey(un), null); Is("menu limpo", File.Exists(dir + "\\menu\\NovaHud.lnk"), false);
      Is("remover tudo", Installer.Uninstall(true), null); Is("configuracao sai", File.Exists(ini), false); Is("perfis saem", Directory.Exists(prof), false); Is("arquivo alheio fica", File.Exists(Startup.Folder + "\\foto.txt"), true);
      Installer.DeleteProgramLater(); System.Threading.Thread.Sleep(5000); Is("programa sai depois", File.Exists(exe), false); Is("pasta com arquivo alheio fica", Directory.Exists(Startup.Folder), true);
      File.Delete(Startup.Folder + "\\foto.txt"); Installer.DeleteProgramLater(); System.Threading.Thread.Sleep(5000); Is("pasta vazia sai", Directory.Exists(Startup.Folder), false);
      // A mensagem final pode ficar aberta por mais tempo que a primeira tentativa: um programa em uso só sai depois de fechar.
      Directory.CreateDirectory(Startup.Folder); File.Copy(Path.Combine(Environment.SystemDirectory, "ping.exe"), exe); System.Diagnostics.ProcessStartInfo o = new System.Diagnostics.ProcessStartInfo(exe, "-n 9 127.0.0.1"); o.UseShellExecute = false; o.CreateNoWindow = true; o.RedirectStandardOutput = true;
      using (System.Diagnostics.Process open = System.Diagnostics.Process.Start(o)) { Installer.DeleteProgramLater(); System.Threading.Thread.Sleep(5000); Is("aberto ainda fica", File.Exists(exe), true); open.WaitForExit(); }
      System.Threading.Thread.Sleep(4000); Is("sai depois de fechar", Directory.Exists(Startup.Folder), false);
    } finally { Installer.Root.Dispose(); Registry.CurrentUser.DeleteSubKeyTree(key, false); Directory.Delete(dir, true); }
    Application app = new Application(); Theme.Apply(app); Setup w = new Setup(); w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -5000; w.Show(); w.UpdateLayout(); Is("botao", w.Get<Button>("Go").Content, "Instalar"); Is("PawnIO e opcional", w.Get<CheckBox>("Driver").IsChecked, false); w.Get<UIElement>("DriverRow").Visibility = Visibility.Visible; w.UpdateLayout(); Is("inicio marcado", w.Get<CheckBox>("Boot").IsChecked, true);
    FrameworkElement r = (FrameworkElement)w.Content; RenderTargetBitmap b = new RenderTargetBitmap((int)r.ActualWidth + 48, (int)r.ActualHeight + 44, 96, 96, PixelFormats.Pbgra32); DrawingVisual bk = new DrawingVisual(); using (DrawingContext q = bk.RenderOpen()) q.DrawRectangle(new SolidColorBrush(Theme.Solid), null, new Rect(0, 0, 2000, 2000)); b.Render(bk); b.Render(r); PngBitmapEncoder e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using (FileStream f = File.Create(Path.Combine(a[0], "instalador.png"))) e.Save(f); w.Close();
  }
}
