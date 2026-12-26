using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("NovaHud")]
[assembly: AssemblyProduct("NovaHud")]
[assembly: AssemblyVersion("1.0.1.0")]

namespace NovaHud
{
    // Instala e remove o programa: pasta, atalhos, início com o Windows e a entrada em "Aplicativos instalados".
    public static class Installer
    {
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\NovaHud";
        // Os testes trocam estes três para não tocar no sistema.
        public static RegistryKey Root = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64);
        public static string MenuFolder = Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms);
        public static string DesktopFolder = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);

        public const string Site = "https://github.com/LucasArlen/NovaHUD";
        public static string Version { get { return typeof(Installer).Assembly.GetName().Version.ToString(3); } }

        static string MenuLink { get { return Path.Combine(MenuFolder, "NovaHud.lnk"); } }
        static string DesktopLink { get { return Path.Combine(DesktopFolder, "NovaHud.lnk"); } }
        public static bool HasDesktopLink { get { return File.Exists(DesktopLink); } }

        // Pelo Explorer, para o navegador não abrir como administrador.
        public static void OpenSite(string url) { Process.Start("explorer.exe", url).Dispose(); }

        // Devolve null se deu certo, ou a mensagem de erro. Configurações e sessões existentes ficam como estão.
        public static string Install(byte[] program, bool boot, bool desktop)
        {
            try
            {
                Directory.CreateDirectory(Startup.Folder);
                WriteProgram(program);
                Link(MenuLink);
                if (desktop) Link(DesktopLink);
                else File.Delete(DesktopLink);
                using (RegistryKey k = Root.CreateSubKey(UninstallKey))
                {
                    k.SetValue("DisplayName", "NovaHud");
                    k.SetValue("DisplayVersion", Version);
                    k.SetValue("Publisher", "LucasArlen");
                    k.SetValue("DisplayIcon", Startup.InstalledExe);
                    k.SetValue("InstallLocation", Startup.Folder);
                    k.SetValue("UninstallString", "\"" + Startup.InstalledExe + "\" --desinstalar");
                    k.SetValue("URLInfoAbout", Site);
                    k.SetValue("EstimatedSize", program.Length / 1024, RegistryValueKind.DWord);
                    k.SetValue("NoModify", 1, RegistryValueKind.DWord);
                    k.SetValue("NoRepair", 1, RegistryValueKind.DWord);
                }
                if (boot) return Startup.CreateTask();
                return Startup.Enabled ? Startup.Disable() : null;
            }
            catch (IOException e) { return e.Message; }
            catch (UnauthorizedAccessException e) { return e.Message; }
            catch (TargetInvocationException e) { return e.InnerException.Message; }
        }

        // O Windows pode demorar um instante para soltar o .exe que acabou de fechar.
        static void WriteProgram(byte[] program)
        {
            for (int i = 0; ; i++)
            {
                try { File.WriteAllBytes(Startup.InstalledExe, program); return; }
                catch (IOException) { if (i == 10) throw; }
                catch (UnauthorizedAccessException) { if (i == 10) throw; }
                Thread.Sleep(300);
            }
        }

        static void Link(string path)
        {
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(t);
            object link = t.InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
            Type l = link.GetType();
            l.InvokeMember("TargetPath", BindingFlags.SetProperty, null, link, new object[] { Startup.InstalledExe });
            l.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, link, new object[] { Startup.Folder });
            l.InvokeMember("Description", BindingFlags.SetProperty, null, link, new object[] { "Overlay de desempenho para jogos" });
            l.InvokeMember("Save", BindingFlags.InvokeMethod, null, link, null);
        }

        // Só apaga arquivos do próprio NovaHud, pelo nome; a pasta sai apenas se ficar vazia.
        public static string Uninstall(bool data)
        {
            try
            {
                if (Startup.Enabled)
                {
                    string error = Startup.Disable();
                    if (error != null) return error;
                }
                File.Delete(MenuLink);
                File.Delete(DesktopLink);
                if (data)
                {
                    foreach (string f in new string[] { "NovaHud.ini", "sessoes.txt", "AMDFamily17.bin", "IntelMSR.bin" })
                        File.Delete(Path.Combine(Startup.Folder, f));
                    string profiles = Path.Combine(Startup.Folder, "perfis");
                    if (Directory.Exists(profiles))
                    {
                        foreach (string f in Directory.GetFiles(profiles, "*.ini")) File.Delete(f);
                        if (Directory.GetFileSystemEntries(profiles).Length == 0) Directory.Delete(profiles);
                    }
                }
                Root.DeleteSubKeyTree(UninstallKey, false);
                return null;
            }
            catch (IOException e) { return e.Message; }
            catch (UnauthorizedAccessException e) { return e.Message; }
        }

        // Um programa não consegue apagar a si mesmo: o Windows faz isso logo depois que ele fecha.
        // Tenta por um minuto e para assim que conseguir, para nunca apagar uma instalação nova.
        public static void DeleteProgramLater()
        {
            ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"),
                "/c \"for /l %i in (1,1,60) do @(ping -n 2 127.0.0.1 >nul & del /f \"" + Startup.InstalledExe + "\" & if not exist \"" +
                Startup.InstalledExe + "\" (rmdir \"" + Startup.Folder + "\" & exit))\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WorkingDirectory = Environment.SystemDirectory;
            Process.Start(psi).Dispose();
        }
    }
}
