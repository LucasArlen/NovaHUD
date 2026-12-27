using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;

namespace NovaHud
{
    // Temperatura e consumo da CPU (AMD Ryzen e Intel) pelo driver PawnIO, que o usuário instala à parte.
    // O PawnIO é opcional e o Nova Pulse não o instala: sem ele, ou com outra CPU, o valor é 0 e não aparece.
    // Os módulos AMDFamily17.bin e IntelMSR.bin são os oficiais e assinados (github.com/namazso/PawnIO.Modules, LGPL-2.1).
    // Ficam ao lado do .exe ou, no caso da AMD, embutidos nele na compilação; o PawnIO recusa os que não são assinados.
    public class CpuTemp : IDisposable
    {
        const uint LoadModule = 0xA1B22084, Execute = 0xA1B22104;
        const long Register = 0x00059800; // THM_TCON_CUR_TMP, só leitura
        public bool Intel;
        SafeFileHandle device;
        readonly Mutex bus;
        DateTime nextTry = DateTime.MinValue;

        public CpuTemp()
        {
            // Programas de sensores combinam esse nome para não lerem ao mesmo tempo.
            try
            {
                MutexSecurity all = new MutexSecurity();
                all.AddAccessRule(new MutexAccessRule(new SecurityIdentifier(WellKnownSidType.WorldSid, null),
                    MutexRights.Synchronize | MutexRights.Modify, AccessControlType.Allow));
                bool created;
                bus = new Mutex(false, @"Global\Access_PCI", out created, all);
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            catch (WaitHandleCannotBeOpenedException) { }
        }

        public double Watts; // consumo do processador desde a leitura anterior (0 = ainda sem dados)
        double lastTemp, joules;
        uint lastEnergy;
        long lastTime;
        int misses;

        public double Read(string cpuName)
        {
            double t = ReadTemp(cpuName);
            // Outro programa pode estar usando o sensor; segura o valor em vez de piscar.
            if (t > 0) { lastTemp = t; misses = 0; }
            else if (device == null || ++misses > 5) lastTemp = 0;
            ReadWatts();
            return lastTemp;
        }

        void ReadWatts()
        {
            ulong unit, energy;
            if (lastTemp == 0) { Watts = 0; lastTime = 0; return; }
            if (joules == 0 && Call("ioctl_read_msr", Intel ? 0x606 : 0xC0010299, out unit)) joules = Math.Pow(0.5, (unit >> 8) & 31);
            if (joules == 0 || !Call("ioctl_read_msr", Intel ? 0x611 : 0xC001029B, out energy)) return;
            long now = Stopwatch.GetTimestamp();
            double seconds = (now - lastTime) / (double)Stopwatch.Frequency;
            double w = unchecked((uint)energy - lastEnergy) * joules / seconds; // o contador de 32 bits dá a volta
            if (lastTime == 0) Watts = 0;
            else if (seconds < 10 && w > 0 && w < 600) Watts = w; // leitura estranha: fica o valor anterior
            lastEnergy = (uint)energy;
            lastTime = now;
        }

        bool Call(string name, long arg, out ulong value)
        {
            byte[] input = new byte[40], output = new byte[8]; // nome da função (32) e argumento (8)
            Encoding.ASCII.GetBytes(name).CopyTo(input, 0);
            BitConverter.GetBytes(arg).CopyTo(input, 32);
            uint got;
            bool ok = DeviceIoControl(device, Execute, input, input.Length, output, output.Length, out got, IntPtr.Zero) && got == 8;
            value = ok ? BitConverter.ToUInt64(output, 0) : 0;
            return ok;
        }

        double ReadTemp(string cpuName)
        {
            if (bus == null || !Open()) return 0;
            if (Intel)
            {
                ulong target, status;
                if (Call("ioctl_read_msr", 0x1A2, out target) && Call("ioctl_read_msr", 0x1B1, out status)) return ConvertIntel(target, status);
                Close();
                return 0;
            }
            bool mine;
            try { mine = bus.WaitOne(10); }
            catch (AbandonedMutexException) { mine = true; }
            if (!mine) return 0;
            try
            {
                ulong raw;
                if (Call("ioctl_read_smn", Register, out raw)) return Convert((uint)raw, cpuName);
            }
            finally { bus.ReleaseMutex(); }
            Close(); // driver removido ou reiniciado: tenta de novo depois
            return 0;
        }

        // Mesma conta do k10temp do Linux. Devolve 0 se o valor não fizer sentido.
        public static double Convert(uint raw, string cpuName)
        {
            double t = (raw >> 21) * 0.125;
            if ((raw & 0x80000) != 0 || (raw & 0x30000) == 0x30000) t -= 49;
            foreach (string n in new string[] { "1600X", "1700X", "1800X" }) if (cpuName.Contains(n)) t -= 20;
            if (cpuName.Contains("2700X")) t -= 10;
            if (cpuName.Contains("Threadripper 19") || cpuName.Contains("Threadripper 29")) t -= 27;
            return raw != 0 && t > 5 && t < 125 ? t : 0;
        }

        // A Intel informa quantos graus faltam para o limite do chip.
        public static double ConvertIntel(ulong target, ulong status)
        {
            double t = (double)((target >> 16) & 0xFF) - (double)((status >> 16) & 0x7F);
            return t > 5 && t < 125 ? t : 0;
        }

        public const string DriverSite = "https://pawnio.eu";

        // Esta CPU teria temperatura se o PawnIO estivesse instalado? Só então vale oferecer.
        public static bool DriverMissing
        {
            get
            {
                using (RegistryKey driver = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\PawnIO"))
                    if (driver != null) return false;
                return HasModule;
            }
        }

        public static bool HasModule
        {
            get
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0"))
                {
                    string vendor = k == null ? "" : System.Convert.ToString(k.GetValue("VendorIdentifier", ""));
                    return vendor == "AuthenticAMD" && Module("AMDFamily17.bin") != null || vendor == "GenuineIntel" && Module("IntelMSR.bin") != null;
                }
            }
        }

        static byte[] Module(string name)
        {
            string file = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, name);
            try { if (File.Exists(file)) return File.ReadAllBytes(file); }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            using (Stream s = typeof(CpuTemp).Assembly.GetManifestResourceStream(name))
            {
                if (s == null) return null;
                using (MemoryStream m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
            }
        }

        bool Open()
        {
            if (device != null) return true;
            if (DateTime.UtcNow < nextTry) return false;
            nextTry = DateTime.UtcNow.AddSeconds(30);
            byte[] module = Module(Intel ? "IntelMSR.bin" : "AMDFamily17.bin");
            if (module == null) return false;
            SafeFileHandle h = CreateFileW(@"\\?\GLOBALROOT\Device\PawnIO", 0xC0000000, 3, IntPtr.Zero, 3, 0x80, IntPtr.Zero);
            uint got;
            if (h.IsInvalid || !DeviceIoControl(h, LoadModule, module, module.Length, null, 0, out got, IntPtr.Zero))
            {
                h.Dispose();
                return false;
            }
            device = h;
            return true;
        }

        // Solta o driver, por exemplo quando a leitura deixa de ser usada.
        public void Close()
        {
            if (device != null) device.Dispose();
            device = null;
            lastTime = 0;
            Watts = 0;
        }

        public void Dispose()
        {
            Close();
            if (bus != null) bus.Dispose();
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] input, int inSize, byte[] output, int outSize, out uint got, IntPtr overlapped);
    }
}
