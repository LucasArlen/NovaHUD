using System; using System.Collections.Generic; using System.Threading; using NovaHud;
// Placas de outras marcas: contas com dados simulados e, no PC de verdade, a leitura do Windows contra a da NVIDIA.
static class GpuTest {
  static void Is(string n, object a, object b) { Console.WriteLine((a.Equals(b) ? "ok    " : "FALHA ") + n + " = " + a + (a.Equals(b) ? "" : " (esperado " + b + ")")); }
  static void Near(string n, double a, double b, double t) { Console.WriteLine((Math.Abs(a - b) <= t ? "ok    " : "FALHA ") + n + " = " + a.ToString("0.0") + " x " + b.ToString("0.0")); }
  static KeyValuePair<string, double> V(int pid, int eng, string type, double v) { return new KeyValuePair<string, double>("pid_" + pid + "_luid_0x00000000_0x0000D1A2_phys_0_eng_" + eng + "_engtype_" + type, v); }
  static void Main() {
    List<KeyValuePair<string, double>> l = new List<KeyValuePair<string, double>> { V(1, 0, "3D", 60), V(2, 0, "3D", 15), V(1, 1, "Compute_0", 30), V(3, 4, "VideoDecode", 99) };
    Is("motor mais usado", GpuAny.Busiest(l), 75.0); l.Add(V(4, 0, "3D", 80)); Is("nunca passa de 100", GpuAny.Busiest(l), 100.0); Is("sem dados", GpuAny.Busiest(new List<KeyValuePair<string, double>>()), 0.0);
    int[] log = new int[513]; Action<int, int> set = delegate(int k, int v) { log[1 + k * 2] = 1; log[2 + k * 2] = v; }; set(8, 61); set(23, 198); set(1, 2430); set(2, 2438); set(15, 0); set(14, 0);
    SensorData d = new SensorData(); GpuAny.Amd.Fill(log, d); Is("AMD temperatura", d.GpuTemp, 61.0); Is("AMD consumo do chip", d.GpuWatts, 198.0); Is("AMD clock", d.GpuMhz, 2430.0); Is("AMD memoria", d.GpuMemMhz, 2438.0); Is("AMD ventoinha parada", d.GpuFan, 0.0); set(73, 251); GpuAny.Amd.Fill(log, d); Is("AMD consumo da placa", d.GpuWatts, 251.0);
    d = new SensorData(); d.GpuTemp = 44; GpuAny.Amd.Fill(new int[513], d); Is("AMD sem sensor mantem o do Windows", d.GpuTemp, 44.0); Is("AMD sem ventoinha", d.GpuFan, -1.0);
    d.GpuTemp = 6553; d.GpuWatts = -4; d.GpuMhz = 1e9; d.GpuFanRpm = 65535; GpuAny.Clean(d); Is("descarta absurdo", d.GpuTemp + d.GpuWatts + d.GpuMhz + d.GpuFanRpm, 0.0);
    Is("nome AMD", GpuAny.Short("AMD Radeon RX 7800 XT"), "RX 7800 XT"); Is("nome integrada", GpuAny.Short("AMD Radeon(TM) Graphics"), "Radeon"); Is("nome Intel", GpuAny.Short("Intel(R) Arc(TM) B580 Graphics"), "Arc B580"); Is("nome UHD", GpuAny.Short("Intel(R) UHD Graphics 770"), "UHD 770");
    Is("CPU Intel", Sensors.ShortCpu("13th Gen Intel(R) Core(TM) i7-13700K"), "i7-13700K"); Is("CPU Intel antiga", Sensors.ShortCpu("Intel(R) Core(TM) i7-9700K CPU @ 3.60GHz"), "i7-9700K"); Is("CPU Ultra", Sensors.ShortCpu("Intel(R) Core(TM) Ultra 7 265K"), "Ultra 7 265K"); Is("CPU Ryzen", Sensors.ShortCpu("AMD Ryzen 7 5800X 8-Core Processor"), "Ryzen 7 5800X"); Is("CPU notebook", Sensors.ShortCpu("AMD Ryzen 7 7840HS w/ Radeon 780M Graphics"), "Ryzen 7 7840HS");
    Is("Intel 100-38", CpuTemp.ConvertIntel(100ul << 16, 0x88260000), 62.0); Is("Intel sem limite", CpuTemp.ConvertIntel(0, 0x88260000), 0.0);
    using (GpuAny g = new GpuAny()) using (Sensors s = new Sensors()) {
      if (!g.Ok) { Console.WriteLine("sem placa"); return; } g.Read(new SensorData()); Thread.Sleep(1100); SensorData w = new SensorData(), n = s.Read(); g.Read(w); Console.WriteLine("placa: " + g.Name + " uso " + w.GpuLoad.ToString("0"));
      if (n.GpuWatts <= 0 || n.GpuFan < 0) return; // sem NVIDIA não há com o que comparar
      Is("nome igual", g.Name, n.GpuName); Near("temperatura", w.GpuTemp, n.GpuTemp, 3); Near("clock", w.GpuMhz, n.GpuMhz, 150); Near("clock da memoria", w.GpuMemMhz, n.GpuMemMhz, 100); Near("VRAM", w.VramUsed, n.VramUsed, .5); Near("VRAM total", w.VramTotal, n.VramTotal, .6); }
  }
}
