using System;
using System.Runtime.InteropServices;
using System.Text;

namespace NovaHud
{
    // Limite de FPS feito pelo driver da NVIDIA, o mesmo "Taxa máxima de quadros" do NVIDIA App.
    // O Nova Pulse só escreve o valor no perfil do jogo; quem segura os quadros é o driver.
    // O valor mora no driver, não no NovaPulse.ini, para nunca discordar do NVIDIA App.
    public static class FpsCap
    {
        public const int Min = 20, Max = 1000;
        const uint Setting = 0x10835002; // FRL_FPS_ID
        const int SettingSize = 12320, AppSize = 12296, ProfileSize = 4116;
        const int NotFound = -160, ExeNotFound = -166, ProfileNotFound = -163;
        static readonly object gate = new object();

        public class State
        {
            public bool Ok;       // o driver respondeu
            public int Own = -1;  // valor escrito no perfil do jogo; -1 = nenhum
            public int Global;    // valor que vale para todos; 0 = sem limite
            public int Value { get { return Own >= 0 ? Own : Global; } }
        }

        // exe sem ".exe"; vazio = todos os jogos.
        public static State Read(string exe)
        {
            State s = new State();
            Run(delegate(IntPtr session)
            {
                IntPtr profile;
                Check(F<GetProfile>(0x617BFF9F)(session, out profile));
                s.Global = Math.Max(0, Get(session, profile));
                if (exe != "" && Find(session, exe, out profile)) s.Own = Get(session, profile);
                s.Ok = true;
            });
            return s;
        }

        // fps 0 = sem limite. Devolve null se deu certo, ou a mensagem de erro.
        public static string Write(string exe, string name, int fps)
        {
            if (fps != 0) fps = Math.Max(Min, Math.Min(Max, fps));
            return Run(delegate(IntPtr session)
            {
                IntPtr global, profile;
                Check(F<GetProfile>(0x617BFF9F)(session, out global));
                if (exe == "") profile = global;
                else if (!Find(session, exe, out profile))
                {
                    if (fps == 0 && Get(session, global) <= 0) return; // já está sem limite
                    profile = Create(session, exe, name);
                }
                // Sem limite geral, basta apagar; com ele, o jogo precisa dizer que não quer.
                if (fps == 0 && (exe == "" || Get(session, global) <= 0)) Delete(session, profile);
                else Set(session, profile, (uint)fps);
                Check(F<OnSession>(0xFCBC7E14)(session)); // grava
            });
        }

        // Tira o valor do perfil do jogo, que volta a seguir o geral.
        public static string Clear(string exe)
        {
            return Run(delegate(IntPtr session)
            {
                IntPtr profile;
                if (exe == "") Check(F<GetProfile>(0x617BFF9F)(session, out profile));
                else if (!Find(session, exe, out profile)) return;
                if (Get(session, profile) < 0) return;
                Delete(session, profile);
                Check(F<OnSession>(0xFCBC7E14)(session));
            });
        }

        // Um pouco abaixo da tela, para o G-SYNC nunca sair da faixa: a mesma conta do Reflex.
        public static int ForGsync(int hz) { return (int)Math.Floor(hz - hz * hz / 3600.0); }

        static string Run(Action<IntPtr> work)
        {
            lock (gate)
            {
                IntPtr session = IntPtr.Zero;
                try
                {
                    Check(F<Plain>(0x0150E828)());
                    Check(F<NewSession>(0x0694D52E)(out session));
                    Check(F<OnSession>(0x375DBD6B)(session)); // carrega
                    work(session);
                    return null;
                }
                catch (DllNotFoundException) { return "O limitador precisa de uma placa NVIDIA."; }
                catch (EntryPointNotFoundException) { return "Este driver da NVIDIA não tem o limitador."; }
                catch (DriverException e) { return e.Message; }
                finally { if (session != IntPtr.Zero) F<OnSession>(0xDAD9CFF8)(session); }
            }
        }

        class DriverException : Exception { public DriverException(string m) : base(m) { } }

        static void Check(int code)
        {
            if (code == 0) return;
            throw new DriverException(code == -137 ? "O driver só aceita essa mudança com o Nova Pulse como administrador."
                : "O driver da NVIDIA recusou (código " + code + ").");
        }

        static bool Find(IntPtr session, string exe, out IntPtr profile)
        {
            byte[] app = Buffer(AppSize);
            int r = F<FindApp>(0xEEE566B2)(session, Wide(exe + ".exe"), out profile, app);
            if (r == ExeNotFound) return false;
            Check(r);
            return true;
        }

        static IntPtr Create(IntPtr session, string exe, string name)
        {
            IntPtr profile;
            int r = F<FindProfile>(0x7E4A9A0B)(session, Wide(name), out profile);
            if (r == ProfileNotFound)
            {
                byte[] p = Buffer(ProfileSize);
                Put(p, 4, name);
                BitConverter.GetBytes(1).CopyTo(p, 4100); // GeForce
                Check(F<NewProfile>(0xCC176068)(session, p, out profile));
            }
            else Check(r);
            byte[] app = Buffer(AppSize);
            Put(app, 8, exe + ".exe");
            Put(app, 4104, name);
            Check(F<WithBuffer>(0x4347A9DE)(session, profile, app));
            return profile;
        }

        // -1 = o próprio perfil não define nada.
        static int Get(IntPtr session, IntPtr profile)
        {
            byte[] b = Buffer(SettingSize);
            int r = F<GetValue>(0x73BF8338)(session, profile, Setting, b);
            if (r == NotFound) return -1;
            Check(r);
            if (BitConverter.ToInt32(b, 4108) != 0) return -1; // herdado de outro perfil
            return (int)Math.Min(Max, BitConverter.ToUInt32(b, 8220));
        }

        static void Set(IntPtr session, IntPtr profile, uint value)
        {
            byte[] b = Buffer(SettingSize);
            BitConverter.GetBytes(Setting).CopyTo(b, 4100);
            BitConverter.GetBytes(value).CopyTo(b, 8220);
            Check(F<WithBuffer>(0x577DD202)(session, profile, b));
        }

        static void Delete(IntPtr session, IntPtr profile)
        {
            int r = F<OnSetting>(0xE4A26362)(session, profile, Setting);
            if (r != NotFound) Check(r);
        }

        static byte[] Buffer(int size)
        {
            byte[] b = new byte[size];
            BitConverter.GetBytes(size | 0x10000).CopyTo(b, 0); // tamanho e versão 1
            return b;
        }

        static void Put(byte[] to, int at, string s) { Encoding.Unicode.GetBytes(s, 0, Math.Min(s.Length, 2047), to, at); }

        static byte[] Wide(string s)
        {
            byte[] b = new byte[4096]; // a função lê sempre um texto de 2048 letras
            Put(b, 0, s);
            return b;
        }

        static T F<T>(uint id) where T : class
        {
            IntPtr p = nvapi_QueryInterface(id);
            if (p == IntPtr.Zero) throw new EntryPointNotFoundException();
            return (T)(object)Marshal.GetDelegateForFunctionPointer(p, typeof(T));
        }

        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int Plain();
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NewSession(out IntPtr s);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int OnSession(IntPtr s);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetProfile(IntPtr s, out IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int FindApp(IntPtr s, byte[] name, out IntPtr p, [In, Out] byte[] app);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int FindProfile(IntPtr s, byte[] name, out IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int NewProfile(IntPtr s, [In, Out] byte[] info, out IntPtr p);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int WithBuffer(IntPtr s, IntPtr p, [In, Out] byte[] b);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int GetValue(IntPtr s, IntPtr p, uint id, [In, Out] byte[] b);
        [UnmanagedFunctionPointer(CallingConvention.Cdecl)] delegate int OnSetting(IntPtr s, IntPtr p, uint id);
        [DllImport("nvapi64.dll", CallingConvention = CallingConvention.Cdecl)] static extern IntPtr nvapi_QueryInterface(uint id);
    }
}
