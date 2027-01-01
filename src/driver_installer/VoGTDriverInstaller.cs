// VoGT+ Driver Installer
// One-click Windows driver installer for DJI Cellular Dongle 2 (Fibocom NL668T-GL, VID_2CA3 PID_4009):
//   * Qualcomm USB serial (qcser/qcusbser)  -> "Qualcomm HS-USB AT Port 9003" on MI_02 / MI_03 (AT)
//   * Google/vivo WinUSB ADB (android_winusb) -> "Android Composite ADB Interface" on MI_05
//   * Baiwang NDIS (qcwwan/qcfilter)          -> "Baiwang Wireless Ethernet Adapter" on MI_04 (QMI/RMNET mode)
// All driver files are embedded in this exe (resources named VoGTDriver.*) and extracted to
// %ProgramData%\VoGTPlus\driver before installation. Drivers are signed packages taken from the
// working machine; the installer uses SetupAPI "select driver from list" style force-install for
// interfaces whose hardware ID is not listed in the INF.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("VoGT+ 驱动安装程序")]
[assembly: AssemblyDescription("安装 DJI Cellular Dongle 2 (NL668T-GL) 的 AT 串口 / ADB / NDIS 驱动")]
[assembly: AssemblyProduct("VoGT+ Driver Installer")]
[assembly: AssemblyCompany("VoGT+")]
[assembly: AssemblyVersion("1.0.0.0")]
[assembly: AssemblyFileVersion("1.0.0.0")]

namespace VoGTDriverInstaller
{
    static class Consts
    {
        public const string AtHwid2 = "USB\\VID_2CA3&PID_4009&MI_02";
        public const string AtHwid3 = "USB\\VID_2CA3&PID_4009&MI_03";
        public const string NdisHwid = "USB\\VID_2CA3&PID_4009&MI_04";
        public const string AdbHwid = "USB\\VID_2CA3&PID_4009&MI_05";

        public const string AtDesc = "Qualcomm HS-USB AT Port 9003";
        public const string NdisDesc = "Baiwang Wireless Ethernet Adapter";
        public const string AdbDesc = "Android Composite ADB Interface";

        public static readonly Guid PortsClass = new Guid("4d36e978-e325-11ce-bfc1-08002be10318");
        public static readonly Guid NetClass = new Guid("4d36e972-e325-11ce-bfc1-08002be10318");
        public static readonly Guid AndroidClass = new Guid("3f966bd9-fa04-4ec5-991c-d326973b5128");

        public const int DIGCF_PRESENT = 0x00000002;
        public const int DIGCF_ALLCLASSES = 0x00000004;
        public const int SPDIT_CLASSDRIVER = 1;
        public const int DIF_INSTALLDEVICE = 0x00000002;
        public const int SPOST_PATH = 0x00000001;

        public const int SPDRP_DEVICEDESC = 0x00000000;
        public const int SPDRP_HARDWAREID = 0x00000001;
        public const int SPDRP_COMPATIBLEIDS = 0x00000002;
        public const int SPDRP_CLASSGUID = 0x00000008;
        public const int SPDRP_DRIVER = 0x00000009;

        public const uint DN_STARTED = 0x00000008;
    }

    public sealed class Options
    {
        public bool Silent;
        public bool Reinstall;
        public string LogFile;

        public static Options Parse(string[] args)
        {
            Options o = new Options();
            if (args != null)
            {
                foreach (string a in args)
                {
                    string s = (a ?? "").Trim();
                    if (s.Equals("/silent", StringComparison.OrdinalIgnoreCase) || s.Equals("/nogui", StringComparison.OrdinalIgnoreCase))
                        o.Silent = true;
                    else if (s.Equals("/reinstall", StringComparison.OrdinalIgnoreCase))
                        o.Reinstall = true;
                    else if (s.StartsWith("/log:", StringComparison.OrdinalIgnoreCase))
                        o.LogFile = s.Substring(5).Trim('"');
                }
            }
            return o;
        }
    }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential)]
        public struct SP_DEVINFO_DATA
        {
            public int cbSize;
            public Guid ClassGuid;
            public int DevInst;
            public IntPtr Reserved;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct SP_DRVINFO_DATA
        {
            public int cbSize;
            public int DriverType;
            public IntPtr Reserved;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Description;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string MfgName;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string ProviderName;
            public long DriverDate;
            public long DriverVersion;
        }

        public static readonly IntPtr Invalid = new IntPtr(-1);

        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetupDiGetClassDevs(IntPtr ClassGuid, string Enumerator, IntPtr hwndParent, int Flags);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiEnumDeviceInfo(IntPtr DeviceInfoSet, int MemberIndex, ref SP_DEVINFO_DATA DeviceInfoData);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiGetDeviceInstanceId(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, StringBuilder DeviceInstanceId, int DeviceInstanceIdSize, out int RequiredSize);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiGetDeviceRegistryProperty(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, int Property, out int PropertyRegDataType, byte[] PropertyBuffer, int PropertyBufferSize, out int RequiredSize);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiSetDeviceRegistryProperty(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, int Property, byte[] PropertyBuffer, int PropertyBufferSize);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiDestroyDeviceInfoList(IntPtr DeviceInfoSet);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetupDiCreateDeviceInfoList(ref Guid ClassGuid, IntPtr hwndParent);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern IntPtr SetupDiCreateDeviceInfoList(IntPtr ClassGuid, IntPtr hwndParent);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiOpenDeviceInfo(IntPtr DeviceInfoSet, string DeviceInstanceId, IntPtr hwndParent, int OpenFlags, ref SP_DEVINFO_DATA DeviceInfoData);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiBuildDriverInfoList(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, int DriverType);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiDestroyDriverInfoList(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, int DriverType);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiEnumDriverInfo(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, int DriverType, int MemberIndex, ref SP_DRVINFO_DATA DriverInfoData);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiSetSelectedDriver(IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, ref SP_DRVINFO_DATA DriverInfoData);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupDiCallClassInstaller(int InstallFunction, IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool SetupCopyOEMInf(string SourceInfFileName, string OEMSourceMediaLocation, int OEMSourceMediaType, int CopyStyle, StringBuilder DestinationInfFileName, int DestinationInfFileNameSize, IntPtr RequiredSize, out IntPtr DestinationInfFileNameComponent);
        [DllImport("cfgmgr32.dll", SetLastError = true)]
        public static extern int CM_Get_DevNode_Status(out uint Status, out uint ProblemNumber, int DevInst, int Flags);
        [DllImport("newdev.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        public static extern bool DiInstallDevice(IntPtr hwndParent, IntPtr DeviceInfoSet, ref SP_DEVINFO_DATA DeviceInfoData, ref SP_DRVINFO_DATA DriverInfoData, int Flags, out bool NeedReboot);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        public struct OSVERSIONINFOEX
        {
            public int dwOSVersionInfoSize;
            public int dwMajorVersion;
            public int dwMinorVersion;
            public int dwBuildNumber;
            public int dwPlatformId;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string szCSDVersion;
            public short wServicePackMajor;
            public short wServicePackMinor;
            public short wSuiteMask;
            public byte wProductType;
            public byte wReserved;
        }

        [DllImport("ntdll.dll", CharSet = CharSet.Unicode)]
        public static extern int RtlGetVersion(ref OSVERSIONINFOEX versionInfo);
    }

    sealed class Installer
    {
        readonly Options _opt;
        readonly Action<string> _ui;
        string _logPath;

        // embedded resource -> relative path under %ProgramData%\VoGTPlus\driver
        static readonly string[][] Files = new string[][]
        {
            new string[] { "VoGTDriver.qcser.inf", @"qcser\qcser.inf" },
            new string[] { "VoGTDriver.qcser.cat", @"qcser\qcser.cat" },
            new string[] { "VoGTDriver.qcusbser.sys", @"qcser\serial\amd64\qcusbser.sys" },
            new string[] { "VoGTDriver.qcwwan.inf", @"baiwang\qcwwan.inf" },
            new string[] { "VoGTDriver.qcwwan.cat", @"baiwang\qcwwan.cat" },
            new string[] { "VoGTDriver.qcusbwwan.sys", @"baiwang\ndis\6.2\amd64\qcusbwwan.sys" },
            new string[] { "VoGTDriver.qcfilter.inf", @"baiwang\qcfilter.inf" },
            new string[] { "VoGTDriver.qcfilter.cat", @"baiwang\qcfilter.cat" },
            new string[] { "VoGTDriver.qcusbfilter.sys", @"baiwang\filter\amd64\qcusbfilter.sys" },
            new string[] { "VoGTDriver.android_winusb.inf", @"android\android_winusb.inf" },
            new string[] { "VoGTDriver.androidwinusba64.cat", @"android\androidwinusba64.cat" },
            new string[] { "VoGTDriver.WdfCoInstaller01009.dll", @"android\amd64\WdfCoInstaller01009.dll" },
            new string[] { "VoGTDriver.WinUSBCoInstaller2.dll", @"android\amd64\WinUSBCoInstaller2.dll" },
        };

        public Installer(Options opt, Action<string> ui)
        {
            _opt = opt ?? new Options();
            _ui = ui;
        }

        void Log(string fmt, params object[] args)
        {
            string msg = (args == null || args.Length == 0) ? fmt : string.Format(fmt, args);
            string line = DateTime.Now.ToString("HH:mm:ss") + "  " + msg;
            if (_ui != null) { try { _ui(line); } catch { } }
            try
            {
                if (_logPath == null)
                {
                    if (!string.IsNullOrEmpty(_opt.LogFile)) _logPath = _opt.LogFile;
                    else
                    {
                        string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "VoGTPlus");
                        Directory.CreateDirectory(dir);
                        _logPath = Path.Combine(dir, "driver_install.log");
                    }
                }
                File.AppendAllText(_logPath, line + Environment.NewLine, Encoding.UTF8);
            }
            catch { }
        }

        public bool IsAdmin
        {
            get
            {
                try
                {
                    WindowsIdentity id = WindowsIdentity.GetCurrent();
                    WindowsPrincipal p = new WindowsPrincipal(id);
                    return p.IsInRole(WindowsBuiltInRole.Administrator);
                }
                catch { return false; }
            }
        }

        public static Version GetRealOsVersion()
        {
            try
            {
                Native.OSVERSIONINFOEX vi = new Native.OSVERSIONINFOEX();
                vi.dwOSVersionInfoSize = Marshal.SizeOf(typeof(Native.OSVERSIONINFOEX));
                if (Native.RtlGetVersion(ref vi) == 0 && vi.dwMajorVersion > 0)
                    return new Version(vi.dwMajorVersion, vi.dwMinorVersion, vi.dwBuildNumber);
            }
            catch { }
            return Environment.OSVersion.Version;
        }

        // ---------------- extraction ----------------
        string ExtractDrivers()
        {
            string root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "VoGTPlus", "driver");
            try
            {
                Directory.CreateDirectory(root);
                Assembly asm = Assembly.GetExecutingAssembly();
                foreach (string[] f in Files)
                {
                    string target = Path.Combine(root, f[1]);
                    string dir = Path.GetDirectoryName(target);
                    if (!Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    using (Stream s = asm.GetManifestResourceStream(f[0]))
                    {
                        if (s == null)
                        {
                            Log("错误：内嵌驱动资源缺失 {0}", f[0]);
                            return null;
                        }
                        using (FileStream fs = new FileStream(target, FileMode.Create, FileAccess.Write))
                        {
                            byte[] buf = new byte[65536];
                            int n;
                            while ((n = s.Read(buf, 0, buf.Length)) > 0) fs.Write(buf, 0, n);
                        }
                    }
                }
                Log("驱动文件已释放到：{0}", root);
                return root;
            }
            catch (Exception ex)
            {
                Log("释放驱动文件失败：{0}", ex.Message);
                return null;
            }
        }

        // ---------------- import INF ----------------
        void ImportInf(string inf)
        {
            if (!File.Exists(inf)) { Log("警告：找不到 {0}", inf); return; }
            try
            {
                StringBuilder dst = new StringBuilder(1024);
                IntPtr comp;
                bool ok = Native.SetupCopyOEMInf(inf, null, Consts.SPOST_PATH, 0, dst, 1024, IntPtr.Zero, out comp);
                if (ok)
                {
                    Log("已导入驱动：{0} -> {1}", Path.GetFileName(inf), dst.ToString());
                    return;
                }
                int err = Marshal.GetLastWin32Error();
                if (err == 183 || err == 0x000005B7)
                {
                    Log("驱动已在驱动库中：{0}", Path.GetFileName(inf));
                    return;
                }
                Log("导入 {0} 返回 0x{1:X}（若已存在可忽略）", Path.GetFileName(inf), err);
            }
            catch (Exception ex) { Log("导入驱动异常：{0}", ex.Message); }
        }

        // ---------------- helpers ----------------
        static string GetString(IntPtr set, ref Native.SP_DEVINFO_DATA d, int prop)
        {
            byte[] buf = new byte[4096];
            int type, need;
            if (Native.SetupDiGetDeviceRegistryProperty(set, ref d, prop, out type, buf, buf.Length, out need))
                return Encoding.Unicode.GetString(buf, 0, Math.Max(0, need - 2)).TrimEnd('\0');
            return null;
        }

        static string[] GetMultiSz(IntPtr set, ref Native.SP_DEVINFO_DATA d, int prop)
        {
            byte[] buf = new byte[8192];
            int type, need;
            if (!Native.SetupDiGetDeviceRegistryProperty(set, ref d, prop, out type, buf, buf.Length, out need))
                return null;
            string s = Encoding.Unicode.GetString(buf, 0, Math.Max(0, need));
            return s.Split(new char[] { '\0' }, StringSplitOptions.RemoveEmptyEntries);
        }

        static string GetInstanceId(IntPtr set, ref Native.SP_DEVINFO_DATA d)
        {
            StringBuilder sb = new StringBuilder(1024);
            int need;
            if (Native.SetupDiGetDeviceInstanceId(set, ref d, sb, sb.Capacity, out need)) return sb.ToString();
            return null;
        }

        static bool OpenDevice(string instanceId, Guid cls, out IntPtr set, out Native.SP_DEVINFO_DATA dev)
        {
            set = Native.SetupDiCreateDeviceInfoList(ref cls, IntPtr.Zero);
            if (set != Native.Invalid)
            {
                dev = new Native.SP_DEVINFO_DATA();
                dev.cbSize = Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA));
                if (Native.SetupDiOpenDeviceInfo(set, instanceId, IntPtr.Zero, 0, ref dev)) return true;
                Native.SetupDiDestroyDeviceInfoList(set);
            }
            set = Native.SetupDiCreateDeviceInfoList(IntPtr.Zero, IntPtr.Zero);
            if (set == Native.Invalid)
            {
                dev = new Native.SP_DEVINFO_DATA();
                return false;
            }
            dev = new Native.SP_DEVINFO_DATA();
            dev.cbSize = Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA));
            if (Native.SetupDiOpenDeviceInfo(set, instanceId, IntPtr.Zero, 0, ref dev)) return true;
            Native.SetupDiDestroyDeviceInfoList(set);
            set = Native.Invalid;
            return false;
        }

        bool IsDeviceStarted(string instanceId)
        {
            IntPtr set;
            Native.SP_DEVINFO_DATA d;
            if (!OpenDevice(instanceId, Guid.Empty, out set, out d)) return false;
            try
            {
                uint status, problem;
                int rc = Native.CM_Get_DevNode_Status(out status, out problem, d.DevInst, 0);
                if (rc != 0) return false;
                return problem == 0 && (status & Consts.DN_STARTED) != 0;
            }
            finally { Native.SetupDiDestroyDeviceInfoList(set); }
        }

        string GetDeviceDesc(string instanceId)
        {
            IntPtr set;
            Native.SP_DEVINFO_DATA d;
            if (!OpenDevice(instanceId, Guid.Empty, out set, out d)) return null;
            try { return GetString(set, ref d, Consts.SPDRP_DEVICEDESC); }
            finally { Native.SetupDiDestroyDeviceInfoList(set); }
        }

        string[] GetCompatibleIds(string instanceId)
        {
            IntPtr set;
            Native.SP_DEVINFO_DATA d;
            if (!OpenDevice(instanceId, Guid.Empty, out set, out d)) return null;
            try { return GetMultiSz(set, ref d, Consts.SPDRP_COMPATIBLEIDS); }
            finally { Native.SetupDiDestroyDeviceInfoList(set); }
        }

        string FindPresentDevice(string hwid)
        {
            int flags = Consts.DIGCF_ALLCLASSES | Consts.DIGCF_PRESENT;
            IntPtr set = Native.SetupDiGetClassDevs(IntPtr.Zero, "USB", IntPtr.Zero, flags);
            if (set == Native.Invalid) return null;
            try
            {
                for (int i = 0; ; i++)
                {
                    Native.SP_DEVINFO_DATA d = new Native.SP_DEVINFO_DATA();
                    d.cbSize = Marshal.SizeOf(typeof(Native.SP_DEVINFO_DATA));
                    if (!Native.SetupDiEnumDeviceInfo(set, i, ref d)) break;
                    string[] hw = GetMultiSz(set, ref d, Consts.SPDRP_HARDWAREID);
                    bool match = false;
                    if (hw != null)
                    {
                        foreach (string h in hw)
                        {
                            if (h != null && h.Equals(hwid, StringComparison.OrdinalIgnoreCase)) { match = true; break; }
                        }
                    }
                    if (!match) continue;
                    string id = GetInstanceId(set, ref d);
                    if (!string.IsNullOrEmpty(id)) return id;
                }
            }
            finally { Native.SetupDiDestroyDeviceInfoList(set); }
            return null;
        }

        // ---------------- force install ----------------
        int ForceInstall(string instanceId, Guid targetClass, string descMatch, string providerHint)
        {
            IntPtr set;
            Native.SP_DEVINFO_DATA dev;
            if (!OpenDevice(instanceId, targetClass, out set, out dev))
            {
                int e = Marshal.GetLastWin32Error();
                Log("错误：无法打开设备（0x{0:X}）。", e);
                return e != 0 ? e : unchecked((int)0xE0000228);
            }
            try
            {
                if (dev.ClassGuid != targetClass)
                {
                    Log("设备当前类：{0}，先归入目标类 {1}……",
                        dev.ClassGuid == Guid.Empty ? "(无)" : dev.ClassGuid.ToString(), targetClass.ToString());
                    byte[] cls = Encoding.Unicode.GetBytes(targetClass.ToString("B") + "\0");
                    if (Native.SetupDiSetDeviceRegistryProperty(set, ref dev, Consts.SPDRP_CLASSGUID, cls, cls.Length))
                    {
                        Native.SetupDiDestroyDeviceInfoList(set);
                        set = IntPtr.Zero;
                        if (!OpenDevice(instanceId, targetClass, out set, out dev))
                        {
                            int e2 = Marshal.GetLastWin32Error();
                            Log("错误：设置设备类后无法重新打开设备（0x{0:X}）。", e2);
                            return e2 != 0 ? e2 : unchecked((int)0xE0000228);
                        }
                    }
                    else Log("警告：设置设备类失败（0x{0:X}），继续尝试。", Marshal.GetLastWin32Error());
                }

                Native.SP_DRVINFO_DATA best;
                if (!FindDriver(set, ref dev, descMatch, providerHint, out best))
                {
                    Log("错误：驱动库中找不到 “{0}” 条目；请确认对应 INF 已成功导入。", descMatch);
                    return unchecked((int)0xE0000228);
                }
                Log("选中驱动：{0} / {1} / 版本 0x{2:X}", best.Description, best.ProviderName, best.DriverVersion);

                int errDif;
                if (!Native.SetupDiSetSelectedDriver(set, ref dev, ref best))
                {
                    errDif = Marshal.GetLastWin32Error();
                    Log("SetSelectedDriver 返回 0x{0:X}，改用 DiInstallDevice……", errDif);
                }
                else if (Native.SetupDiCallClassInstaller(Consts.DIF_INSTALLDEVICE, set, ref dev))
                {
                    Log("DIF_INSTALLDEVICE 安装完成。");
                    return 0;
                }
                else
                {
                    errDif = Marshal.GetLastWin32Error();
                    Log("DIF_INSTALLDEVICE 返回 0x{0:X}，改用 DiInstallDevice 再试……", errDif);
                }

                if (!FindDriver(set, ref dev, descMatch, providerHint, out best))
                    return errDif != 0 ? errDif : unchecked((int)0xE0000228);
                bool reboot = false;
                if (Native.DiInstallDevice(IntPtr.Zero, set, ref dev, ref best, 0, out reboot))
                {
                    Log("DiInstallDevice 安装完成{0}。", reboot ? "（需重启生效）" : "");
                    return 0;
                }
                int errDi = Marshal.GetLastWin32Error();
                Log("DiInstallDevice 返回 0x{0:X}。", errDi);
                return errDi != 0 ? errDi : errDif;
            }
            finally
            {
                if (set != IntPtr.Zero && set != Native.Invalid) Native.SetupDiDestroyDeviceInfoList(set);
            }
        }

        bool FindDriver(IntPtr set, ref Native.SP_DEVINFO_DATA dev, string descMatch, string providerHint, out Native.SP_DRVINFO_DATA best)
        {
            best = new Native.SP_DRVINFO_DATA();
            best.cbSize = Marshal.SizeOf(typeof(Native.SP_DRVINFO_DATA));
            Native.SetupDiDestroyDriverInfoList(set, ref dev, Consts.SPDIT_CLASSDRIVER);
            if (!Native.SetupDiBuildDriverInfoList(set, ref dev, Consts.SPDIT_CLASSDRIVER))
            {
                Log("BuildDriverInfoList 失败（0x{0:X}）。", Marshal.GetLastWin32Error());
                return false;
            }
            bool found = false;
            long bestVer = -1;
            for (int i = 0; ; i++)
            {
                Native.SP_DRVINFO_DATA cur = new Native.SP_DRVINFO_DATA();
                cur.cbSize = Marshal.SizeOf(typeof(Native.SP_DRVINFO_DATA));
                if (!Native.SetupDiEnumDriverInfo(set, ref dev, Consts.SPDIT_CLASSDRIVER, i, ref cur)) break;
                string prov = cur.ProviderName ?? "";
                string desc = cur.Description ?? "";
                if (desc.IndexOf(descMatch, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (!string.IsNullOrEmpty(providerHint) && prov.IndexOf(providerHint, StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (!found || cur.DriverVersion > bestVer) { bestVer = cur.DriverVersion; best = cur; found = true; }
            }
            return found;
        }

        // return: 0 = installed, -1 = not present / skipped ok, >0 = failure
        int InstallTarget(string hwid, Guid cls, string desc, string providerHint, bool requirePrivateClass, string label)
        {
            string inst = FindPresentDevice(hwid);
            if (inst == null)
            {
                Log("跳过 {0}（{1}）：未检测到该设备接口（模块未插入，或当前 USB 模式没有此接口）。", label, hwid);
                return -1;
            }
            if (requirePrivateClass)
            {
                string[] comp = GetCompatibleIds(inst);
                bool priv = false;
                if (comp != null)
                {
                    foreach (string c in comp)
                    {
                        if (c != null && c.IndexOf("Class_ff&SubClass_ff", StringComparison.OrdinalIgnoreCase) >= 0) { priv = true; break; }
                    }
                }
                if (!priv)
                {
                    Log("跳过 {0}（{1}）：当前接口不是私有/RNDIS 接口（可能处于 ECM 模式），不安装 {2}。", label, hwid, desc);
                    return -1;
                }
            }
            string curDesc = GetDeviceDesc(inst);
            bool up = IsDeviceStarted(inst);
            if (!_opt.Reinstall && up && curDesc != null && curDesc.IndexOf(desc, StringComparison.OrdinalIgnoreCase) >= 0)
            {
                Log("跳过 {0}（{1}）：已使用 “{2}” 且运行正常（/reinstall 可强制重装）。", label, inst, desc);
                return -1;
            }
            Log("开始为 {0}（{1}）安装 “{2}”……", label, inst, desc);
            int rc = ForceInstall(inst, cls, desc, providerHint);
            if (rc == 0)
            {
                Thread.Sleep(2200);
                bool ok = IsDeviceStarted(inst);
                Log("完成 {0}：{1}，设备描述：{2}", label, ok ? "设备已启动" : "安装已调用但设备尚未启动（可能需要重启/拔插）", GetDeviceDesc(inst) ?? "");
                return 0;
            }
            Log("失败 {0}：错误 0x{1:X}。可在设备管理器手动“更新驱动程序→从列表选取”。", label, rc);
            return rc;
        }

        public int Run()
        {
            Version osv = GetRealOsVersion();
            Log("==== VoGT+ 驱动安装程序 ====");
            Log("系统：Windows {0}（{1} 位）；当前进程管理员：{2}", osv,
                Environment.Is64BitOperatingSystem ? "64" : "32", IsAdmin ? "是" : "否");
            if (!Environment.Is64BitOperatingSystem)
                Log("警告：本安装包仅包含 64 位驱动，32 位系统请手动安装。");
            if (!IsAdmin)
                Log("警告：当前不是管理员权限，驱动安装会失败（请右键“以管理员身份运行”）。");

            string root = ExtractDrivers();
            if (root == null) return 10;

            // import signed driver packages (any matching devices bind automatically, e.g. ADB by class ID)
            ImportInf(Path.Combine(root, @"qcser\qcser.inf"));
            ImportInf(Path.Combine(root, @"baiwang\qcwwan.inf"));
            ImportInf(Path.Combine(root, @"baiwang\qcfilter.inf"));
            ImportInf(Path.Combine(root, @"android\android_winusb.inf"));

            int ok = 0, fail = 0, skip = 0;
            int rc;
            rc = InstallTarget(Consts.AtHwid2, Consts.PortsClass, Consts.AtDesc, "Qualcomm", false, "AT / MI_02");
            if (rc > 0) fail++; else if (rc == 0) ok++; else skip++;
            rc = InstallTarget(Consts.AtHwid3, Consts.PortsClass, Consts.AtDesc, "Qualcomm", false, "AT2 / MI_03");
            if (rc > 0) fail++; else if (rc == 0) ok++; else skip++;
            rc = InstallTarget(Consts.AdbHwid, Consts.AndroidClass, Consts.AdbDesc, "", false, "ADB / MI_05");
            if (rc > 0) fail++; else if (rc == 0) ok++; else skip++;
            rc = InstallTarget(Consts.NdisHwid, Consts.NetClass, Consts.NdisDesc, "BAIWANG", true, "NDIS / MI_04");
            if (rc > 0) fail++; else if (rc == 0) ok++; else skip++;

            Log("");
            Log("== 结果：安装成功 {0}，失败 {1}，跳过/未插入 {2} ==", ok, fail, skip);
            Log("AT 口应出现在“设备管理器 → 端口”：Qualcomm HS-USB AT Port 9003 (COMx)，波特率 115200。");
            Log("若刚切换过 USB 模式（30/31）或设备尚未重新枚举，请拔插模块或重启后重新运行本程序。");
            Log("日志文件：{0}", _logPath ?? "");
            return fail > 0 ? 30 : 0;
        }
    }

    // ------------------------------------------------------------------
    public sealed class MainForm : Form
    {
        readonly Options _opt;
        readonly Label _status;
        readonly TextBox _log;
        readonly ProgressBar _bar;
        readonly Button _close;
        readonly CheckBox _chkReinstall;
        Thread _thread;
        volatile bool _running;
        public bool AutoStart = true;

        public MainForm(Options opt)
        {
            _opt = opt ?? new Options();
            Text = "VoGT+ 驱动安装程序";
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size(700, 480);
            Font = new Font("Microsoft YaHei UI", 9f);
            BackColor = Color.White;

            Label title = new Label();
            title.Text = "VoGT+ 驱动安装程序";
            title.Font = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold);
            title.AutoSize = true;
            title.Location = new Point(18, 14);
            Controls.Add(title);

            Label sub = new Label();
            sub.Text = "DJI Cellular Dongle 2 / Fibocom NL668T-GL（USB VID_2CA3 PID_4009）";
            sub.ForeColor = Color.Gray;
            sub.AutoSize = true;
            sub.Location = new Point(20, 52);
            Controls.Add(sub);

            Label sub2 = new Label();
            sub2.Text = "安装：Qualcomm AT 串口驱动（MI_02/MI_03）+ ADB 驱动（MI_05）+ Baiwang NDIS 网卡驱动（MI_04）";
            sub2.ForeColor = Color.Gray;
            sub2.AutoSize = true;
            sub2.Location = new Point(20, 72);
            Controls.Add(sub2);

            _status = new Label();
            _status.Text = "正在准备……";
            _status.AutoSize = true;
            _status.Location = new Point(20, 100);
            Controls.Add(_status);

            _bar = new ProgressBar();
            _bar.Location = new Point(20, 124);
            _bar.Size = new Size(660, 16);
            _bar.Style = ProgressBarStyle.Marquee;
            _bar.MarqueeAnimationSpeed = 25;
            Controls.Add(_bar);

            _log = new TextBox();
            _log.Multiline = true;
            _log.ReadOnly = true;
            _log.ScrollBars = ScrollBars.Vertical;
            _log.Location = new Point(20, 150);
            _log.Size = new Size(660, 270);
            _log.BackColor = Color.FromArgb(250, 250, 250);
            _log.Font = new Font("Consolas", 8.5f);
            Controls.Add(_log);

            _chkReinstall = new CheckBox();
            _chkReinstall.Text = "强制重新安装（修复）";
            _chkReinstall.AutoSize = true;
            _chkReinstall.Location = new Point(20, 432);
            Controls.Add(_chkReinstall);

            _close = new Button();
            _close.Text = "关闭";
            _close.Enabled = false;
            _close.Location = new Point(586, 428);
            _close.Size = new Size(94, 28);
            _close.Click += delegate { Close(); };
            Controls.Add(_close);

            FormClosing += OnFormClosing;
            Shown += delegate { if (AutoStart) StartWork(); };
        }

        void OnFormClosing(object sender, FormClosingEventArgs e)
        {
            if (_running)
            {
                e.Cancel = true;
                MessageBox.Show(this, "安装正在进行，请等待完成。", "提示", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        void Append(string line)
        {
            if (InvokeRequired) { try { BeginInvoke(new Action<string>(Append), line); } catch { } return; }
            _log.AppendText(line + Environment.NewLine);
        }

        void SetStatus(string s)
        {
            if (InvokeRequired) { try { BeginInvoke(new Action<string>(SetStatus), s); } catch { } return; }
            _status.Text = s;
        }

        void StartWork()
        {
            _running = true;
            Options o = new Options();
            o.LogFile = _opt.LogFile;
            o.Reinstall = _opt.Reinstall || _chkReinstall.Checked;
            _thread = new Thread(delegate()
            {
                int rc = 1;
                try
                {
                    Installer inst = new Installer(o, Append);
                    rc = inst.Run();
                }
                catch (Exception ex)
                {
                    Append("异常：" + ex);
                }
                finally
                {
                    _running = false;
                    SetStatus(rc == 0 ? "完成" : "未完全成功（代码 " + rc + "）");
                    if (InvokeRequired) { try { BeginInvoke(new Action<int>(FinishUI), rc); } catch { } }
                    else { FinishUI(rc); }
                }
            });
            _thread.IsBackground = true;
            _thread.Start();
        }

        void FinishUI(int rc)
        {
            _bar.Style = ProgressBarStyle.Continuous;
            _bar.Value = 100;
            _close.Enabled = true;
            string msg = rc == 0
                ? "驱动安装完成。\r\n\r\nAT 口：设备管理器 → 端口 → Qualcomm HS-USB AT Port 9003 (COMx)\r\nADB：Android Composite ADB Interface\r\n网卡（私有/QMI 模式）：Baiwang Wireless Ethernet Adapter\r\n\r\n若设备尚未枚举，请拔插模块或重启后重试。"
                : "安装未完全成功（代码 " + rc + "）。\r\n\r\n请查看窗口中的日志（C:\\ProgramData\\VoGTPlus\\driver_install.log），必要时在设备管理器中手动更新驱动。";
            MessageBox.Show(this, msg, "VoGT+ 驱动安装", MessageBoxButtons.OK, rc == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
        }
    }

    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Options opt = Options.Parse(args);
            if (opt.Silent)
            {
                try
                {
                    Installer inst = new Installer(opt, Console.WriteLine);
                    int rc = inst.Run();
                    Console.WriteLine("退出码：" + rc);
                    return rc;
                }
                catch (Exception ex)
                {
                    Console.WriteLine("异常：" + ex);
                    return 99;
                }
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new MainForm(opt));
            return 0;
        }
    }
}
