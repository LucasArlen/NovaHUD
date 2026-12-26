using System; using System.IO; using System.Windows; using System.Windows.Controls; using System.Windows.Controls.Primitives; using System.Windows.Media; using System.Windows.Media.Imaging; using System.Windows.Threading; using NovaHud;
static class MenuTest {
  static int fails;
  static void Is(string n, object a, object b) { bool ok = a.Equals(b); if (!ok) fails++; Console.WriteLine((ok ? "ok    " : "FALHA ") + n + " = " + a + (ok ? "" : " (esperado " + b + ")")); }
  static void Pump(int ms) { DispatcherFrame f = new DispatcherFrame(); DispatcherTimer t = new DispatcherTimer(); t.Interval = TimeSpan.FromMilliseconds(ms); t.Tick += delegate { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
  static void Shot(MenuWindow w, string p) { Pump(250); FrameworkElement r = (FrameworkElement)w.Content; RenderTargetBitmap b = new RenderTargetBitmap((int)r.ActualWidth,(int)r.ActualHeight,96,96,PixelFormats.Pbgra32); DrawingVisual bk = new DrawingVisual(); using (DrawingContext q = bk.RenderOpen()) q.DrawRectangle(new SolidColorBrush(Theme.Solid), null, new Rect(0, 0, r.ActualWidth, r.ActualHeight)); b.Render(bk); b.Render(r); PngBitmapEncoder e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using (FileStream f = File.Create(p)) e.Save(f); }
  static void Pick(MenuWindow w, string panel, int tag) { foreach (RadioButton r in w.Get<Panel>(panel).Children) if ((string)r.Tag == tag.ToString()) r.IsChecked = true; }
  static void Click(ButtonBase b) { b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
  [STAThread] static int Main(string[] a) {
    Application app = new Application(); app.ShutdownMode = ShutdownMode.OnExplicitShutdown; Theme.Apply(app); string dir = a[0], ini = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NovaHud.ini"); File.Delete(ini); Settings.FilePath = ini;
    Settings c = Settings.Load(); int calls = 0; MenuWindow w = new MenuWindow(c, new Profiles(c), new System.Collections.Generic.List<System.Collections.Generic.KeyValuePair<string,string>>(), delegate { calls++; });
    w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -5000; w.Top = 0; w.Show();
    Is("abrir nao altera nada", calls, 0); Shot(w, dir + "\\menu1.png"); for (int g = 1; g < 4; g++) { Pick(w, "NavBox", g); Shot(w, dir + "\\pag" + g + ".png"); } Pick(w, "NavBox", 0);
    w.Get<Slider>("Scale").Value = 125; Is("escala", c.Scale, 1.25);
    w.Get<Slider>("Back").Value = 40; Is("fundo", c.Background, 0.4);
    w.Get<Slider>("Glow").Value = 50; Is("brilho", c.Glow, 0.5);
    w.Get<Slider>("Flare").Value = 150; Is("labaredas", c.Flare, 1.5);
    w.Get<Slider>("Gap").Value = 40; Is("distancia", c.Margin, 40);
    w.Get<Slider>("Temp").Value = 75; Is("temp", c.AlertTemp, 75);
    Pick(w, "FontBox", 1); Is("fonte", c.Font, "NVIDIA Sans"); Pick(w, "CornerBox", 2); Is("canto", c.Corner, 2); Pick(w, "Colors", 5); Is("cor", c.Accent, 5);
    w.Get<CheckBox>("Vram").IsChecked = false; Is("vram", c.Vram, false); w.Get<CheckBox>("Gpu").IsChecked = false; Is("gpu", c.Gpu, false); w.Get<CheckBox>("Gpu").IsChecked = true;
    w.Get<CheckBox>("Cpu").IsChecked = false; Is("cpu", c.Cpu, false); w.Get<CheckBox>("Ram").IsChecked = false; Is("ram", c.Ram, false); w.Get<CheckBox>("Ram").IsChecked = true;
    w.Get<CheckBox>("Graph").IsChecked = false; Is("grafico", c.Graph, false); w.Get<CheckBox>("Graph").IsChecked = true;
    w.Get<CheckBox>("OnlyGames").IsChecked = true; Is("so jogos", c.OnlyInGames, true); w.Get<CheckBox>("Alert").IsChecked = false; Is("alerta", c.Alert, false); w.Get<CheckBox>("Alert").IsChecked = true;
    Pick(w, "SimBox", 1); Pick(w, "SceneBox", 1); Shot(w, dir + "\\menu2.png");
    Pump(700); Settings l = Settings.Load();
    foreach (System.Reflection.FieldInfo f in typeof(Settings).GetFields()) if (!f.IsStatic) Is("salvo " + f.Name, f.GetValue(l), f.GetValue(c));
    Pick(w, "LookBox", 1); Is("classico", c.Eclipse, false); Pick(w, "SceneBox", 2); Shot(w, dir + "\\menu3.png");
    Click((ButtonBase)w.Get<Panel>("Presets").Children[3]); Is("estilo mantem classico", c.Look, 1); Is("supernova brilho", c.Glow, 1.0); Is("supernova mantem canto", c.Corner, 2);
    Pick(w, "SimBox", 2); Shot(w, dir + "\\menu4.png");
    Pick(w, "SimBox", 0); Pick(w, "SceneBox", 0); Click(w.Get<Button>("Reset"));
    for (int k = 2; k <= 4; k++) { Pick(w, "LookBox", k); Is("visual " + k, c.Look, k); if (k == 2) { Is("capsula vai ao centro", c.Corner, 4); Pick(w, "CornerBox", 5); } else Is("caixa vai ao canto", c.Corner, 3);
      Pump(700); Is("salvo visual " + k, Settings.Load().Look, k); Is("salvo lugar", Settings.Load().Corner, k == 2 ? 5 : 3); Shot(w, dir + "\\cap" + k + ".png"); }
    w.Get<CheckBox>("Tech").IsChecked = false; Is("tecnologias", c.Tech, false); Click((ButtonBase)w.Get<Panel>("Presets").Children[3]); Is("estilo mantem capsula", c.Look, 4);
    Pick(w, "LookBox", 1); Is("classico fica no canto", c.Corner, 3);
    string old = Path.Combine(dir, "antigo.ini"); File.WriteAllText(old, "canto=2\r\neclipse=0\r\n"); Settings o = Settings.Read(old); Is("ini antigo classico", o.Look, 1); Is("ini antigo canto", o.Corner, 2); File.WriteAllText(old, "eclipse=1\r\n"); Is("ini antigo eclipse", Settings.Read(old).Look, 2); File.WriteAllText(old, "canto=3\r\nvisual=0\r\n"); Is("eclipse vira capsula", Settings.Read(old).Look, 2); Is("eclipse embaixo", Settings.Read(old).Corner, 5); File.WriteAllText(old, "canto=1\r\nvisual=4\r\n"); Is("amd fica", Settings.Read(old).Look, 4); Settings pv = Settings.Read(old); pv.PosX = 23.5; pv.PosY = 61; string mv = Path.Combine(dir, "mover.ini"); pv.Write(mv, null); Settings pr = Settings.Read(mv); Is("eixo x salvo", pr.PosX, 23.5); Is("eixo y salvo", pr.PosY, 61.0); Is("sem lugar pronto", pr.Spot, -1); Is("mais proximo", pr.Corner, 3); pr.SetLook(2); Is("visual nao tira do lugar", pr.PosX, 23.5);
    for (int q = 0; q < 6; q++) { pr.Corner = q; Is("lugar pronto " + q, pr.Spot, q); }
    w.Get<Slider>("PosX").Value = 30; Is("controle x", c.PosX, 30.0); w.Get<Slider>("PosY").Value = 40; Is("controle y", c.PosY, 40.0); int on = 0; foreach (RadioButton rb in w.Get<Panel>("CornerBox").Children) if (rb.IsChecked == true) on++; Is("nenhum lugar marcado", on, 0);
    Pick(w, "NavBox", 1); Pump(500); Shot(w, dir + "\\mover.png"); Pick(w, "LookBox", 5); Is("retro", c.Look, 5); double bk = c.Background; Is("retro sem fundo", w.Get<Slider>("Back").Value, 0.0); w.Get<Slider>("Back").Value = 45; Is("fundo do retro", c.RetroBack, 0.45); Is("fundo dos outros igual", c.Background, bk); Pick(w, "LookBox", 1); Is("controle volta", w.Get<Slider>("Back").Value, Math.Round(bk * 100)); Pick(w, "LookBox", 5); Is("retro lembra", w.Get<Slider>("Back").Value, 45.0); Pump(700); Is("fundo retro salvo", Settings.Load().RetroBack, 0.45); Is("retro mantem x", c.PosX, 30.0); Pick(w, "NavBox", 0); Pump(500); Shot(w, dir + "\\retro.png");
    Pick(w, "CornerBox", 2); Is("canto volta x", w.Get<Slider>("PosX").Value, 100.0); Is("canto volta y", c.PosY, 100.0); Pump(300); Shot(w, dir + "\\canto.png"); Pick(w, "LookBox", 1);
    Is("coluna padrao", Settings.Read(old).Slim, false); Settings sl = Settings.Read(old); sl.Slim = true; Is("coluna conta no perfil", sl.SameAs(Settings.Read(old)), false); sl.Write(old, null); Is("coluna salva", Settings.Read(old).Slim, true); Is("amd canto", Settings.Read(old).Corner, 1); File.Delete(old);
    Click(w.Get<Button>("Reset")); foreach (System.Reflection.FieldInfo f in typeof(Settings).GetFields()) if (!f.IsStatic) Is("padrao " + f.Name, f.GetValue(c), f.GetValue(new Settings()));
    w.Close(); File.Delete(ini); Console.WriteLine("falhas: " + fails); return fails; }
}
