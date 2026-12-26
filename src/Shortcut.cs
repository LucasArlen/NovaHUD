using System.Runtime.InteropServices;
using System.Windows.Input;

namespace NovaHud
{
    // Um atalho é um número só: teclas de apoio * 256 + código da tecla no Windows.
    // As de apoio usam os valores do Windows, iguais aos do WPF: 1 Alt, 2 Ctrl, 4 Shift.
    public static class Shortcut
    {
        public static int Of(Key key, ModifierKeys with) { return (int)with * 256 + KeyInterop.VirtualKeyFromKey(key); }

        // O atalho deixa de funcionar nos outros programas, então letras sozinhas, Ctrl+C e afins não podem.
        public static bool Valid(int s)
        {
            int mods = s >> 8, vk = s & 255;
            if (vk == 0 || mods < 0 || mods > 7) return false;
            if (mods == 0) return Alone(vk);
            if (vk >= 0x70 && vk <= 0x87) return !(mods == 1 && vk == 0x73); // F1 a F24, menos Alt+F4
            return mods != 1 && mods != 2 && mods != 4; // outra tecla pede duas de apoio
        }

        // Teclas que podem ser usadas sozinhas, por fazerem pouca falta no resto do PC.
        static bool Alone(int vk)
        {
            return vk >= 0x70 && vk <= 0x87 && vk != 0x7B // F1 a F24, menos F12, que o Windows reserva
                || vk >= 0x60 && vk <= 0x6F && vk != 0x6C // teclado numérico
                || vk >= 0x21 && vk <= 0x24               // Page Up, Page Down, End, Home
                || vk == 0x2D || vk == 0x13;              // Insert, Pause
        }

        public static string Text(int s)
        {
            int mods = s >> 8;
            return ((mods & 2) != 0 ? "Ctrl + " : "") + ((mods & 1) != 0 ? "Alt + " : "") + ((mods & 4) != 0 ? "Shift + " : "") + Name(s & 255);
        }

        static string Name(int vk)
        {
            if (vk >= 0x70 && vk <= 0x87) return "F" + (vk - 0x6F);
            if (vk >= 0x60 && vk <= 0x69) return "Num " + (vk - 0x60);
            switch (vk)
            {
                case 0x08: return "Backspace";
                case 0x09: return "Tab";
                case 0x0D: return "Enter";
                case 0x13: return "Pause";
                case 0x20: return "Espaço";
                case 0x21: return "Page Up";
                case 0x22: return "Page Down";
                case 0x23: return "End";
                case 0x24: return "Home";
                case 0x25: return "Esquerda";
                case 0x26: return "Cima";
                case 0x27: return "Direita";
                case 0x28: return "Baixo";
                case 0x2D: return "Insert";
                case 0x2E: return "Delete";
                case 0x6A: return "Num *";
                case 0x6B: return "Num +";
                case 0x6D: return "Num -";
                case 0x6E: return "Num ,";
                case 0x6F: return "Num /";
            }
            uint c = MapVirtualKey((uint)vk, 2) & 0xFFFF; // a letra impressa no teclado em uso
            return c > 32 ? ((char)c).ToString().ToUpperInvariant() : KeyInterop.KeyFromVirtualKey(vk).ToString();
        }

        [DllImport("user32.dll")] static extern uint MapVirtualKey(uint code, uint type);
    }
}
