using System; using System.Threading; using NovaHud;
// Clicar de novo no programa mostra o menu do que já está aberto, em vez de trocar um pelo outro.
static class MenuCallTest {
  static int fails; static void Is(string n, object a, object b) { bool ok = Equals(a, b); if (!ok) fails++; Console.WriteLine((ok ? "ok    " : "FALHA ") + n + " = " + a); }
  static int Main() {
    MenuCall.Name = "NovaPulseTeste" + Guid.NewGuid().ToString("N"); int rung = 0; Is("ninguem aberto", MenuCall.Ring(0), false);
    using (new MenuCall(delegate { Interlocked.Increment(ref rung); })) { Is("toca", MenuCall.Ring(0), true); Thread.Sleep(300); Is("abriu o menu", rung, 1); MenuCall.Ring(0); Thread.Sleep(300); Is("toca de novo", rung, 2); }
    Is("fechado nao ouve", MenuCall.Ring(0), false);
    MenuCall late = null; new Thread(delegate() { Thread.Sleep(900); late = new MenuCall(delegate { Interlocked.Increment(ref rung); }); }).Start();
    Is("espera quem ainda esta abrindo", MenuCall.Ring(5000), true); Thread.Sleep(400); Is("abriu depois de esperar", rung, 3); late.Dispose();
    Console.WriteLine("falhas: " + fails); return fails; } }
