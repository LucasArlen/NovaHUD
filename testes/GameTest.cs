using System; using System.Collections.Generic; using System.Diagnostics; using System.IO; using Microsoft.Win32; using NovaHud;
static class GameTest { static int fails; static void Is(string n, bool got, bool want) { if (got != want) { fails++; Console.WriteLine("FALHA " + n + " = " + got); } }
  static bool Path_(string p) { return GameDetector.InLibrary(p) || (!GameDetector.Excluded(p) && GameDetector.WindowsKnows(p)); }
  static void Main() {
    int n = 0, no = 0; using (RegistryKey r = Registry.CurrentUser.OpenSubKey(@"System\GameConfigStore\Children")) foreach (string k in r.GetSubKeyNames()) using (RegistryKey c = r.OpenSubKey(k)) { string p = c.GetValue("MatchedExeFullPath") as string; if (string.IsNullOrEmpty(p)) continue; n++; if (!Path_(p)) { no++; Console.WriteLine("  fora: " + p); } }
    Console.WriteLine("jogos da lista do Windows reconhecidos: " + (n - no) + " de " + n); Is("so o Aseprite fica fora", no == 1, true);
    foreach (string p in new string[] { @"C:\Program Files\Google\Chrome\Application\chrome.exe", @"C:\Users\x\AppData\Local\Discord\app-1\Discord.exe", @"C:\Windows\explorer.exe", @"C:\Windows\ImmersiveControlPanel\SystemSettings.exe", @"C:\Program Files (x86)\Steam\steam.exe", @"C:\Program Files (x86)\Steam\steamapps\common\wallpaper_engine\wallpaper64.exe", @"C:\Program Files\Epic Games\Launcher\Portal\Binaries\Win64\EpicGamesLauncher.exe", @"D:\x\swofty-launcher.exe", @"C:\Program Files\NVIDIA Corporation\NVIDIA App\CEF\NVIDIA App.exe" }) Is(p, Path_(p), false);
    foreach (string p in new string[] { @"E:\SteamLibrary\steamapps\common\Novo Jogo\jogo.exe", @"C:\XboxGames\Forza\Content\forza.exe", @"C:\Program Files\Epic Games\Alan\alan.exe" }) Is(p, Path_(p), true);
    GameDetector d = new GameDetector(); List<KeyValuePair<string, string>> none = new List<KeyValuePair<string, string>>(); int apps = 0;
    foreach (Process p in Process.GetProcesses()) if (p.MainWindowHandle != IntPtr.Zero) { apps++; bool g = d.IsGame((uint)p.Id, p.MainWindowHandle, none); Console.WriteLine("  agora: " + p.ProcessName + " -> " + (g ? "JOGO" : "nao e jogo")); }
    Console.WriteLine("falhas: " + fails); } }
