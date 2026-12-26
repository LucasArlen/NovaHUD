using System; using System.Collections.Generic; using System.IO; using System.Windows; using System.Windows.Controls; using System.Windows.Media; using System.Windows.Media.Imaging; using System.Windows.Threading; using NovaHud;
static class SessionTest {
  static int fails;
  static void Near(string n, double a, double b, double tol) { bool ok = Math.Abs(a - b) <= tol; if (!ok) fails++; Console.WriteLine((ok ? "ok    " : "FALHA ") + n + " = " + a.ToString("0.###") + (ok ? "" : " (esperado " + b + ")")); }
  static void Pump(int ms) { DispatcherFrame f = new DispatcherFrame(); DispatcherTimer t = new DispatcherTimer(); t.Interval = TimeSpan.FromMilliseconds(ms); t.Tick += delegate { t.Stop(); f.Continue = false; }; t.Start(); Dispatcher.PushFrame(f); }
  static void Shot(Window w, string p) { Pump(250); FrameworkElement r = (FrameworkElement)w.Content; RenderTargetBitmap b = new RenderTargetBitmap((int)r.ActualWidth,(int)r.ActualHeight,96,96,PixelFormats.Pbgra32); DrawingVisual bk = new DrawingVisual(); using (DrawingContext q = bk.RenderOpen()) q.DrawRectangle(new SolidColorBrush(Theme.Solid), null, new Rect(0, 0, r.ActualWidth, r.ActualHeight)); b.Render(bk); b.Render(r); PngBitmapEncoder e = new PngBitmapEncoder(); e.Frames.Add(BitmapFrame.Create(b)); using (FileStream f = File.Create(p)) e.Save(f); }
  static List<double> L(int n, double ms) { List<double> l = new List<double>(); for (int i = 0; i < n; i++) l.Add(ms); return l; }
  static Session Fake(string exe, string name, string note, DateTime at, double fps, int per, double spike, double temp, double vram) {
    SessionBuilder b = new SessionBuilder(exe, name, at); Random r = new Random((int)fps); double ms = 1000 / fps; List<double> l = new List<double>();
    for (int i = 0; i < fps * 1500; i++) l.Add(r.Next(per) == 0 ? spike * (0.5 + r.NextDouble()) : ms * (0.95 + 0.1 * r.NextDouble()));
    b.AddFrames(l, ms); SensorData d = new SensorData(); d.GpuLoad = 88; d.GpuTemp = temp; d.VramUsed = vram; d.CpuLoad = 31; d.RamUsed = 17.2; b.AddSensors(d); Session s = b.Finish(); s.Note = note; if (s.Stutters > 5) { s.Causes[0] = 4; s.Causes[2] = s.Stutters - 24; s.Causes[5] = 14; s.Causes[8] = 6; } return s; }
  [STAThread] static int Main(string[] a) {
    // 99 quadros de 10 ms + 1 de 50 ms, 100 vezes: medias calculaveis a mao
    SessionBuilder b = new SessionBuilder("x", "X", DateTime.Now); for (int i = 0; i < 100; i++) { b.AddFrames(L(99, 10), 10); b.AddFrames(L(1, 50), 10); }
    SensorData d = new SensorData(); d.GpuLoad = 40; d.GpuTemp = 60; b.AddSensors(d); d.GpuLoad = 80; d.GpuTemp = 71; b.AddSensors(d);
    Session s = b.Finish(); Near("segundos", s.Seconds, 104, .01); Near("fps medio", s.AvgFps, 10000 / 104.0, .01); Near("1% low", s.Low1, 20, .05); Near("travadas", s.Stutters, 100, 0); Near("pior", s.WorstMs, 50, 0); Near("temp max", s.MaxTemp, 71, 0); Near("gpu media", s.AvgGpu, 60, 0); Near("por minuto", s.StuttersPerMinute, 100 * 60 / 104.0, .01);
    b = new SessionBuilder("x", "X", DateTime.Now); b.AddFrames(L(500, 10), 10); b.AddFrames(L(5, 60), 10); b.AddFrames(L(500, 10), 10); b.AddFrames(L(1, 5000), 10); b.AddFrames(L(100, 15), 10); s = b.Finish();
    Near("sequencia lenta = 1 travada", s.Stutters, 1, 0); Near("carregamento de 5 s ignorado", s.WorstMs, 60, 0); Near("tempo sem carregamento", s.Seconds, 11.8, .01);
    string sd = Path.Combine(a[0], "sess_teste"); Directory.CreateDirectory(sd); string file = Path.Combine(sd, "sessoes.txt"); File.Delete(file); Settings.FilePath = Path.Combine(sd, "NovaHud.ini"); SessionStore st = new SessionStore();
    st.Add(Fake("elden", "Elden Ring", "sem mods", new DateTime(2026,12,24,20,10,0), 118, 9000, 40, 71, 7.4)); st.Add(Fake("silk", "Hollow Knight Silksong", "", new DateTime(2026,12,25,14,2,0), 164, 90000, 30, 66, 5.3)); st.Add(Fake("elden", "Elden Ring", "com mods\tlinha", new DateTime(2026,12,25,21,40,0), 97, 2500, 70, 77, 11.2));
    SessionStore l = new SessionStore(); Near("recarregadas", l.Items.Count, 3, 0); Near("fps salvo", l.Items[0].AvgFps, st.Items[0].AvgFps, .001); Near("causa salva", l.Items[0].Causes[5], 14, 0); string[] old = File.ReadAllLines(file); File.WriteAllText(file, old[0].Substring(0, old[0].LastIndexOf((char)9))); Near("le formato antigo", new SessionStore().Items.Count, 1, 0); File.WriteAllLines(file, old); Near("trechos salvos", l.Items[0].Slices.Length, 180, 0); Near("tab na anotacao", l.Items[0].Note == "com mods linha" ? 1 : 0, 1, 0);
    l.Items[0].Note = "com mods"; l.Save();
    Application app = new Application(); app.ShutdownMode = ShutdownMode.OnExplicitShutdown; Theme.Apply(app);
    SessionWindow w = new SessionWindow(l, new Settings()); w.ShowActivated = false; w.WindowStartupLocation = WindowStartupLocation.Manual; w.Left = -5000; w.Top = 0; w.Show(); Shot(w, a[0] + "\\sess1.png");
    w.Show(l.Items[1]); Shot(w, a[0] + "\\sess2.png"); w.Remove(); Near("apagou uma", new SessionStore().Items.Count, 2, 0); w.Remove(); w.Remove(); Shot(w, a[0] + "\\sess3.png"); w.Close();
    File.Delete(file); Console.WriteLine("falhas: " + fails); return fails; }
}
