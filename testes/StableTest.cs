using System; using System.Collections.Generic; using System.Windows; using System.Windows.Media; using System.Windows.Media.Imaging; using NovaHud;
// O overlay não pode mudar de tamanho nem piscar durante o jogo.
static class StableTest {
  static int fails, checks;
  static void Is(string n, object a, object b) { checks++; if (Equals(a, b)) return; fails++; Console.WriteLine("FALHA " + n + " = " + a + " (esperado " + b + ")"); }
  static HudView Make(int look, bool slim, bool full) {
    HudView v = new HudView(); v.Config = new Settings(); v.Config.Look = look; v.Config.Slim = slim; v.Config.Full = full; v.Config.RetroBack = .5; v.Config.Font = "Bahnschrift"; v.Limit = "GPU";
    SensorData s = new SensorData(); s.HasGpu = true; s.GpuLoad = 91; s.GpuTemp = 66; s.GpuWatts = 88; s.GpuMhz = 2790; s.VramUsed = 8.2; s.VramTotal = 12; s.CpuLoad = 34; s.CpuTemp = 64; s.CpuWatts = 78; s.CoreLoad = 81; s.CpuGhz = 4.45; s.RamUsed = 18.4; s.RamTotal = 48; s.GpuFan = 46; s.GpuPower = 86; s.GpuMemMhz = 14001; s.GpuName = "RTX 5070"; s.CpuName = "Ryzen 7 5800X"; v.Sensors = s;
    GameInfo g = new GameInfo(); g.Api = "DX12"; g.Resolution = "3440×1440"; g.Hz = 165; g.Techs.Add("RT"); g.Techs.Add("FG"); v.Game = g; v.Frames = F(false); return v; }
  static FrameStats F(bool stutter) { FrameStats f = new FrameStats(); f.Fps = 144; f.FrameMs = 6.9; f.RealFps = 72; f.Low1 = 131; f.Low01 = 97; f.Latency = 21; f.Total = 5000; f.Recent = new double[180]; for (int i = 0; i < 180; i++) f.Recent[i] = stutter && i > 150 && i % 9 == 0 ? 60 : 6.9; return f; }
  static Size Measure(HudView v) { v.InvalidateMeasure(); v.Measure(new Size(5000, 5000)); return v.DesiredSize; }
  static string Pixels(HudView v) { Measure(v); v.Arrange(new Rect(v.DesiredSize)); v.InvalidateVisual(); v.UpdateLayout(); RenderTargetBitmap b = new RenderTargetBitmap((int)v.DesiredSize.Width, (int)v.DesiredSize.Height, 96, 96, PixelFormats.Pbgra32); b.Render(v); byte[] p = new byte[b.PixelWidth * b.PixelHeight * 4]; b.CopyPixels(p, b.PixelWidth * 4, 0); using (System.Security.Cryptography.SHA1 h = System.Security.Cryptography.SHA1.Create()) return BitConverter.ToString(h.ComputeHash(p)); }
  [STAThread] static int Main() {
    foreach (int look in new int[] { 1, 2, 3, 4, 5 }) foreach (bool slim in new bool[] { false, true }) foreach (bool full in new bool[] { false, true }) {
      if (slim && (look == 2 || look == 5)) continue; string n = "visual " + look + (slim ? " coluna" : "") + (full ? " completo" : "") + ": ";
      HudView v = Make(look, slim, full); Size z = Measure(v);
      foreach (string l in new string[] { "", "CPU ou jogo", "limite FPS" }) { v.Limit = l; Is(n + "gargalo '" + l + "'", Measure(v), z); } v.Limit = "GPU";
      foreach (double l in new double[] { 0, 5, 140 }) { v.Frames.Latency = l; Is(n + "latencia " + l, Measure(v), z); } v.Frames.Latency = 21; v.Frames.Low01 = 0; Is(n + "sem 0,1%", Measure(v), z); v.Frames = F(false);
      foreach (double k in new double[] { 5, 99, 100 }) { SensorData s = v.Sensors; s.GpuLoad = s.CpuLoad = s.CoreLoad = s.GpuFan = s.GpuPower = s.GpuTemp = s.CpuTemp = k; s.GpuWatts = s.CpuWatts = k * 3; s.GpuMhz = 200 + k * 30; Is(n + "numeros " + k, Measure(v), z); }
      foreach (double fps in new double[] { 9, 60, 240 }) { v.Frames.Fps = v.Frames.Low1 = fps; v.Frames.RealFps = fps > 60 ? 120 : 0; Is(n + "fps " + fps, Measure(v), z); }
      // Com o aviso ligado, só troca o texto; desligado, a imagem é idêntica.
      v = Make(look, slim, full); string calm = Pixels(v);
      foreach (Cause c in Cause.All) { v.Config.Why = true; v.Cause = c; Is(n + "tamanho com a causa " + c.Short, Measure(v), z); v.Config.Why = false; Is(n + "imagem com a causa " + c.Short, Pixels(v), calm); }
      v.Cause = null; v.Config.Graph = false; calm = Pixels(v); v.Frames = F(true); Is(n + "borda numa travada", Pixels(v), calm);
      // No limite de temperatura, 1 grau para lá e para cá não troca a cor. A borda sobe com o grau, então fica fora.
      v = Make(look, slim, full); v.Config.AlertTemp = 80; v.Config.Background = v.Config.RetroBack = 0; v.Config.Accent = 1; v.Sensors.GpuTemp = 83; Pixels(v); v.Sensors.GpuTemp = 82; string stay = Pixels(v); HudView w = Make(look, slim, full); w.Config.AlertTemp = 80; w.Config.Background = w.Config.RetroBack = 0; w.Config.Accent = 1; w.Sensors.GpuTemp = 82; Is(n + "nao aceso a 82", Pixels(w) == stay, false); v.Sensors.GpuTemp = 80; Pixels(v); v.Sensors.GpuTemp = 82; Is(n + "apagado volta ao normal", Pixels(v), Pixels(w));
    }
    // Carregamento: sem quadros novos, o jogo na frente mantém os números; outro programa não os herda.
    SteadyFrames s1 = new SteadyFrames(); FrameStats a1 = F(false), b1 = F(true); bool g1 = true; Is("jogo medido", s1.Next(7, a1, ref g1), a1);
    for (int i = 0; i < 3; i++) { g1 = false; Is("carregando mantem os numeros", s1.Next(7, null, ref g1), a1); Is("carregando continua jogo", g1, true); }
    g1 = true; Is("volta a medir", s1.Next(7, b1, ref g1), b1); g1 = false; Is("outro programa sem quadros", s1.Next(9, null, ref g1), null); Is("outro programa nao vira jogo", g1, false);
    g1 = false; Is("navegador medido", s1.Next(9, a1, ref g1), a1); g1 = false; Is("navegador parado nao segura", s1.Next(9, null, ref g1), null); g1 = false; Is("volta ao jogo carregando", s1.Next(7, null, ref g1), b1); g1 = false; Is("nada na frente", s1.Next(0, null, ref g1), null); Is("nada nao e jogo", g1, false);
    // Jogo e launcher disputando a frente a cada 100 ms: não aparece nenhuma vez. Firme por 1 s, aparece e fica.
    Settled q = new Settled(); int shows = 0; for (int i = 0; i < 80; i++) if (q.Next(i % 2 == 0, i * 100)) shows++; Is("disputa na abertura nao pisca", shows, 0);
    for (int i = 0; i < 80; i++) if (q.Next(i % 9 != 0, 8000 + i * 100)) shows++; Is("disputa mais lenta nao pisca", shows, 0);
    q.Next(false, 20000); Is("acabou de chegar", q.Next(true, 20100), false); Is("firme", q.Next(true, 21100), true); Is("continua", q.Next(true, 21200), true); Is("saiu some na hora", q.Next(false, 21300), false); Is("voltou espera", q.Next(true, 21400), false);
    Console.WriteLine(checks + " conferencias, falhas: " + fails); return fails; }
}
