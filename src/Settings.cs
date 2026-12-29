using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;

namespace NovaHud
{
    // Arquivo simples "chave=valor" ao lado do .exe.
    public class Settings
    {
        public double PosX = 50, PosY = 0; // lugar na tela, em % do espaço livre: 0 = esquerda/topo, 100 = direita/base
        public int Margin = 16;           // distância da borda, em pixels
        public double Scale = 1.0;
        public double Background = 0.6;
        public double RetroBack = 0;      // fundo do Retrô, que nasce sem nenhum
        public int Look = 2;              // 1 Clássico, 2 Cápsula, 3 NVIDIA, 4 AMD, 5 Retrô (0 = anel do resumo das sessões)
        public bool Tech = true;          // API, resolução, RT, DLSS...
        public bool Full = false;         // mostra também os detalhes extras
        public bool Slim = false;         // NVIDIA, AMD e Clássico numa coluna só
        public string Font = "Klavika"; // se não existir no PC, usa Bahnschrift
        public int Accent = 0;            // 0 = segue a temperatura; demais = HudView.Accents
        public double Glow = 0;           // brilho quando está tudo normal
        public double Flare = 1;          // reação do gráfico às travadas
        public bool Alert = true;         // número vermelho com temperatura alta
        public bool Why = false;          // mostra a causa da travada na hora; no resumo da partida ela sempre aparece
        public int AlertTemp = 80;
        public bool Graph = true;
        public bool Gpu = true;
        public bool Vram = true;
        public bool Cpu = true;
        public bool Ram = true;
        public bool OnlyInGames = false;
        public bool Summary = true;       // abre o resumo quando o jogo fecha
        public int KeyMenu = 0x378, KeyShow = 0x379, KeyMove = 0x37A, KeyLook = 0x377; // atalhos (veja Shortcut): Ctrl+Alt+F9, F10, F11 e F8

        // Depois de instalado, há um só arquivo de configuração: o da pasta instalada.
        public static string FilePath = File.Exists(Startup.InstalledIni)
            ? Startup.InstalledIni
            : File.Exists(Startup.OldIni) ? Startup.OldIni // o NovaHud ainda instalado: usa os ajustes dele
            : Local();

        static string Local()
        {
            string now = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NovaPulse.ini"), old = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "NovaHud.ini");
            try { if (File.Exists(old) && !File.Exists(now)) File.Move(old, now); }
            catch (IOException) { return old; }
            catch (UnauthorizedAccessException) { return old; }
            return now;
        }

        public bool Eclipse { get { return Look == 0; } set { Look = value ? 0 : 1; } }
        public bool Capsule { get { return Look == 2; } }

        // Fundo do visual em uso: o do Retrô é separado do dos outros.
        public double Back
        {
            get { return Look == 5 ? RetroBack : Background; }
            set { if (Look == 5) RetroBack = value; else Background = value; }
        }

        // Lugar pronto mais próximo: 0 sup. esq., 1 sup. dir., 2 inf. dir., 3 inf. esq., 4 centro em cima, 5 centro embaixo.
        public int Corner
        {
            get
            {
                bool bottom = PosY > 50;
                if (PosX > 33 && PosX < 67) return bottom ? 5 : 4;
                return PosX >= 67 ? (bottom ? 2 : 1) : bottom ? 3 : 0;
            }
            set
            {
                PosX = value >= 4 ? 50 : value == 1 || value == 2 ? 100 : 0;
                PosY = value == 2 || value == 3 || value == 5 ? 100 : 0;
            }
        }

        // O lugar pronto em que ele está exatamente, ou -1 se foi movido à mão.
        public int Spot
        {
            get { return (PosX == 0 || PosX == 50 || PosX == 100) && (PosY == 0 || PosY == 100) ? Corner : -1; }
        }

        // A cápsula nasce no centro; ao sair dela, volta para um canto.
        public void SetLook(int look)
        {
            bool was = Capsule;
            Look = look;
            if (Spot < 0) return; // lugar escolhido à mão não muda
            if (Capsule && !was && Corner < 4) Corner = Corner >= 2 ? 5 : 4;
            else if (!Capsule && was && Corner >= 4) Corner = Corner == 5 ? 3 : 0;
        }

        public static readonly int[] Looks = { 2, 3, 4, 1, 5 }; // na ordem do menu

        public void NextLook() { NextLook(1); }
        public void NextLook(int by) { SetLook(Looks[(Array.IndexOf(Looks, Look) + by + Looks.Length) % Looks.Length]); }

        // No sentido horário. Movido à mão, vai primeiro para o lugar pronto mais próximo.
        static readonly int[] Round = { 0, 4, 1, 2, 5, 3 };
        public void NextCorner(int by) { Corner = Spot < 0 ? Corner : Round[(Array.IndexOf(Round, Corner) + by + Round.Length) % Round.Length]; }

        public void CopyFrom(Settings other)
        {
            foreach (FieldInfo f in typeof(Settings).GetFields(BindingFlags.Public | BindingFlags.Instance))
                f.SetValue(this, f.GetValue(other));
        }

        // Compara só o que muda de jogo para jogo.
        public bool SameAs(Settings other)
        {
            Settings x = new Settings();
            x.CopyFrom(other);
            x.OnlyInGames = OnlyInGames;
            x.Summary = Summary;
            x.KeyMenu = KeyMenu;
            x.KeyShow = KeyShow;
            x.KeyMove = KeyMove;
            x.KeyLook = KeyLook;
            return string.Join("\n", x.Lines()) == string.Join("\n", Lines());
        }

        static Dictionary<string, string> Pairs(string path)
        {
            Dictionary<string, string> kv = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (!File.Exists(path)) return kv;
            foreach (string line in File.ReadAllLines(path))
            {
                int eq = line.IndexOf('=');
                if (eq > 0) kv[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
            return kv;
        }

        // Nome do jogo guardado no arquivo de perfil.
        public static string ReadName(string path)
        {
            string name;
            return Pairs(path).TryGetValue("nome", out name) && name.Length > 0 ? name : Path.GetFileNameWithoutExtension(path);
        }

        public static Settings Load() { return Read(FilePath); }

        public static Settings Read(string path)
        {
            Settings s = new Settings();
            Dictionary<string, string> kv = Pairs(path);
            s.Corner = (int)Num(kv, "canto", s.Corner, 0, 5);
            s.PosX = Num(kv, "posicao_x", s.PosX, 0, 100);
            s.PosY = Num(kv, "posicao_y", s.PosY, 0, 100);
            s.Margin = (int)Num(kv, "distancia", s.Margin, 0, 200);
            s.Scale = Num(kv, "escala", s.Scale, 0.5, 3);
            s.Background = Num(kv, "fundo", s.Background, 0, 1);
            s.RetroBack = Num(kv, "fundo_retro", s.RetroBack, 0, 1);
            // Quem usava o Eclipse (0, ou "eclipse=1" no formato antigo) passa para a Cápsula.
            bool classic = kv.ContainsKey("eclipse") && !Flag(kv, "eclipse", true);
            int look = (int)Num(kv, "visual", classic ? 1 : kv.ContainsKey("eclipse") ? 0 : s.Look, 0, 5);
            s.Look = look == 0 ? 1 : look;
            if (look == 0) s.SetLook(2);
            s.Tech = Flag(kv, "tecnologias", s.Tech);
            s.Full = Flag(kv, "completo", s.Full);
            s.Slim = Flag(kv, "coluna_unica", s.Slim);
            string font;
            if (kv.TryGetValue("fonte", out font) && font.Length > 0) s.Font = font;
            s.Accent = (int)Num(kv, "cor", s.Accent, 0, HudView.Accents.Length);
            s.Glow = Num(kv, "brilho", s.Glow, 0, 1);
            s.Flare = Num(kv, "labaredas", s.Flare, 0, 2);
            s.Alert = Flag(kv, "alerta", s.Alert);
            s.Why = Flag(kv, "mostrar_causa", s.Why);
            s.AlertTemp = (int)Num(kv, "alerta_temp", s.AlertTemp, 60, 95);
            s.Graph = Flag(kv, "grafico", s.Graph);
            s.Gpu = Flag(kv, "gpu", s.Gpu);
            s.Vram = Flag(kv, "vram", s.Vram);
            s.Cpu = Flag(kv, "cpu", s.Cpu);
            s.Ram = Flag(kv, "ram", s.Ram);
            s.OnlyInGames = Flag(kv, "so_em_jogos", s.OnlyInGames);
            s.Summary = Flag(kv, "resumo", s.Summary);
            s.KeyMenu = Keys(kv, "atalho_menu", s.KeyMenu);
            s.KeyShow = Keys(kv, "atalho_mostrar", s.KeyShow);
            s.KeyMove = Keys(kv, "atalho_posicao", s.KeyMove);
            s.KeyLook = Keys(kv, "atalho_visual", s.KeyLook);
            return s;
        }

        static int Keys(Dictionary<string, string> kv, string key, int def)
        {
            int v = (int)Num(kv, key, def, 0, 0xFFFF);
            return Shortcut.Valid(v) ? v : def;
        }

        string[] Lines()
        {
            CultureInfo c = CultureInfo.InvariantCulture;
            return new string[]
                {
                    "canto=" + Corner,
                    "posicao_x=" + PosX.ToString(c),
                    "posicao_y=" + PosY.ToString(c),
                    "distancia=" + Margin,
                    "escala=" + Scale.ToString(c),
                    "fundo=" + Background.ToString(c),
                    "fundo_retro=" + RetroBack.ToString(c),
                    "visual=" + Look,
                    "tecnologias=" + (Tech ? 1 : 0),
                    "completo=" + (Full ? 1 : 0),
                    "coluna_unica=" + (Slim ? 1 : 0),
                    "fonte=" + Font,
                    "cor=" + Accent,
                    "brilho=" + Glow.ToString(c),
                    "labaredas=" + Flare.ToString(c),
                    "alerta=" + (Alert ? 1 : 0),
                    "mostrar_causa=" + (Why ? 1 : 0),
                    "alerta_temp=" + AlertTemp,
                    "grafico=" + (Graph ? 1 : 0),
                    "gpu=" + (Gpu ? 1 : 0),
                    "vram=" + (Vram ? 1 : 0),
                    "cpu=" + (Cpu ? 1 : 0),
                    "ram=" + (Ram ? 1 : 0),
                    "so_em_jogos=" + (OnlyInGames ? 1 : 0),
                    "resumo=" + (Summary ? 1 : 0),
                    "atalho_menu=" + KeyMenu,
                    "atalho_mostrar=" + KeyShow,
                    "atalho_posicao=" + KeyMove,
                    "atalho_visual=" + KeyLook
                };
        }

        public void Write(string path, string name)
        {
            List<string> lines = new List<string>(Lines());
            if (name != null) lines.Insert(0, "nome=" + name);
            try { File.WriteAllLines(path, lines.ToArray()); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static bool Flag(Dictionary<string, string> kv, string key, bool def)
        {
            return Num(kv, key, def ? 1 : 0, 0, 1) > 0;
        }

        static double Num(Dictionary<string, string> kv, string key, double def, double min, double max)
        {
            string v;
            double d;
            if (!kv.TryGetValue(key, out v)) return def;
            if (!double.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out d)) return def;
            return Math.Max(min, Math.Min(max, d));
        }
    }
}
