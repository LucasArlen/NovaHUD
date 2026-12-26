using System;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace NovaHud
{
    // Início com o Windows por uma tarefa agendada com privilégio máximo (sem UAC).
    // A tarefa só aponta para a cópia em Program Files: como roda elevada, o .exe
    // não pode ficar numa pasta que programas comuns consigam alterar.
    public static class Startup
    {
        // Os testes trocam estes dois para não tocar na instalação de verdade.
        public static string TaskName = "NovaHud";
        public static string Folder =
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "NovaHud");
        public static string InstalledExe { get { return Path.Combine(Folder, "NovaHud.exe"); } }
        public static string InstalledIni { get { return Path.Combine(Folder, "NovaHud.ini"); } }

        static string Self { get { return typeof(Startup).Assembly.Location; } }

        static bool IsInstalledCopy
        {
            get { return string.Equals(Self, InstalledExe, StringComparison.OrdinalIgnoreCase); }
        }

        public static bool IsAdmin
        {
            get { return new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator); }
        }

        public static bool Enabled { get { return Schtasks("/Query /TN " + TaskName) == 0; } }

        // Devolve null se deu certo, ou a mensagem de erro.
        public static string Enable(Profiles profiles)
        {
            try
            {
                Directory.CreateDirectory(Folder);
                if (!IsInstalledCopy) File.Copy(Self, InstalledExe, true);
                CopyData(Path.GetDirectoryName(Settings.FilePath));
                Settings.FilePath = InstalledIni;
                profiles.SaveGeneral();
                return CreateTask();
            }
            catch (IOException e) { return e.Message; }
            catch (UnauthorizedAccessException e) { return e.Message; }
        }

        public static string CreateTask()
        {
            // O XML também fica na pasta protegida, nunca no Temp do usuário.
            string xml = Path.Combine(Folder, "tarefa.xml");
            try
            {
                File.WriteAllText(xml, TaskXml(), Encoding.Unicode);
                int code = Schtasks("/Create /F /TN " + TaskName + " /XML \"" + xml + "\"");
                return code == 0 ? null : "O Agendador de Tarefas recusou a criação (código " + code + ").";
            }
            finally
            {
                try { File.Delete(xml); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        // Leva sessões e perfis da pasta antiga, sem sobrescrever os já instalados.
        static void CopyData(string from)
        {
            if (string.Equals(from, Folder, StringComparison.OrdinalIgnoreCase)) return;
            string sessions = Path.Combine(from, "sessoes.txt"), profiles = Path.Combine(from, "perfis");
            if (File.Exists(sessions) && !File.Exists(Path.Combine(Folder, "sessoes.txt")))
                File.Copy(sessions, Path.Combine(Folder, "sessoes.txt"));
            if (!Directory.Exists(profiles)) return;
            Directory.CreateDirectory(Path.Combine(Folder, "perfis"));
            foreach (string f in Directory.GetFiles(profiles, "*.ini"))
            {
                string to = Path.Combine(Folder, "perfis", Path.GetFileName(f));
                if (!File.Exists(to)) File.Copy(f, to);
            }
        }

        public static string Disable()
        {
            int code = Schtasks("/Delete /F /TN " + TaskName);
            return code == 0 ? null : "Não foi possível remover a tarefa (código " + code + ").";
        }

        // Sem admin: abre pela tarefa, se a cópia instalada for igual a esta.
        public static bool RunViaTask()
        {
            return File.Exists(InstalledExe) && (IsInstalledCopy || Same(Self, InstalledExe)) &&
                Schtasks("/Run /TN " + TaskName) == 0;
        }

        // Com admin: uma versão nova aberta de outra pasta atualiza a instalada.
        public static void UpdateInstalled()
        {
            KeepModule();
            if (IsInstalledCopy || !File.Exists(InstalledExe) || !Enabled) return;
            try
            {
                if (Same(Self, InstalledExe)) return;
                File.Copy(Self, InstalledExe, true);
                CreateTask(); // a definição da tarefa pode ter mudado de versão
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        // Guarda na pasta instalada o módulo de temperatura embutido na compilação: o do instalador vem sem ele.
        static void KeepModule()
        {
            string file = Path.Combine(Folder, "AMDFamily17.bin");
            if (!Directory.Exists(Folder) || File.Exists(file)) return;
            using (Stream s = typeof(Startup).Assembly.GetManifestResourceStream("AMDFamily17.bin"))
            {
                if (s == null) return;
                try { using (FileStream f = File.Create(file)) s.CopyTo(f); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        static bool Same(string a, string b)
        {
            try
            {
                byte[] x = File.ReadAllBytes(a), y = File.ReadAllBytes(b);
                if (x.Length != y.Length) return false;
                for (int i = 0; i < x.Length; i++) if (x[i] != y[i]) return false;
                return true;
            }
            catch (IOException) { return false; }
            catch (UnauthorizedAccessException) { return false; }
        }

        static string TaskXml()
        {
            string sid = WindowsIdentity.GetCurrent().User.Value;
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\n" +
                "<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\n" +
                "<RegistrationInfo><Description>Abre o overlay NovaHud ao entrar no Windows.</Description></RegistrationInfo>\n" +
                "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + sid + "</UserId><Delay>PT5S</Delay></LogonTrigger></Triggers>\n" +
                "<Principals><Principal id=\"Author\"><UserId>" + sid + "</UserId>" +
                "<LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\n" +
                "<Settings><MultipleInstancesPolicy>Parallel</MultipleInstancesPolicy>" +
                "<DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>" +
                "<AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled>" +
                "<ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>5</Priority></Settings>\n" +
                "<Actions Context=\"Author\"><Exec><Command>\"" + SecurityElement.Escape(InstalledExe) + "\"</Command></Exec></Actions>\n" +
                "</Task>";
        }

        static int Schtasks(string args)
        {
            ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), args);
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            using (Process p = Process.Start(psi))
            {
                if (!p.WaitForExit(10000)) return -1;
                return p.ExitCode;
            }
        }
    }
}
