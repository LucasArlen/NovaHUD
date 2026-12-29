using System; using System.IO.MemoryMappedFiles; using System.Text; using System.Threading; using NovaHud;
// O menu rápido do Nova Orbit: cada toque faz uma coisa, e o estado volta certo.
static class RemoteTest {
  static int fails; static void Is(string n, object a, object b) { bool ok = Equals(a, b); if (!ok) fails++; Console.WriteLine((ok ? "ok    " : "FALHA ") + n + " = " + a); }
  static string Read() { using (MemoryMappedFile f = MemoryMappedFile.OpenExisting(Remote.Name + "Estado", MemoryMappedFileRights.Read)) using (MemoryMappedViewAccessor v = f.CreateViewAccessor(0, Remote.Size, MemoryMappedFileAccess.Read)) { byte[] b = new byte[v.ReadByte(0)]; v.ReadArray(1, b, 0, b.Length); return Encoding.ASCII.GetString(b); } }
  static void Ring(string what) { using (EventWaitHandle b = EventWaitHandle.OpenExisting(Remote.Name + what)) b.Set(); Thread.Sleep(80); }
  static int Main() {
    Remote.Name = "NovaPulseTeste" + Guid.NewGuid().ToString("N"); Settings c = new Settings(); string seen = "";
    using (Remote r = new Remote(delegate(string w) { seen = w; Remote.Apply(w, c); })) {
      r.Tell(Remote.Line(c, true)); Is("estado inicial", Read(), "ligado=1;visual=2;lugar=4;detalhes=0");
      foreach (string a in Remote.Actions) { Ring(a); Is("toque", seen, a); }
      Is("ida e volta nao muda o visual", c.Look, 2); Is("nem o lugar", c.Spot, 4); Is("detalhes ligou", c.Full, true);
      Ring("VisualSeguinte"); r.Tell(Remote.Line(c, false)); Is("estado novo", Read(), "ligado=0;visual=3;lugar=" + c.Spot + ";detalhes=1");
      bool refused = false; try { using (MemoryMappedFile f = MemoryMappedFile.OpenExisting(Remote.Name + "Estado", MemoryMappedFileRights.Write)) { } } catch (UnauthorizedAccessException) { refused = true; } Is("quem le nao escreve", refused, true);
      using (Remote two = new Remote(delegate { })) two.Tell("x"); Is("um segundo nao estraga", Read().StartsWith("ligado=0"), true);
    }
    bool gone = false; try { Read(); } catch (System.IO.FileNotFoundException) { gone = true; } Is("fechado, some", gone, true);
    Settings s = new Settings(); s.Corner = 0; for (int i = 0; i < 6; i++) s.NextCorner(1); Is("seis lugares dao a volta", s.Spot, 0); for (int i = 0; i < 6; i++) s.NextCorner(-1); Is("e para tras", s.Spot, 0);
    s.PosX = 20; s.PosY = 10; s.NextCorner(1); Is("movido a mao, primeiro encaixa", s.Spot, 0);
    for (int i = 0; i < 5; i++) s.NextLook(-1); Is("cinco visuais dao a volta", s.Look, 2);
    Console.WriteLine("falhas: " + fails); return fails; } }
