using System;
using System.IO.MemoryMappedFiles;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace NovaHud
{
    // O menu rápido do Nova Orbit controla o overlay por aqui. O Pulse roda como administrador e o Orbit não:
    // por isso só chegam toques, um para cada ação da lista, sem nenhum texto ou valor vindo de fora.
    // A volta é uma linha com o estado, que o Orbit só pode ler.
    public class Remote : IDisposable
    {
        public static string Name = "NovaPulse"; // os testes trocam
        public static readonly string[] Actions = { "Mostrar", "VisualSeguinte", "VisualAnterior", "LugarSeguinte", "LugarAnterior", "Detalhes" };
        public const int Size = 256;

        readonly EventWaitHandle[] bells = new EventWaitHandle[Actions.Length];
        readonly RegisteredWaitHandle[] waits = new RegisteredWaitHandle[Actions.Length];
        readonly MemoryMappedFile state;
        string last;

        public Remote(Action<string> did)
        {
            SecurityIdentifier me = WindowsIdentity.GetCurrent().User;
            try
            {
                MemoryMappedFileSecurity read = new MemoryMappedFileSecurity();
                read.AddAccessRule(new AccessRule<MemoryMappedFileRights>(me, MemoryMappedFileRights.Read, AccessControlType.Allow));
                state = MemoryMappedFile.CreateNew(Name + "Estado", Size, MemoryMappedFileAccess.ReadWrite, MemoryMappedFileOptions.None, read, System.IO.HandleInheritability.None);
            }
            catch (System.IO.IOException) { return; } // já existe outro: sem isto, o resto funciona
            catch (UnauthorizedAccessException) { return; }
            for (int i = 0; i < Actions.Length; i++)
            {
                EventWaitHandleSecurity who = new EventWaitHandleSecurity();
                who.AddAccessRule(new EventWaitHandleAccessRule(me, EventWaitHandleRights.FullControl, AccessControlType.Allow));
                bool made;
                string what = Actions[i];
                try { bells[i] = new EventWaitHandle(false, EventResetMode.AutoReset, Name + what, out made, who); }
                catch (UnauthorizedAccessException) { continue; }
                waits[i] = ThreadPool.RegisterWaitForSingleObject(bells[i], delegate { did(what); }, null, -1, false);
            }
        }

        // Só escreve quando algo muda. O primeiro byte é o tamanho, gravado por último: quem lê nunca pega uma linha pela metade.
        public void Tell(string line)
        {
            if (state == null || line == last) return;
            last = line;
            byte[] b = Encoding.ASCII.GetBytes(line);
            using (MemoryMappedViewAccessor v = state.CreateViewAccessor(0, Size, MemoryMappedFileAccess.Write))
            {
                v.Write(0, (byte)0);
                v.WriteArray(1, b, 0, b.Length);
                Thread.MemoryBarrier();
                v.Write(0, (byte)b.Length);
            }
        }

        public static string Line(Settings c, bool shown)
        {
            return "ligado=" + (shown ? 1 : 0) + ";visual=" + c.Look + ";lugar=" + c.Spot + ";detalhes=" + (c.Full ? 1 : 0);
        }

        // O que cada toque faz nos ajustes. "Mostrar" fica com o overlay.
        public static void Apply(string what, Settings c)
        {
            if (what == "VisualSeguinte") c.NextLook(1);
            else if (what == "VisualAnterior") c.NextLook(-1);
            else if (what == "LugarSeguinte") c.NextCorner(1);
            else if (what == "LugarAnterior") c.NextCorner(-1);
            else if (what == "Detalhes") c.Full = !c.Full;
        }

        public void Dispose()
        {
            for (int i = 0; i < bells.Length; i++)
            {
                if (waits[i] != null) waits[i].Unregister(null);
                if (bells[i] != null) bells[i].Dispose();
            }
            if (state != null) state.Dispose();
        }
    }
}
