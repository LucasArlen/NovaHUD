using System; using System.Collections.Generic; using System.IO; using System.Windows; using System.Windows.Controls; using System.Windows.Controls.Primitives; using System.Windows.Media; using System.Windows.Media.Imaging; using System.Windows.Threading; using NovaHud;
static class ProfileTest {
  static int fails;
  static void Is(string n, object a, object b) { bool ok = a.Equals(b); if (!ok) fails++; Console.WriteLine((ok ? "ok    " : "FALHA ") + n + " = " + a + (ok ? "" : " (esperado " + b + ")")); }
  static void Pump(int ms) { DispatcherFrame f = new DispatcherFrame(); DispatcherTimer t = new DispatcherTimer(); t.Interval = TimeSpan.FromMilliseconds(ms); t.Tick += delegate { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
  static void Shot(Window w, string p) { Pump(250); FrameworkElement r = (FrameworkElement)w.Content; RenderTargetBitmap b = new RenderTargetBitmap((int)r.ActualWidth,(int)r.ActualHeight,96,96,PixelFormats.Pbgra32); DrawingVisual bk = new DrawingVisual(); using (DrawingContext q = bk.RenderOpen()) q.DrawRectangle(new SolidColorBrush(Theme.Solid), null, new Rect(0, 0, r.ActualWidth, r.ActualHeight)); b.Render(bk); b.Render(r); PngBitmapEncoder e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using (FileStream f = File.Create(p)) e.Save(f); }
  static void Click(ButtonBase b) { b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
  static void Scope(MenuWindow w, string exe) { ComboBox q = w.Get<ComboBox>("ScopeBox"); foreach (ComboBoxItem r in q.Items) if ((string)r.Tag == exe) q.SelectedItem = r; }
  [STAThread] static int Main(string[] a) {
    string dir = Path.Combine(a[0], "perfil_teste"); if (Directory.Exists(dir)) Directory.Delete(dir, true); Directory.CreateDirectory(dir); Settings.FilePath = Path.Combine(dir, "NovaPulse.ini");
    Application app = new Application(); app.ShutdownMode = ShutdownMode.OnExplicitShutdown; Theme.Apply(app);
    Settings c = Settings.Load(); Profiles p = new Profiles(c); List<KeyValuePair<string,string>> games = new List<KeyValuePair<string,string>>(); games.Add(new KeyValuePair<string,string>("silk", "Hollow Knight Silksong")); games.Add(new KeyValuePair<string,string>("elden", "Elden Ring"));
    MenuWindow w = new MenuWindow(c, p, games, delegate { }); w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -5000; w.Top = 0; w.Show();
    w.Get<Slider>("Scale").Value = 125; Shot(w, a[0] + "\\prof1.png");
    Scope(w, "silk"); Is("herda o geral", c.Scale, 1.25); Pump(700); Is("so olhar nao cria perfil", p.Has("silk"), false);
    w.Get<CheckBox>("OnlyGames").IsChecked = true; Pump(700); Is("opcao geral nao cria perfil", p.Has("silk"), false);
    w.Get<Slider>("Back").Value = 30; Scope(w, "elden"); Is("trocar logo depois salva", p.Has("silk"), true); Is("outro jogo segue o geral", c.Background, 0.6); Is("opcao geral vale em todos", c.OnlyInGames, true);
    w.Get<Slider>("Glow").Value = 100; Pump(700); Is("perfil elden", p.Has("elden"), true);
    Scope(w, ""); Is("geral intacto fundo", c.Background, 0.6); Is("geral intacto brilho", c.Glow, 0.0); w.Get<Slider>("Scale").Value = 150;
    Scope(w, "silk"); Is("perfil silk fundo", c.Background, 0.3); Is("perfil silk mantem tamanho", c.Scale, 1.25); Shot(w, a[0] + "\\prof2.png"); w.Close();
    c = Settings.Load(); p = new Profiles(c); Is("reaberto geral", c.Scale, 1.5); Is("segue silk", p.Follow("silk"), true); Is("silk fundo", c.Background, 0.3); Is("mesmo jogo nao reaplica", p.Follow("SILK"), false);
    Is("jogo sem perfil volta ao geral", p.Follow("outro"), true); Is("geral", c.Background, 0.6); Is("ativo", p.Active, ""); c.Corner = 1; p.Save(); Is("atalho em jogo sem perfil nao cria", p.Has("outro"), false);
    p.Follow("elden"); Is("canto do perfil", c.Corner, 4); p.ResetActive(); Is("restaurar mantem opcao geral", c.OnlyInGames, true); Is("restaurar perfil", c.Glow, 0.0);
    foreach (KeyValuePair<string,string> kv in p.All) if (kv.Key == "silk") Is("nome salvo", kv.Value, "Hollow Knight Silksong");
    p.Delete("elden"); Is("apagado", p.Has("elden"), false); Is("volta ao geral", c.Corner, 1); Is("arquivo apagado", File.Exists(Path.Combine(dir, "perfis\\elden.ini")), false);
    Directory.Delete(dir, true); Console.WriteLine("falhas: " + fails); return fails; }
}
