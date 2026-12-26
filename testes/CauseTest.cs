using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using NovaHud;
static class CauseTest {
  static int fails; static readonly long F = Stopwatch.Frequency;
  delegate void Mod(ref Snapshot s);
  static Snapshot Base(long t) { Snapshot s = new Snapshot(); s.Time = t; s.HasGpu = true; s.GpuLoad = 98; s.VramUsed = .6; s.RamFree = .5; s.CpuTotal = 4; s.GameCpu = 2.5; s.GameReadMb = .5; return s; }
  static Cause Run(int count, Mod always, Mod at) {
    Diagnoser d = new Diagnoser(0); long t0 = 1000 * F; long st = t0 + (long)(F * .1 * (count - 5)) ;
    for (int i = 0; i < count; i++) { Snapshot s = Base(t0 + (long)(F * .1 * i)); if (always != null) always(ref s); if (at != null && Math.Abs(s.Time - st) <= F * .11) at(ref s); d.Add(s); }
    return d.Classify(st - F / 20, st); }
  static void Is(string n, Cause c, Cause e) { bool ok = c == e; if (!ok) fails++; Console.WriteLine((ok ? "ok    " : "FALHA ") + n + " -> " + c.Name + (ok ? "" : " (esperado " + e.Name + ")")); }
  static int Main(string[] a) {
    int n = Environment.ProcessorCount;
    Is("GPU sempre no maximo", Run(100, null, null), Cause.Gpu);
    Is("GPU caiu na travada", Run(100, null, delegate(ref Snapshot s) { s.GpuLoad = 60; }), Cause.Cpu);
    Is("jogo leve, GPU folgada", Run(100, delegate(ref Snapshot s) { s.GpuLoad = 40; }, null), Cause.Cpu);
    Is("VRAM 97%", Run(100, delegate(ref Snapshot s) { s.VramUsed = .97; }, null), Cause.Vram);
    Is("RAM 2% livre", Run(100, delegate(ref Snapshot s) { s.RamFree = .02; }, null), Cause.Ram);
    Is("clock reduzido", Run(100, null, delegate(ref Snapshot s) { s.Throttled = true; }), Cause.Throttle);
    Is("leitura de 40 MB", Run(100, null, delegate(ref Snapshot s) { s.GameReadMb = 40; }), Cause.Disk);
    Is("jogo que sempre le muito nao acusa disco", Run(100, delegate(ref Snapshot s) { s.GameReadMb = 10; }, null), Cause.Gpu);
    Is("jogo usa 8 nucleos de repente", Run(100, null, delegate(ref Snapshot s) { s.GameCpu = 8; s.CpuTotal = 10; }), Cause.Burst);
    Is("jogo que sempre usa 8 nucleos", Run(100, delegate(ref Snapshot s) { s.GameCpu = 8; s.CpuTotal = 10; }, null), Cause.Gpu);
    Is("CPU 100% por outro programa", Run(100, null, delegate(ref Snapshot s) { s.CpuTotal = n; s.GameCpu = 2; }), Cause.Other);
    Is("poucas amostras", Run(8, null, null), Cause.Unknown);
    Is("sem GPU NVIDIA", Run(100, delegate(ref Snapshot s) { s.HasGpu = false; s.GpuLoad = 0; }, null), Cause.Unknown);
    Console.WriteLine("falhas: " + fails); return fails; }
}
