using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace RzFire
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool created;
            using (var single = new Mutex(true, "RzFire_SingleInstance", out created))
            {
                if (!created) return;
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayContext());
            }
        }
    }

    sealed class TrayContext : ApplicationContext
    {
        readonly NotifyIcon tray;
        readonly Thread renderThread;
        volatile bool running = true;

        public TrayContext()
        {
            var menu = new ContextMenuStrip();
            menu.Items.Add("Salir", null, delegate { Exit(); });

            tray = new NotifyIcon();
            try { tray.Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); }
            catch { tray.Icon = SystemIcons.Application; }
            if (tray.Icon == null) tray.Icon = SystemIcons.Application;
            tray.Text = "RzFire - iniciando...";
            tray.Visible = true;
            tray.ContextMenuStrip = menu;

            renderThread = new Thread(RenderLoop);
            renderThread.IsBackground = true;
            renderThread.Start();
        }

        void Exit()
        {
            running = false;
            renderThread.Join(2000);
            tray.Visible = false;
            tray.Dispose();
            ExitThread();
        }

        void RenderLoop()
        {
            var fire = new FireEffect();
            var frame = new byte[FireEffect.ROWS * FireEffect.COLS * 3];
            RazerKeyboard keyboard = null;

            while (running)
            {
                if (keyboard == null)
                {
                    keyboard = RazerKeyboard.Open();
                    if (keyboard == null)
                    {
                        SetTrayText("RzFire - teclado no encontrado, reintentando...");
                        Thread.Sleep(2000);
                        continue;
                    }
                    SetTrayText("RzFire - fuego activo");
                }

                fire.Render(frame);
                if (!keyboard.SendFrame(frame))
                {
                    keyboard.Dispose();
                    keyboard = null;
                    continue;
                }
                Thread.Sleep(33);
            }

            if (keyboard != null) keyboard.Dispose();
        }

        void SetTrayText(string text)
        {
            try { tray.Text = text.Length > 63 ? text.Substring(0, 63) : text; }
            catch { }
        }
    }

    sealed class FireEffect
    {
        public const int ROWS = 6;
        public const int COLS = 22;

        readonly float[,] heat = new float[ROWS, COLS];
        readonly float[] bottom = new float[COLS];
        readonly Random rng = new Random();
        bool seeded;

        static float Clamp(float v, float min, float max)
        {
            return v < min ? min : (v > max ? max : v);
        }

        public void Render(byte[] rgb)
        {
            // Fila 5 = fondo del teclado (naranja), fila 0 = arriba (rojo)
            for (int c = 0; c < COLS; c++)
            {
                bottom[c] = Clamp(bottom[c] + (float)((rng.NextDouble() - 0.5) * 0.22), -0.2f, 0.2f);
                float seed = 0.82f + bottom[c] + (float)(rng.NextDouble() * 0.18);
                if (!seeded) seed = 0.6f + (float)rng.NextDouble() * 0.4f;
                heat[ROWS - 1, c] = Clamp(seed, 0.35f, 1f);
            }
            seeded = true;

            // El calor sube y se enfría; las llamas se desplazan lateralmente
            for (int r = ROWS - 2; r >= 0; r--)
            {
                for (int c = 0; c < COLS; c++)
                {
                    int l = c > 0 ? c - 1 : c;
                    int rr = c < COLS - 1 ? c + 1 : c;
                    float src = heat[r + 1, c] * 0.70f + heat[r + 1, l] * 0.15f + heat[r + 1, rr] * 0.15f;
                    float decay = (float)(rng.NextDouble() * 0.16);
                    float v = Clamp(src - decay, 0.30f, 1f);
                    if (rng.NextDouble() < 0.04) v = Clamp(v + 0.15f, 0f, 1f);
                    heat[r, c] = v;
                }
            }

            for (int r = 0; r < ROWS; r++)
            {
                // Degradado desplazado 2 filas hacia abajo:
                // filas 0-1 rojo oscuro, fila 2 rojo vivo, filas 3-5 hacia naranja
                float mix = Clamp((r - 2) / 2f + 0.15f, 0f, 1f);
                float v = r / (float)(ROWS - 1);
                for (int c = 0; c < COLS; c++)
                {
                    float p = heat[r, c];
                    float hue = Clamp(mix + (p - 0.7f) * 0.25f, 0f, 1f);
                    float bright = (0.30f + 0.70f * v) * (0.80f + 0.20f * p);
                    int i = (r * COLS + c) * 3;
                    rgb[i] = (byte)(255 * bright);
                    rgb[i + 1] = (byte)(128 * hue * bright);
                    rgb[i + 2] = 0;
                }
            }
        }
    }

    sealed class RazerKeyboard : IDisposable
    {
        const uint GENERIC_WRITE = 0x40000000;
        const uint FILE_SHARE_READ = 1;
        const uint FILE_SHARE_WRITE = 2;
        const uint OPEN_EXISTING = 3;
        const uint DIGCF_PRESENT = 0x02;
        const uint DIGCF_DEVICEINTERFACE = 0x10;
        const int REPORT_LEN = 91;
        static readonly IntPtr INVALID_HANDLE = new IntPtr(-1);

        [StructLayout(LayoutKind.Sequential)]
        struct SP_DEVICE_INTERFACE_DATA
        {
            public uint cbSize;
            public Guid InterfaceClassGuid;
            public uint Flags;
            public IntPtr Reserved;
        }

        [DllImport("hid.dll")] static extern void HidD_GetHidGuid(out Guid guid);
        [DllImport("hid.dll")] static extern bool HidD_SetFeature(SafeFileHandle h, byte[] buf, int len);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        static extern IntPtr SetupDiGetClassDevs(ref Guid g, IntPtr enumerator, IntPtr hwnd, uint flags);
        [DllImport("setupapi.dll")]
        static extern bool SetupDiEnumDeviceInterfaces(IntPtr set, IntPtr devInfo, ref Guid g, uint index, ref SP_DEVICE_INTERFACE_DATA data);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)]
        static extern bool SetupDiGetDeviceInterfaceDetail(IntPtr set, ref SP_DEVICE_INTERFACE_DATA data, IntPtr detail, uint size, out uint required, IntPtr devInfo);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr sec, uint creation, uint flags, IntPtr template);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateMutex(IntPtr sec, bool initialOwner, string name);
        [DllImport("kernel32.dll", SetLastError = true)]
        static extern uint WaitForSingleObject(IntPtr handle, uint ms);
        [DllImport("kernel32.dll")] static extern bool ReleaseMutex(IntPtr handle);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr handle);

        SafeFileHandle handle;
        IntPtr mutex;

        RazerKeyboard(SafeFileHandle h)
        {
            handle = h;
            mutex = CreateMutex(IntPtr.Zero, false, "Global\\RazerLinkReadWriteGuardMutex");
        }

        public static RazerKeyboard Open()
        {
            string path = FindPath();
            if (path == null) return null;
            SafeFileHandle h = CreateFile(path, GENERIC_WRITE, FILE_SHARE_READ | FILE_SHARE_WRITE,
                IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
            if (h.IsInvalid)
            {
                h.Dispose();
                return null;
            }
            return new RazerKeyboard(h);
        }

        static string FindPath()
        {
            Guid hidGuid;
            HidD_GetHidGuid(out hidGuid);
            IntPtr set = SetupDiGetClassDevs(ref hidGuid, IntPtr.Zero, IntPtr.Zero, DIGCF_PRESENT | DIGCF_DEVICEINTERFACE);
            if (set == INVALID_HANDLE) return null;

            string found = null;
            try
            {
                for (uint i = 0; ; i++)
                {
                    var did = new SP_DEVICE_INTERFACE_DATA();
                    did.cbSize = (uint)Marshal.SizeOf(typeof(SP_DEVICE_INTERFACE_DATA));
                    if (!SetupDiEnumDeviceInterfaces(set, IntPtr.Zero, ref hidGuid, i, ref did)) break;

                    uint required;
                    SetupDiGetDeviceInterfaceDetail(set, ref did, IntPtr.Zero, 0, out required, IntPtr.Zero);
                    IntPtr detail = Marshal.AllocHGlobal((int)required);
                    try
                    {
                        Marshal.WriteInt32(detail, IntPtr.Size == 8 ? 8 : 6);
                        if (!SetupDiGetDeviceInterfaceDetail(set, ref did, detail, required, out required, IntPtr.Zero)) continue;
                        string path = Marshal.PtrToStringUni(detail + 4).ToLowerInvariant();
                        if (path.Contains("vid_1532") && path.Contains("pid_021e") && path.Contains("mi_02"))
                        {
                            found = Marshal.PtrToStringUni(detail + 4);
                            break;
                        }
                    }
                    finally { Marshal.FreeHGlobal(detail); }
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
            return found;
        }

        static byte[] NewReport(byte commandClass, byte commandId, byte dataSize)
        {
            var r = new byte[REPORT_LEN];
            r[1] = 0x00; // status
            r[2] = 0x3F; // transaction id Ornata Chroma
            r[6] = dataSize;
            r[7] = commandClass;
            r[8] = commandId;
            return r;
        }

        static void SetCrc(byte[] r)
        {
            byte crc = 0;
            for (int i = 3; i < 89; i++) crc ^= r[i];
            r[89] = crc;
        }

        bool Send(byte[] report)
        {
            SetCrc(report);
            if (mutex != IntPtr.Zero) WaitForSingleObject(mutex, 1000);
            bool ok = HidD_SetFeature(handle, report, report.Length);
            if (mutex != IntPtr.Zero) ReleaseMutex(mutex);
            return ok;
        }

        public bool SendFrame(byte[] rgb)
        {
            for (byte row = 0; row < FireEffect.ROWS; row++)
            {
                var r = NewReport(0x0F, 0x03, (byte)(FireEffect.COLS * 3 + 5));
                r[11] = row;
                r[12] = 0;
                r[13] = FireEffect.COLS - 1;
                Buffer.BlockCopy(rgb, row * FireEffect.COLS * 3, r, 14, FireEffect.COLS * 3);
                if (!Send(r)) return false;
            }
            var mode = NewReport(0x0F, 0x02, 0x0C);
            mode[11] = 0x08; // custom frame mode
            return Send(mode);
        }

        public void Dispose()
        {
            if (handle != null) { handle.Dispose(); handle = null; }
            if (mutex != IntPtr.Zero) { CloseHandle(mutex); mutex = IntPtr.Zero; }
        }
    }
}
