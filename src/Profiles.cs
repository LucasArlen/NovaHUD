using System;
using System.Collections.Generic;
using System.IO;

namespace NovaHud
{
    // Um ajuste geral e, opcionalmente, um arquivo por jogo em "perfis\<executável>.ini".
    // "config" é o objeto que o overlay e o menu usam; aqui ele troca de conteúdo.
    public class Profiles
    {
        readonly Settings config;
        readonly Settings general = new Settings();
        readonly Dictionary<string, string> names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public string Active = ""; // executável do jogo, ou vazio para o ajuste geral

        public Profiles(Settings config)
        {
            this.config = config;
            general.CopyFrom(config);
            if (!Directory.Exists(Folder)) return;
            foreach (string f in Directory.GetFiles(Folder, "*.ini"))
                names[Path.GetFileNameWithoutExtension(f)] = Settings.ReadName(f);
        }

        static string Folder { get { return Path.Combine(Path.GetDirectoryName(Settings.FilePath), "perfis"); } }

        static string FileOf(string exe) { return Path.Combine(Folder, exe + ".ini"); }

        public bool Has(string exe) { return names.ContainsKey(exe); }

        public IEnumerable<KeyValuePair<string, string>> All { get { return names; } }

        // Estas opções são do programa, não do visual de um jogo.
        static void CopyShared(Settings from, Settings to)
        {
            to.OnlyInGames = from.OnlyInGames;
            to.Summary = from.Summary;
            to.KeyMenu = from.KeyMenu;
            to.KeyShow = from.KeyShow;
            to.KeyMove = from.KeyMove;
            to.KeyLook = from.KeyLook;
        }

        // Usa o perfil do jogo se existir; senão, o geral. Devolve true se algo mudou.
        public bool Follow(string exe) { return Select(Has(exe) ? exe : ""); }

        // Seleciona mesmo sem perfil: ele só é criado quando algo muda.
        public bool Select(string exe)
        {
            if (string.Equals(exe, Active, StringComparison.OrdinalIgnoreCase)) return false;
            Active = exe;
            config.CopyFrom(Has(exe) ? Settings.Read(FileOf(exe)) : general);
            CopyShared(general, config);
            return true;
        }

        public void Save(string displayName)
        {
            CopyShared(config, general);
            if (Active == "") general.CopyFrom(config);
            else if (Has(Active) || !config.SameAs(general))
            {
                string name = Has(Active) ? names[Active] : displayName;
                try { Directory.CreateDirectory(Folder); }
                catch (IOException) { return; }
                catch (UnauthorizedAccessException) { return; }
                config.Write(FileOf(Active), name);
                names[Active] = name;
            }
            SaveGeneral();
        }

        public void Save() { Save(Active); }

        public void SaveGeneral() { general.Write(Settings.FilePath, null); }

        public void Delete(string exe)
        {
            try { File.Delete(FileOf(exe)); }
            catch (IOException) { return; }
            catch (UnauthorizedAccessException) { return; }
            names.Remove(exe);
            if (string.Equals(exe, Active, StringComparison.OrdinalIgnoreCase)) config.CopyFrom(general);
        }

        public void ResetActive()
        {
            Settings clean = new Settings();
            if (Active != "") CopyShared(config, clean);
            config.CopyFrom(clean);
        }
    }
}
