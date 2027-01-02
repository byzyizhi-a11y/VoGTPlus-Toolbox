// VoGT+ Toolbox (V1.0, Windows-first redesign)
// Target: DJI Cellular Dongle 2 (IG831T) / Fibocom NL668T-GL / Qualcomm MDM9607 (9x07)
// Layout: top bar + left navigation + bottom live log.
// Pages: 设备 / 连接 / 语音 / 网络诊断 / AT 指令 / 串口
// Extra: --selftest <outfile> runs headless AT diagnostics (for verification).
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.IO.Ports;
using System.Linq;
using System.Management;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace VoGTPlus
{
    // ===================== logging =====================
    public enum LogSource { At = 0, Device = 1, Net = 2, Voice = 3, System = 4 }

    public class LogEntry
    {
        public DateTime Time;
        public LogSource Source;
        public string Text;
    }

    public class LogHub
    {
        private readonly List<LogEntry> _entries = new List<LogEntry>();
        private readonly object _lock = new object();
        public event Action<LogEntry> Added;

        public void Add(LogSource src, string text)
        {
            var e = new LogEntry { Time = DateTime.Now, Source = src, Text = text ?? "" };
            lock (_lock)
            {
                _entries.Add(e);
                if (_entries.Count > 3000) _entries.RemoveRange(0, 500);
            }
            var h = Added;
            if (h != null) h(e);
        }

        public List<LogEntry> Snapshot()
        {
            lock (_lock) { return new List<LogEntry>(_entries); }
        }
    }

    // ===================== persistence =====================
    public class Settings
    {
        public string LastPort = "";
        public string Apn = "cmnet";
        public int Cid = 1;
        public string Number = "10086";
        public bool AutoStatus = true;
        public bool Notify = true;
        public bool AutoRebootAfterCall = false;
    }

    public class PersistData
    {
        public Settings Settings = new Settings();
        public List<string> Favorites = new List<string>();
        public List<string> History = new List<string>();
    }

    public static class Store
    {
        public static readonly string Dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "VoGTPlus");
        private static readonly JavaScriptSerializer Ser = new JavaScriptSerializer();

        public static PersistData Load()
        {
            try
            {
                string f = Path.Combine(Dir, "config.json");
                if (File.Exists(f))
                {
                    var d = Ser.Deserialize<PersistData>(File.ReadAllText(f, Encoding.UTF8));
                    if (d != null)
                    {
                        if (d.Settings == null) d.Settings = new Settings();
                        if (d.Favorites == null) d.Favorites = new List<string>();
                        if (d.History == null) d.History = new List<string>();
                        return d;
                    }
                }
            }
            catch { }
            return new PersistData();
        }

        public static void Save(PersistData d)
        {
            try
            {
                Directory.CreateDirectory(Dir);
                File.WriteAllText(Path.Combine(Dir, "config.json"), Ser.Serialize(d), Encoding.UTF8);
            }
            catch { }
        }
    }

    // ===================== voice audio (WinMM UAC2 <-> PC mic/speaker) =====================
    public sealed class AudioDev
    {
        public int Index;
        public string Name;
        public AudioDev(int index, string name) { Index = index; Name = name ?? ""; }
        public override string ToString() { return Name; }
    }

    /// <summary>
    /// One bidirectional WinMM path: records from inDev and plays to outDev.
    /// Used for both (module mic -> PC speaker) and (PC mic -> module speaker).
    /// </summary>
    public sealed class VoiceAudioPath : IDisposable
    {
        [StructLayout(LayoutKind.Sequential)]
        struct WAVEFORMATEX
        {
            public ushort wFormatTag;
            public ushort nChannels;
            public uint nSamplesPerSec;
            public uint nAvgBytesPerSec;
            public ushort nBlockAlign;
            public ushort wBitsPerSample;
            public ushort cbSize;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct WAVEHDR
        {
            public IntPtr lpData;
            public uint dwBufferLength;
            public uint dwBytesRecorded;
            public IntPtr dwUser;
            public uint dwFlags;
            public uint dwLoops;
            public IntPtr lpNext;
            public IntPtr reserved;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WAVEINCAPS
        {
            public ushort wMid, wPid;
            public uint vDriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szPname;
            public uint dwFormats;
            public ushort wChannels, wReserved1;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct WAVEOUTCAPS
        {
            public ushort wMid, wPid;
            public uint vDriverVersion;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string szPname;
            public uint dwFormats;
            public ushort wChannels, wReserved1;
            public uint dwSupport;
        }

        const uint CALLBACK_NULL = 0x00000000;
        const uint CALLBACK_EVENT = 0x00050000;
        const uint WHDR_DONE = 0x00000001;

        [DllImport("winmm.dll")] static extern uint waveInGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern uint waveInGetDevCaps(IntPtr uDeviceID, ref WAVEINCAPS caps, uint cb);
        [DllImport("winmm.dll")] static extern uint waveOutGetNumDevs();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern uint waveOutGetDevCaps(IntPtr uDeviceID, ref WAVEOUTCAPS caps, uint cb);
        [DllImport("winmm.dll")] static extern uint waveInOpen(out IntPtr hwi, IntPtr uDeviceID, ref WAVEFORMATEX wfx, IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")] static extern uint waveInPrepareHeader(IntPtr hwi, IntPtr hdr, uint cb);
        [DllImport("winmm.dll")] static extern uint waveInUnprepareHeader(IntPtr hwi, IntPtr hdr, uint cb);
        [DllImport("winmm.dll")] static extern uint waveInAddBuffer(IntPtr hwi, IntPtr hdr, uint cb);
        [DllImport("winmm.dll")] static extern uint waveInStart(IntPtr hwi);
        [DllImport("winmm.dll")] static extern uint waveInStop(IntPtr hwi);
        [DllImport("winmm.dll")] static extern uint waveInReset(IntPtr hwi);
        [DllImport("winmm.dll")] static extern uint waveInClose(IntPtr hwi);
        [DllImport("winmm.dll")] static extern uint waveOutOpen(out IntPtr hwo, IntPtr uDeviceID, ref WAVEFORMATEX wfx, IntPtr callback, IntPtr instance, uint flags);
        [DllImport("winmm.dll")] static extern uint waveOutPrepareHeader(IntPtr hwo, IntPtr hdr, uint cb);
        [DllImport("winmm.dll")] static extern uint waveOutUnprepareHeader(IntPtr hwo, IntPtr hdr, uint cb);
        [DllImport("winmm.dll")] static extern uint waveOutWrite(IntPtr hwo, IntPtr hdr, uint cb);
        [DllImport("winmm.dll")] static extern uint waveOutReset(IntPtr hwo);
        [DllImport("winmm.dll")] static extern uint waveOutClose(IntPtr hwo);

        public static List<AudioDev> GetInputDevices()
        {
            var list = new List<AudioDev>();
            uint n = waveInGetNumDevs();
            for (uint i = 0; i < n; i++)
            {
                WAVEINCAPS c = new WAVEINCAPS();
                if (waveInGetDevCaps(new IntPtr((int)i), ref c, (uint)Marshal.SizeOf(typeof(WAVEINCAPS))) == 0)
                    list.Add(new AudioDev((int)i, c.szPname));
            }
            return list;
        }

        public static List<AudioDev> GetOutputDevices()
        {
            var list = new List<AudioDev>();
            uint n = waveOutGetNumDevs();
            for (uint i = 0; i < n; i++)
            {
                WAVEOUTCAPS c = new WAVEOUTCAPS();
                if (waveOutGetDevCaps(new IntPtr((int)i), ref c, (uint)Marshal.SizeOf(typeof(WAVEOUTCAPS))) == 0)
                    list.Add(new AudioDev((int)i, c.szPname));
            }
            return list;
        }

        IntPtr _hIn, _hOut;
        public volatile bool MuteInput;
        public int TcpPort;
        TcpClient _tcp;
        NetworkStream _tcpStream;
        Thread _netThread;
        TcpClient _tcpDown;
        NetworkStream _downStream;
        Thread _downThread;
        int _downPort;
        readonly ConcurrentQueue<byte[]> _tcpQ = new ConcurrentQueue<byte[]>();
        AutoResetEvent _evt;
        Thread _inThread, _outThread;
        volatile bool _stop;
        readonly ConcurrentQueue<byte[]> _q = new ConcurrentQueue<byte[]>();
        readonly List<IntPtr> _inHdrs = new List<IntPtr>();
        readonly List<IntPtr> _inBufs = new List<IntPtr>();
        readonly int _hdrSize = Marshal.SizeOf(typeof(WAVEHDR));
        int _rate;
        int _blockAlign = 2;

        public bool IsRunning { get { return _hIn != IntPtr.Zero || _hOut != IntPtr.Zero; } }

        public bool Start(int inDev, int outDev, out string error)
        {
            error = null;
            // Downlink only uses the module UAC2 gadget: 48000/2ch.  The
            // UAC gadget's capture side is 44100 and simultaneous 48k/44.1k
            // UAC streams produce a loud ~640 Hz noise, so uplink is carried
            // over ADB/TCP (see StartTcp) instead of the UAC capture side.
            int[][] fmts = new int[][]
            {
                new int[] { 2, 48000 }, new int[] { 2, 44100 },
                new int[] { 1, 48000 }, new int[] { 1, 44100 },
                new int[] { 1, 8000 }, new int[] { 1, 16000 },
                new int[] { 2, 8000 }, new int[] { 2, 16000 }
            };
            foreach (int[] f in fmts)
            {
                if (TryOpen(inDev, outDev, f[1], f[0]))
                {
                    _rate = f[1];
                    _blockAlign = f[0] * 2;
                    _evt = new AutoResetEvent(false);
                    _stop = false;
                    StartCapture();
                    _inThread = new Thread(CaptureLoop); _inThread.IsBackground = true; _inThread.Start();
                    _outThread = new Thread(PlayLoop); _outThread.IsBackground = true; _outThread.Start();
                    return true;
                }
            }
            error = "无法打开音频设备（8000/16000/44100/48000 Hz 均失败，或设备被占用）";
            return false;
        }

        // ---- ADB/TCP uplink (keeps the UAC gadget downlink-only) ----
        bool TryOpenInput(int inDev, int rate, int channels)
        {
            WAVEFORMATEX fmt = new WAVEFORMATEX();
            fmt.wFormatTag = 1;
            fmt.nChannels = (ushort)channels;
            fmt.nSamplesPerSec = (uint)rate;
            fmt.wBitsPerSample = 16;
            fmt.nBlockAlign = (ushort)(channels * 2);
            fmt.nAvgBytesPerSec = (uint)(rate * channels * 2);
            fmt.cbSize = 0;
            IntPtr hIn = IntPtr.Zero;
            AutoResetEvent evt = new AutoResetEvent(false);
            uint r = waveInOpen(out hIn, new IntPtr(inDev), ref fmt, evt.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CALLBACK_EVENT);
            if (r != 0) { evt.Close(); return false; }
            _hIn = hIn; _hOut = IntPtr.Zero; _evt = evt;
            return true;
        }

        public bool StartTcp(int inDev, int port, out string error)
        {
            error = null;
            TcpPort = port;
            int[][] fmts = new int[][] { new int[] { 2, 48000 }, new int[] { 2, 44100 }, new int[] { 1, 48000 }, new int[] { 1, 44100 } };
            foreach (int[] f in fmts)
            {
                if (TryOpenInput(inDev, f[1], f[0]))
                {
                    _rate = f[1];
                    _blockAlign = f[0] * 2;
                    _stop = false;
                    StartCapture();
                    _inThread = new Thread(CaptureLoop); _inThread.IsBackground = true; _inThread.Start();
                    _netThread = new Thread(TcpSendLoop); _netThread.IsBackground = true; _netThread.Start();
                    return true;
                }
            }
            error = "无法打开电脑麦克风（48000/44100 Hz 均失败）";
            return false;
        }

        bool TryOpenOutput(int outDev, int rate, int channels)
        {
            WAVEFORMATEX fmt = new WAVEFORMATEX();
            fmt.wFormatTag = 1;
            fmt.nChannels = (ushort)channels;
            fmt.nSamplesPerSec = (uint)rate;
            fmt.wBitsPerSample = 16;
            fmt.nBlockAlign = (ushort)(channels * 2);
            fmt.nAvgBytesPerSec = (uint)(rate * channels * 2);
            fmt.cbSize = 0;
            IntPtr hOut = IntPtr.Zero;
            uint r = waveOutOpen(out hOut, new IntPtr(outDev), ref fmt, IntPtr.Zero, IntPtr.Zero, CALLBACK_NULL);
            if (r != 0) return false;
            _hIn = IntPtr.Zero; _hOut = hOut;
            return true;
        }

        public bool StartTcpDownlink(int outDev, int port, out string error)
        {
            error = null;
            _downPort = port;
            int[][] fmts = new int[][] { new int[] { 2, 48000 }, new int[] { 2, 44100 } };
            foreach (int[] f in fmts)
            {
                if (TryOpenOutput(outDev, f[1], f[0]))
                {
                    _rate = f[1];
                    _blockAlign = f[0] * 2;
                    _stop = false;
                    _outThread = new Thread(PlayLoop); _outThread.IsBackground = true; _outThread.Start();
                    _downThread = new Thread(TcpDownlinkLoop); _downThread.IsBackground = true; _downThread.Start();
                    return true;
                }
            }
            error = "无法打开电脑扬声器（48000/44100 Hz 均失败）";
            return false;
        }

        void TcpDownlinkLoop()
        {
            while (!_stop)
            {
                try
                {
                    if (_tcpDown == null)
                    {
                        var c = new TcpClient();
                        try { c.Connect(IPAddress.Loopback, _downPort); }
                        catch { try { c.Close(); } catch { } Thread.Sleep(100); continue; }
                        _tcpDown = c;
                        _downStream = c.GetStream();
                    }
                    byte[] pcm = new byte[320];
                    int off = 0;
                    while (off < 320 && !_stop)
                    {
                        int n = _downStream.Read(pcm, off, 320 - off);
                        if (n <= 0) throw new IOException("dlink closed");
                        off += n;
                    }
                    if (_stop) break;
                    int ratio = _rate / 8000; if (ratio < 1) ratio = 1;
                    int frames = 160 * ratio;
                    byte[] outb = new byte[frames * 4];
                    for (int i = 0; i < 160; i++)
                    {
                        short s = (short)(pcm[2 * i] | (pcm[2 * i + 1] << 8));
                        byte lo = (byte)(s & 0xff), hi = (byte)((s >> 8) & 0xff);
                        for (int k = 0; k < ratio; k++)
                        {
                            int idx = (i * ratio + k) * 4;
                            outb[idx] = lo; outb[idx + 1] = hi;
                            outb[idx + 2] = lo; outb[idx + 3] = hi;
                        }
                    }
                    while (_q.Count > 40) { byte[] junk; _q.TryDequeue(out junk); }
                    _q.Enqueue(outb);
                }
                catch
                {
                    try { if (_tcpDown != null) _tcpDown.Close(); } catch { }
                    _tcpDown = null; _downStream = null;
                    Thread.Sleep(100);
                }
            }
            try { if (_tcpDown != null) _tcpDown.Close(); } catch { }
            _tcpDown = null; _downStream = null;
        }

        byte[] ConvertTo8k(byte[] data)
        {
            int channels = _blockAlign / 2;
            if (channels < 1) channels = 1;
            int frames = data.Length / _blockAlign;
            int ratio = _rate / 8000;
            if (ratio < 1) ratio = 1;
            int outFrames = frames / ratio;
            if (outFrames <= 0) return null;
            byte[] outp = new byte[outFrames * 2];
            for (int j = 0; j < outFrames; j++)
            {
                long sum = 0; int cnt = 0;
                for (int k = 0; k < ratio; k++)
                {
                    int idx = (j * ratio + k) * _blockAlign;
                    if (idx + 1 >= data.Length) break;
                    for (int c = 0; c < channels; c++)
                    {
                        int p = idx + c * 2;
                        if (p + 1 >= data.Length) break;
                        sum += (short)(data[p] | (data[p + 1] << 8));
                        cnt++;
                    }
                }
                short v = cnt > 0 ? (short)(sum / cnt) : (short)0;
                outp[2 * j] = (byte)(v & 0xff);
                outp[2 * j + 1] = (byte)((v >> 8) & 0xff);
            }
            return outp;
        }

        void TcpSendLoop()
        {
            while (!_stop)
            {
                try
                {
                    if (_tcp == null)
                    {
                        var c = new TcpClient();
                        try { c.Connect(IPAddress.Loopback, TcpPort); }
                        catch { try { c.Close(); } catch { } Thread.Sleep(100); continue; }
                        _tcp = c;
                        _tcpStream = c.GetStream();
                    }
                    byte[] data;
                    if (!_tcpQ.TryDequeue(out data)) { Thread.Sleep(2); continue; }
                    if (data.Length > 0) _tcpStream.Write(data, 0, data.Length);
                }
                catch
                {
                    try { if (_tcp != null) _tcp.Close(); } catch { }
                    _tcp = null; _tcpStream = null;
                    Thread.Sleep(100);
                }
            }
            try { if (_tcp != null) _tcp.Close(); } catch { }
            _tcp = null; _tcpStream = null;
        }

        public bool StartByName(string inName, string outName, out string error)
        {
            error = null;
            List<AudioDev> ins = GetInputDevices();
            List<AudioDev> outs = GetOutputDevices();
            AudioDev inDev = null, outDev = null;
            foreach (AudioDev d in ins) if (string.Equals(d.Name, inName, StringComparison.OrdinalIgnoreCase)) { inDev = d; break; }
            foreach (AudioDev d in outs) if (string.Equals(d.Name, outName, StringComparison.OrdinalIgnoreCase)) { outDev = d; break; }
            if (inDev == null || outDev == null)
            {
                error = "音频设备已变化（输入=" + (inName ?? "") + "，输出=" + (outName ?? "") + "）";
                return false;
            }
            return Start(inDev.Index, outDev.Index, out error);
        }

        bool TryOpen(int inDev, int outDev, int rate, int channels)
        {
            WAVEFORMATEX fmt = new WAVEFORMATEX();
            fmt.wFormatTag = 1;
            fmt.nChannels = (ushort)channels;
            fmt.nSamplesPerSec = (uint)rate;
            fmt.wBitsPerSample = 16;
            fmt.nBlockAlign = (ushort)(channels * 2);
            fmt.nAvgBytesPerSec = (uint)(rate * channels * 2);
            fmt.cbSize = 0;

            IntPtr hIn = IntPtr.Zero, hOut = IntPtr.Zero;
            AutoResetEvent evt = new AutoResetEvent(false);
            uint r1 = waveInOpen(out hIn, new IntPtr(inDev), ref fmt, evt.SafeWaitHandle.DangerousGetHandle(), IntPtr.Zero, CALLBACK_EVENT);
            if (r1 != 0) return false;
            uint r2 = waveOutOpen(out hOut, new IntPtr(outDev), ref fmt, IntPtr.Zero, IntPtr.Zero, CALLBACK_NULL);
            if (r2 != 0)
            {
                try { waveInClose(hIn); } catch { }
                evt.Close();
                return false;
            }
            _hIn = hIn; _hOut = hOut; _evt = evt;
            return true;
        }

        void StartCapture()
        {
            int bufBytes = Math.Max(160, _rate * _blockAlign * 20 / 1000);
            _inHdrs.Clear(); _inBufs.Clear();
            for (int i = 0; i < 4; i++)
            {
                IntPtr buf = Marshal.AllocHGlobal(bufBytes);
                IntPtr hdr = Marshal.AllocHGlobal(_hdrSize);
                WAVEHDR h = new WAVEHDR();
                h.lpData = buf;
                h.dwBufferLength = (uint)bufBytes;
                Marshal.StructureToPtr(h, hdr, false);
                waveInPrepareHeader(_hIn, hdr, (uint)_hdrSize);
                waveInAddBuffer(_hIn, hdr, (uint)_hdrSize);
                _inBufs.Add(buf);
                _inHdrs.Add(hdr);
            }
            waveInStart(_hIn);
        }

        void CaptureLoop()
        {
            while (!_stop)
            {
                try
                {
                    _evt.WaitOne(100);
                    for (int i = 0; i < _inHdrs.Count; i++)
                    {
                        IntPtr hdrPtr = _inHdrs[i];
                        WAVEHDR h = (WAVEHDR)Marshal.PtrToStructure(hdrPtr, typeof(WAVEHDR));
                        if ((h.dwFlags & WHDR_DONE) == 0) continue;
                        if (h.dwBytesRecorded > 0 && h.lpData != IntPtr.Zero)
                        {
                            byte[] data = new byte[h.dwBytesRecorded];
                            Marshal.Copy(h.lpData, data, 0, data.Length);
                            if (MuteInput) Array.Clear(data, 0, data.Length);
                            if (TcpPort > 0)
                            {
                                byte[] pcm8 = ConvertTo8k(data);
                                if (pcm8 != null && pcm8.Length > 0)
                                {
                                    while (_tcpQ.Count > 50) { byte[] junk; _tcpQ.TryDequeue(out junk); }
                                    _tcpQ.Enqueue(pcm8);
                                }
                            }
                            else
                            {
                                while (_q.Count > 40) { byte[] junk; _q.TryDequeue(out junk); }
                                _q.Enqueue(data);
                            }
                        }
                        h.dwFlags &= ~WHDR_DONE;
                        Marshal.StructureToPtr(h, hdrPtr, false);
                        waveInAddBuffer(_hIn, hdrPtr, (uint)_hdrSize);
                    }
                }
                catch { break; }
            }
        }

        void PlayLoop()
        {
            // Keep several 20 ms waveOut buffers queued.  Waiting for each
            // 20 ms buffer to complete before submitting the next one made
            // playback ~1.6x slow (2 s of audio took ~3.3 s) and, together
            // with network backlog, sounded like 0.25x slow-motion.
            Queue<IntPtr> pending = new Queue<IntPtr>();
            try
            {
                while (!_stop)
                {
                    try
                    {
                        while (pending.Count < 8)
                        {
                            byte[] data;
                            if (!_q.TryDequeue(out data)) break;
                            if (data.Length == 0) continue;
                            IntPtr buf = Marshal.AllocHGlobal(data.Length);
                            Marshal.Copy(data, 0, buf, data.Length);
                            IntPtr hdr = Marshal.AllocHGlobal(_hdrSize);
                            WAVEHDR h = new WAVEHDR();
                            h.lpData = buf;
                            h.dwBufferLength = (uint)data.Length;
                            Marshal.StructureToPtr(h, hdr, false);
                            waveOutPrepareHeader(_hOut, hdr, (uint)_hdrSize);
                            waveOutWrite(_hOut, hdr, (uint)_hdrSize);
                            pending.Enqueue(hdr);
                        }
                        if (pending.Count > 0)
                        {
                            IntPtr hd = pending.Peek();
                            WAVEHDR hh = (WAVEHDR)Marshal.PtrToStructure(hd, typeof(WAVEHDR));
                            if ((hh.dwFlags & WHDR_DONE) != 0)
                            {
                                waveOutUnprepareHeader(_hOut, hd, (uint)_hdrSize);
                                Marshal.FreeHGlobal(hh.lpData);
                                Marshal.FreeHGlobal(hd);
                                pending.Dequeue();
                            }
                            else Thread.Sleep(1);
                        }
                        else Thread.Sleep(2);
                    }
                    catch { break; }
                }
            }
            finally
            {
                try { if (_hOut != IntPtr.Zero) waveOutReset(_hOut); } catch { }
                while (pending.Count > 0)
                {
                    IntPtr hd = pending.Dequeue();
                    try
                    {
                        WAVEHDR hh = (WAVEHDR)Marshal.PtrToStructure(hd, typeof(WAVEHDR));
                        waveOutUnprepareHeader(_hOut, hd, (uint)_hdrSize);
                        Marshal.FreeHGlobal(hh.lpData);
                        Marshal.FreeHGlobal(hd);
                    }
                    catch { }
                }
            }
        }

        public void Stop()
        {
            if (_hIn == IntPtr.Zero && _hOut == IntPtr.Zero) return;
            _stop = true;
            try { if (_tcp != null) _tcp.Close(); } catch { }
            try { if (_tcpDown != null) _tcpDown.Close(); } catch { }
            try { waveInStop(_hIn); } catch { }
            try { waveInReset(_hIn); } catch { }
            try { if (_inThread != null) _inThread.Join(600); } catch { }
            try { if (_outThread != null) _outThread.Join(600); } catch { }
            try { if (_netThread != null) _netThread.Join(600); } catch { }
            try { if (_downThread != null) _downThread.Join(600); } catch { }
            _tcp = null; _tcpStream = null;
            _tcpDown = null; _downStream = null;
            while (_tcpQ.Count > 0) { byte[] junk; _tcpQ.TryDequeue(out junk); }
            for (int i = 0; i < _inHdrs.Count; i++)
            {
                try { waveInUnprepareHeader(_hIn, _inHdrs[i], (uint)_hdrSize); } catch { }
                if (_inHdrs[i] != IntPtr.Zero) Marshal.FreeHGlobal(_inHdrs[i]);
            }
            for (int i = 0; i < _inBufs.Count; i++)
                if (_inBufs[i] != IntPtr.Zero) Marshal.FreeHGlobal(_inBufs[i]);
            _inHdrs.Clear(); _inBufs.Clear();

            try { if (_hOut != IntPtr.Zero) waveOutReset(_hOut); } catch { }
            try { if (_hIn != IntPtr.Zero) waveInClose(_hIn); } catch { }
            try { if (_hOut != IntPtr.Zero) waveOutClose(_hOut); } catch { }
            _hIn = IntPtr.Zero; _hOut = IntPtr.Zero;
            try { if (_evt != null) _evt.Close(); } catch { }
            _evt = null;
            while (_q.Count > 0) { byte[] junk; _q.TryDequeue(out junk); }
        }

        public void Dispose() { Stop(); }
    }

    // ===================== serial / AT =====================
    public class PortDesc
    {
        public string Port = "";
        public string Name = "";
        public string PnpId = "";
        public string Kind = "";
        public string Interface = "";
    }

    public class AtLink
    {
        private readonly LogHub _log;
        private SerialPort _port;
        private bool _inSend;
        private string _lastClip = "";

        public event Action<string> RingDetected;
        public event Action<string> ClipDetected;
        public event Action CallEnded;

        public AtLink(LogHub log) { _log = log; }

        public bool IsOpen { get { return _port != null && _port.IsOpen; } }
        public bool Busy { get { return _inSend; } }
        public string PortName { get { return _port != null ? _port.PortName : ""; } }

        public bool Open(string name)
        {
            Close();
            try
            {
                var p = new SerialPort(name, 115200, Parity.None, 8, StopBits.One);
                p.ReadTimeout = 100;
                p.WriteTimeout = 800;
                p.Handshake = Handshake.None;
                p.DtrEnable = true;
                p.RtsEnable = true;
                p.Encoding = Encoding.ASCII;
                p.Open();
                _port = p;
                try { _port.DiscardInBuffer(); } catch { }
                _log.Add(LogSource.Device, "已打开串口 " + name + "，执行唤醒序列 ATI → AT → ATE0");
                Send("ATI", 2000, true);
                string r = Send("AT", 1500, true);
                if (r.IndexOf("OK", StringComparison.Ordinal) < 0)
                {
                    Thread.Sleep(200);
                    r = Send("AT", 1500, true);
                }
                if (r.IndexOf("OK", StringComparison.Ordinal) < 0)
                {
                    _log.Add(LogSource.Device, "串口已打开但模块无响应（未就绪或被其它程序占用）");
                    Close();
                    return false;
                }
                Send("ATE0", 800, true);
                _log.Add(LogSource.Device, "已连接 " + name);
                return true;
            }
            catch (Exception ex)
            {
                _log.Add(LogSource.Device, "打开串口失败: " + ex.Message);
                Close();
                return false;
            }
        }

        public void Close()
        {
            try
            {
                if (_port != null)
                {
                    if (_port.IsOpen) _port.Close();
                    _port.Dispose();
                }
            }
            catch { }
            _port = null;
        }

        public string Send(string cmd, int timeoutMs)
        {
            return Send(cmd, timeoutMs, true);
        }

        public string Send(string cmd, int timeoutMs, bool log)
        {
            if (!IsOpen) { return ""; }
            if (_inSend) return "";
            _inSend = true;
            string resp = "";
            try
            {
                if (log) _log.Add(LogSource.At, "> " + cmd);
                _port.Write(cmd + "\r");
                var sb = new StringBuilder();
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < timeoutMs)
                {
                    string chunk = "";
                    try { chunk = _port.ReadExisting(); } catch { break; }
                    if (chunk.Length > 0)
                    {
                        sb.Append(chunk);
                        if (IsComplete(sb.ToString())) break;
                    }
                    Thread.Sleep(20);
                }
                Thread.Sleep(25);
                try { sb.Append(_port.ReadExisting()); } catch { }
                resp = sb.ToString();
            }
            catch (Exception ex)
            {
                _log.Add(LogSource.At, "串口错误: " + ex.Message);
            }
            finally { _inSend = false; }
            HandleText(resp, log);
            return resp;
        }

        /// <summary>Send a command that waits for a '>' prompt (AT+CMGS), then send the payload + Ctrl-Z.</summary>
        public string SendPrompt(string cmd, string payload, int timeoutMs, bool log)
        {
            if (!IsOpen || _inSend) return "";
            _inSend = true;
            string resp = "";
            try
            {
                if (log) _log.Add(LogSource.At, "> " + cmd);
                _port.Write(cmd + "\r");
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < 6000)
                {
                    string chunk = "";
                    try { chunk = _port.ReadExisting(); } catch { break; }
                    if (chunk.Length > 0)
                    {
                        resp += chunk;
                        if (resp.IndexOf(">") >= 0 || resp.IndexOf("ERROR", StringComparison.Ordinal) >= 0 ||
                            resp.IndexOf("COMMAND NOT SUPPORT", StringComparison.Ordinal) >= 0) break;
                    }
                    Thread.Sleep(20);
                }
                if (resp.IndexOf(">") >= 0)
                {
                    if (log) _log.Add(LogSource.At, "> [PDU " + payload.Length + " hex]");
                    _port.Write(payload + "\u001A");
                    var sb = new StringBuilder();
                    var sw2 = Stopwatch.StartNew();
                    while (sw2.ElapsedMilliseconds < timeoutMs)
                    {
                        string chunk = "";
                        try { chunk = _port.ReadExisting(); } catch { break; }
                        if (chunk.Length > 0)
                        {
                            sb.Append(chunk);
                            if (IsComplete(sb.ToString())) break;
                        }
                        Thread.Sleep(20);
                    }
                    Thread.Sleep(30);
                    try { sb.Append(_port.ReadExisting()); } catch { }
                    resp += sb.ToString();
                }
            }
            catch (Exception ex)
            {
                _log.Add(LogSource.At, "串口错误: " + ex.Message);
            }
            finally { _inSend = false; }
            HandleText(resp, log);
            return resp;
        }

        private static bool IsComplete(string s)
        {
            return s.Contains("\r\nOK\r\n") || s.Contains("\r\nERROR\r\n") ||
                   s.Contains("NO CARRIER") || s.Contains("COMMAND NOT SUPPORT") ||
                   s.Contains("+CME ERROR") || s.Contains("+CMS ERROR") ||
                   s.Contains("NO DIALTONE") || s.Contains("BUSY") || s.Contains("NO ANSWER");
        }

        private void HandleText(string text, bool log)
        {
            if (string.IsNullOrEmpty(text)) return;
            foreach (string raw in text.Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (log) _log.Add(LogSource.At, "  " + line);
                if (line == "RING")
                {
                    var h = RingDetected;
                    if (h != null) h(_lastClip);
                }
                else if (line.StartsWith("+CLIP:"))
                {
                    var m = Regex.Match(line, "\"([^\"]*)\"");
                    if (m.Success) _lastClip = m.Groups[1].Value;
                    var c = ClipDetected;
                    if (c != null) c(_lastClip);
                }
                else if (line == "NO CARRIER" || line == "BUSY" || line == "NO ANSWER")
                {
                    var e = CallEnded;
                    if (e != null) e();
                    _lastClip = "";
                }
            }
        }

        public void PollIdle()
        {
            if (_inSend || !IsOpen) return;
            try
            {
                string s = _port.ReadExisting();
                if (s.Length > 0) HandleText(s, true);
            }
            catch (Exception ex)
            {
                _log.Add(LogSource.At, "串口错误: " + ex.Message);
                Close();
            }
        }

        public static string FindAtPort()
        {
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE '%VID_2CA3&PID_4009&MI_02%'"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        string name = Convert.ToString(mo["Name"]);
                        var m = Regex.Match(name ?? "", @"\(COM(\d+)\)");
                        if (m.Success) return "COM" + m.Groups[1].Value;
                    }
                }
                using (var s2 = new ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE '%VID_2CA3&PID_4009%'"))
                {
                    foreach (ManagementObject mo in s2.Get())
                    {
                        string name = Convert.ToString(mo["Name"]);
                        if (name == null || name.IndexOf("AT Port", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        var m = Regex.Match(name, @"\(COM(\d+)\)");
                        if (m.Success) return "COM" + m.Groups[1].Value;
                    }
                }
            }
            catch { }
            return null;
        }

        public static List<PortDesc> ListPorts()
        {
            var list = new List<PortDesc>();
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_PnPEntity WHERE Name LIKE '%(COM%'"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        string name = Convert.ToString(mo["Name"]);
                        string pnp = Convert.ToString(mo["PNPDeviceID"]);
                        var m = Regex.Match(name ?? "", @"\(COM(\d+)\)");
                        if (!m.Success) continue;
                        var pd = new PortDesc { Port = "COM" + m.Groups[1].Value, Name = name ?? "", PnpId = pnp ?? "", Kind = "其它" };
                        var mi = Regex.Match(pd.PnpId, @"&MI_(\d+)", RegexOptions.IgnoreCase);
                        if (mi.Success)
                        {
                            int n = 0;
                            int.TryParse(mi.Groups[1].Value, out n);
                            pd.Interface = "MI_0" + n;
                            if (pd.PnpId.IndexOf("VID_2CA3&PID_4009", StringComparison.OrdinalIgnoreCase) >= 0)
                            {
                                if (n == 0) pd.Kind = "DIAG";
                                else if (n == 2) pd.Kind = "AT";
                                else if (n == 6) pd.Kind = "ADB";
                                else if (n == 7) pd.Kind = "UAC2";
                                else pd.Kind = "模块其它";
                            }
                        }
                        list.Add(pd);
                    }
                }
            }
            catch { }
            foreach (string p in SerialPort.GetPortNames())
            {
                bool found = false;
                foreach (var pd in list) { if (pd.Port == p) { found = true; break; } }
                if (!found) list.Add(new PortDesc { Port = p, Name = p, PnpId = "", Kind = "其它", Interface = "" });
            }
            list.Sort(delegate(PortDesc a, PortDesc b) { return string.Compare(a.Port, b.Port, StringComparison.OrdinalIgnoreCase); });
            return list;
        }

        public static List<string> ListModuleInterfaces()
        {
            var list = new List<string>();
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT Name, PNPDeviceID FROM Win32_PnPEntity WHERE PNPDeviceID LIKE '%VID_2CA3%'"))
                {
                    foreach (ManagementObject mo in s.Get())
                    {
                        string name = Convert.ToString(mo["Name"]);
                        string pnp = Convert.ToString(mo["PNPDeviceID"]);
                        string mi = "";
                        var m = Regex.Match(pnp ?? "", @"&MI_(\d+)", RegexOptions.IgnoreCase);
                        if (m.Success) mi = "MI_0" + m.Groups[1].Value;
                        list.Add("  " + mi + "  |  " + (name ?? "") + "  |  " + (pnp ?? ""));
                    }
                }
            }
            catch { }
            return list;
        }
    }

    // ===================== device info =====================
    public class DeviceSnapshot
    {
        public string Port = "—";
        public string Manufacturer = "", Model = "", Revision = "", Imei = "", Iccid = "";
        public string Sim = "—", Operator = "";
        public string SimSlot = "—";
        public static string SimSlotName(string s)
        {
            if (s == "0") return "物理 SIM";
            if (s == "1") return "内置 SIM";
            return s;
        }
        public string SignalShort = "—";
        public int Rssi = -1;
        public string Reg = "—", RegShort = "—";
        public string UsbMode = "—", Adb = "—";
        public string Gtr = "—", Ip = "";
        public string Pdp = "—";
        public string CidIp = "";

        public string RenderStatus()
        {
            string slotTag = SimSlot == "0" ? "(槽0·物理)" : SimSlot == "1" ? "(槽1·内置)" : "";
            string s = "SIM:" + Sim + slotTag + " | 信号:" + SignalShort + " | 注册:" + RegShort + " | 数据:" + Gtr +
                       (Ip.Length > 0 ? " IP=" + Ip : "") + " | USB:" + UsbMode + " | ADB:" + Adb;
            if (Operator.Length > 0) s += " | " + Operator;
            return s;
        }

        public string RenderModelLine()
        {
            return "型号: " + (Model.Length > 0 ? Model : "—") + (Revision.Length > 0 ? "  |  " + Revision : "");
        }

        public string RenderDeviceText()
        {
            var sb = new StringBuilder();
            sb.AppendLine("串口: " + Port);
            sb.AppendLine("厂商: " + (Manufacturer.Length > 0 ? Manufacturer : "—"));
            sb.AppendLine("型号: " + (Model.Length > 0 ? Model : "—"));
            sb.AppendLine("版本: " + (Revision.Length > 0 ? Revision : "—"));
            sb.AppendLine("IMEI: " + (Imei.Length > 0 ? Imei : "—"));
            sb.AppendLine("ICCID: " + (Iccid.Length > 0 ? Iccid : "—"));
            sb.AppendLine("SIM: " + Sim);
            sb.AppendLine("SIM 卡槽: " + (SimSlot == "—" ? "—" : (SimSlot + "（" + SimSlotName(SimSlot) + "）")));
            sb.AppendLine("信号: " + (Rssi >= 0 ? ("CSQ " + Rssi + " → " + SignalShort) : SignalShort));
            sb.AppendLine("注册: " + Reg);
            sb.AppendLine("运营商: " + (Operator.Length > 0 ? Operator : "—"));
            sb.AppendLine("USB 模式: " + UsbMode + (UsbMode == "31" ? "（ECM）" : UsbMode == "30" ? "（大疆私有）" : ""));
            sb.AppendLine("ADB: " + Adb);
            sb.AppendLine("数据: " + Gtr + (Ip.Length > 0 ? "  IP=" + Ip : ""));
            sb.AppendLine("PDP: " + Pdp);
            sb.AppendLine("CID1 地址: " + (CidIp.Length > 0 ? CidIp : "—"));
            return sb.ToString();
        }
    }

    public static class DeviceOps
    {
        public static string Val(string s, string pattern)
        {
            var m = Regex.Match(s ?? "", pattern);
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }

        public static string ParseCsq(string csq, out int rssiOut)
        {
            rssiOut = -1;
            var m = Regex.Match(csq ?? "", @"\+CSQ:\s*(\d+),(\d+)");
            if (!m.Success) return "—";
            int r = int.Parse(m.Groups[1].Value);
            rssiOut = r;
            if (r >= 0 && r <= 31) return (-113 + 2 * r) + " dBm";
            return "未知";
        }

        public static string ParseReg(string resp, out string shortOut)
        {
            shortOut = "—";
            var m = Regex.Match(resp ?? "", @"\+C(?:E|G)?REG:\s*\d+,(\d+)");
            if (!m.Success) return "—";
            int s;
            if (!int.TryParse(m.Groups[1].Value, out s)) return "—";
            string[] names = { "未注册", "已注册(本地)", "搜索中", "注册被拒绝", "未知", "已注册(漫游)" };
            if (s < 0 || s >= names.Length) return "—";
            shortOut = names[s];
            return names[s];
        }

        public static void ParseGtr(string resp, out string state, out string ip)
        {
            state = "—";
            ip = "";
            var m = Regex.Match(resp ?? "", @"\+GTRNDIS:\s*(\d+)");
            if (!m.Success) return;
            state = m.Groups[1].Value;
            if (state != "0")
            {
                var mi = Regex.Match(resp, @"""([0-9.]+)""");
                if (mi.Success) ip = mi.Groups[1].Value;
            }
        }

        public static DeviceSnapshot ReadAll(AtLink at)
        {
            var s = new DeviceSnapshot();
            s.Port = at.PortName;
            string ati = at.Send("ATI", 1200, false);
            s.Manufacturer = Val(ati, @"Manufacturer:\s*([^\r\n]+)");
            s.Model = Val(ati, @"Model:\s*([^\r\n]+)");
            s.Revision = Val(ati, @"Revision:\s*([^\r\n]+)");
            s.Imei = Val(ati, @"IMEI:\s*(\d+)");
            if (s.Revision.Length == 0)
            {
                string gm = at.Send("AT+CGMR", 1200, false);
                s.Revision = Val(gm, @"([0-9][0-9A-Za-z._-]+)");
            }
            if (s.Imei.Length == 0) s.Imei = Val(at.Send("AT+CGSN", 1200, false), @"(\d{14,16})");
            s.Iccid = Val(at.Send("AT+CCID", 1200, false), @"\+CCID:\s*([0-9A-Fa-f]+)");
            s.Sim = Val(at.Send("AT+CPIN?", 1200, false), @"\+CPIN:\s*([^\r\n]+)");
            s.SimSlot = Val(at.Send("AT+GTSWITCHSIM?", 1200, false), @"\+GTSWITCHSIM:\s*(\d+)");
            s.Operator = Val(at.Send("AT+COPS?", 1500, false), @"\+COPS:\s*\d+,\d+,""([^""]*)""");
            int rssi;
            s.SignalShort = ParseCsq(at.Send("AT+CSQ", 1200, false), out rssi);
            s.Rssi = rssi;
            string regShort;
            s.Reg = ParseReg(at.Send("AT+CEREG?", 1200, false), out regShort);
            s.RegShort = regShort;
            s.UsbMode = Val(at.Send("AT+GTUSBMODE?", 1200, false), @"\+GTUSBMODE:\s*(\d+)");
            s.Adb = Val(at.Send("AT+ADBEN?", 1200, false), @"\+ADBEN:\s*(\d+)");
            string st, ip;
            ParseGtr(at.Send("AT+GTRNDIS?", 1200, false), out st, out ip);
            if (st == "—") s.Gtr = "—"; else s.Gtr = "GTRNDIS=" + st;
            s.Ip = ip;
            string act = at.Send("AT+CGACT?", 1200, false);
            var cids = new List<string>();
            foreach (Match m in Regex.Matches(act, @"\+CGACT:\s*(\d+),1")) cids.Add(m.Groups[1].Value);
            s.Pdp = cids.Count > 0 ? ("CID " + string.Join(",", cids.ToArray()) + " 已激活") : "无激活 PDP";
            s.CidIp = Val(at.Send("AT+CGPADDR", 1500, false), @"\+CGPADDR:\s*1,""([^""]+)""");
            if (s.UsbMode.Length == 0) s.UsbMode = "—";
            if (s.Adb.Length == 0) s.Adb = "—";
            if (s.SimSlot.Length == 0) s.SimSlot = "—";
            return s;
        }

        public static void UpdateStatus(AtLink at, DeviceSnapshot s)
        {
            int rssi;
            s.SignalShort = ParseCsq(at.Send("AT+CSQ", 1200, false), out rssi);
            s.Rssi = rssi;
            string regShort;
            string reg = ParseReg(at.Send("AT+CEREG?", 1200, false), out regShort);
            if (reg != "—") { s.Reg = reg; s.RegShort = regShort; }
            string st, ip;
            ParseGtr(at.Send("AT+GTRNDIS?", 1200, false), out st, out ip);
            if (st != "—") { s.Gtr = "GTRNDIS=" + st; s.Ip = ip; }
            string um = Val(at.Send("AT+GTUSBMODE?", 1200, false), @"\+GTUSBMODE:\s*(\d+)");
            if (um.Length > 0) s.UsbMode = um;
            string adb = Val(at.Send("AT+ADBEN?", 1200, false), @"\+ADBEN:\s*(\d+)");
            if (adb.Length > 0) s.Adb = adb;
            string slot = Val(at.Send("AT+GTSWITCHSIM?", 1200, false), @"\+GTSWITCHSIM:\s*(\d+)");
            if (slot.Length > 0) s.SimSlot = slot;
        }
    }

    // ===================== network diagnostics (AT+GTCCINFO?) =====================
    public static class DiagOps
    {
        private static int HexVal(string s, int def)
        {
            if (string.IsNullOrEmpty(s)) return def;
            int v;
            if (int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out v)) return v;
            return def;
        }

        private static string HexDisp(string s)
        {
            int v = HexVal(s, -1);
            return v >= 0 ? ("0x" + s + " (" + v + ")") : (s ?? "");
        }

        private static string OneLine(string s)
        {
            return (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private static string BandDisp(string code)
        {
            int b;
            if (!int.TryParse(code, out b)) return code;
            return (b >= 100 ? "B" + (b - 100) : "B" + b) + " (code " + code + ")";
        }

        private static string RsrpDisp(string idx)
        {
            int i;
            if (!int.TryParse(idx, out i)) return idx;
            if (i == 0) return "< -140 dBm or N/A (index 0)";
            if (i > 97) return "index " + idx;
            return (i - 140) + " dBm (index " + i + ")";
        }

        private static string RsrqDisp(string idx)
        {
            int i;
            if (!int.TryParse(idx, out i)) return idx;
            if (i == 255) return "N/A";
            double v = -19.5 + 0.5 * i;
            return v.ToString("0.0") + " dB (index " + i + ")";
        }

        private static string RssnrDisp(string v)
        {
            int i;
            if (!int.TryParse(v, out i)) return v;
            if (i == 255) return "N/A";
            return (i * 0.5).ToString("0.0") + " dB (code " + i + ")";
        }

        private static string BwDisp(string v)
        {
            int i;
            if (!int.TryParse(v, out i)) return v;
            if (i <= 0) return "—";
            return (i * 100) + " kHz (code " + i + ")";
        }

        private static string FormatServing(string row)
        {
            string[] f = row.Split(',');
            if (f.Length < 14) return "原始: " + row;
            var sb = new StringBuilder();
            sb.AppendLine("RAT: " + RatName(f[1]) + " (" + f[1] + ")");
            sb.AppendLine("MCC/MNC: " + f[2] + "/" + f[3]);
            sb.AppendLine("TAC: " + HexDisp(f[4]));
            sb.AppendLine("Cell ID: " + HexDisp(f[5]));
            sb.AppendLine("EARFCN: " + HexDisp(f[6]));
            sb.AppendLine("PCI: " + HexDisp(f[7]));
            sb.AppendLine("Band: " + BandDisp(f[8]));
            sb.AppendLine("Bandwidth: " + BwDisp(f[9]));
            sb.AppendLine("RSSNR/SINR: " + RssnrDisp(f[10]));
            sb.AppendLine("RXLEV: " + f[11]);
            sb.AppendLine("RSRP: " + RsrpDisp(f[12]));
            sb.AppendLine("RSRQ: " + RsrqDisp(f[13]));
            return sb.ToString().TrimEnd();
        }

        private static string FormatNeighbor(string row)
        {
            string[] f = row.Split(',');
            if (f.Length < 12) return "原始: " + row;
            var sb = new StringBuilder();
            sb.Append("EARFCN " + HexDisp(f[6]));
            sb.Append("  |  PCI " + HexDisp(f[7]));
            sb.Append("  |  BW " + BwDisp(f[8]));
            sb.Append("  |  RXLEV " + f[9]);
            sb.Append("  |  RSRP " + RsrpDisp(f[10]));
            sb.Append("  |  RSRQ " + RsrqDisp(f[11]));
            return sb.ToString();
        }

        private static string RatName(string r)
        {
            switch (r)
            {
                case "1": return "GSM";
                case "2": return "WCDMA";
                case "3": return "TDSCDMA";
                case "4": return "LTE";
                case "5": return "eMTC";
                case "6": return "NB-IoT";
                case "7": return "CDMA";
                case "8": return "EVDO";
                default: return "RAT " + r;
            }
        }

        public static string ReadNet(AtLink at)
        {
            string gtc = at.Send("AT+GTCCINFO?", 2500, false);
            string csq = at.Send("AT+CSQ", 1000, false);
            string cops = at.Send("AT+COPS?", 1200, false);
            string cereg = at.Send("AT+CEREG?", 1000, false);
            string creg = at.Send("AT+CREG?", 1000, false);
            string gtrat = at.Send("AT+GTRAT?", 1000, false);

            var serving = new List<string>();
            var neighbors = new List<string>();
            var other = new List<string>();
            string mode = "";
            foreach (string raw in gtc.Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                if (line.Length == 0) continue;
                if (line.StartsWith("+GTCCINFO")) continue;
                if (line.IndexOf("LTE service cell", StringComparison.OrdinalIgnoreCase) >= 0) { mode = "s"; continue; }
                if (line.IndexOf("LTE neighbor cell", StringComparison.OrdinalIgnoreCase) >= 0) { mode = "n"; continue; }
                if (line.IndexOf("service cell", StringComparison.OrdinalIgnoreCase) >= 0) { mode = "o"; continue; }
                if (line.IndexOf("neighbor cell", StringComparison.OrdinalIgnoreCase) >= 0) { mode = "o"; continue; }
                if (line == "OK" || line == "ERROR") continue;
                if (Regex.IsMatch(line, "^[0-9A-Fa-f]+,"))
                {
                    if (mode == "s") serving.Add(line);
                    else if (mode == "n") neighbors.Add(line);
                    else other.Add(line);
                }
            }

            var sb = new StringBuilder();
            if (serving.Count == 0 && neighbors.Count == 0 && other.Count == 0)
            {
                sb.AppendLine("未获取到小区信息（AT+GTCCINFO? 无有效返回）");
                sb.AppendLine("原始响应: " + OneLine(gtc));
            }
            else
            {
                if (serving.Count > 0)
                {
                    sb.AppendLine("=== LTE 服务小区 ===");
                    sb.AppendLine(FormatServing(serving[0]));
                    sb.AppendLine();
                }
                if (neighbors.Count > 0)
                {
                    sb.AppendLine("=== LTE 邻区 (" + neighbors.Count + ") ===");
                    int i = 1;
                    foreach (string n in neighbors) sb.AppendLine(i++ + ". " + FormatNeighbor(n));
                    sb.AppendLine();
                }
                if (other.Count > 0)
                {
                    sb.AppendLine("=== 其它 RAT 小区 ===");
                    foreach (string o in other) sb.AppendLine(o);
                    sb.AppendLine();
                }
            }
            sb.AppendLine("=== 信号 / 注册 / 运营商 ===");
            sb.AppendLine("CSQ  : " + OneLine(csq));
            int rssi;
            sb.AppendLine("RSSI : " + DeviceOps.ParseCsq(csq, out rssi));
            sb.AppendLine("COPS : " + OneLine(cops));
            sb.AppendLine("CEREG: " + OneLine(cereg));
            sb.AppendLine("CREG : " + OneLine(creg));
            sb.AppendLine("GTRAT: " + OneLine(gtrat));
            sb.AppendLine();
            sb.AppendLine("=== 原始 AT+GTCCINFO? ===");
            sb.AppendLine((gtc ?? "").Trim());
            return sb.ToString();
        }
    }

    // ===================== main form =====================
    // ===================== SMS codec =====================
    public class SmsMsg
    {
        public int Index;
        public string Stat = "";
        public string Sender = "";
        public string Date = "";
        public string Body = "";

        public bool Unread
        {
            get { return Stat.IndexOf("UNREAD", StringComparison.OrdinalIgnoreCase) >= 0; }
        }

        public string StatShort
        {
            get
            {
                if (Stat.IndexOf("UNREAD", StringComparison.OrdinalIgnoreCase) >= 0) return "未读";
                if (Stat.IndexOf("UNSENT", StringComparison.OrdinalIgnoreCase) >= 0) return "待发";
                if (Stat.IndexOf("SENT", StringComparison.OrdinalIgnoreCase) >= 0) return "已发";
                return "已读";
            }
        }
    }

    public static class SmsCodec
    {
        public static string ToUcs2Hex(string s)
        {
            byte[] b = Encoding.BigEndianUnicode.GetBytes(s ?? "");
            var sb = new StringBuilder(b.Length * 2);
            foreach (byte x in b) sb.Append(x.ToString("X2"));
            return sb.ToString();
        }

        private static string BcdDigits(string digits)
        {
            var sb = new StringBuilder();
            for (int i = 0; i < digits.Length; i += 2)
            {
                char a = digits[i];
                char b = (i + 1 < digits.Length) ? digits[i + 1] : 'F';
                sb.Append(b).Append(a);
            }
            return sb.ToString().ToUpperInvariant();
        }

        public static string BuildPdu(string number, string text, out string error)
        {
            error = "";
            string raw = (number ?? "").Trim();
            if (raw.Length == 0) { error = "号码为空"; return null; }
            bool intl = raw.StartsWith("+");
            var digits = new StringBuilder();
            foreach (char ch in raw) if (ch >= '0' && ch <= '9') digits.Append(ch);
            if (digits.Length == 0) { error = "号码格式错误（只能包含数字和开头的 +）"; return null; }
            if (digits.Length > 20) { error = "号码超过 20 位"; return null; }
            text = text ?? "";
            int ucsBytes = Encoding.BigEndianUnicode.GetByteCount(text);
            if (ucsBytes > 140) { error = "短信内容超过 70 字（暂不支持长短信）"; return null; }
            string ud = ToUcs2Hex(text);
            string da = BcdDigits(digits.ToString());
            string toa = intl ? "91" : "81";
            string tpdu = "01" + "00" + digits.Length.ToString("X2") + toa + da + "00" + "08"
                          + ucsBytes.ToString("X2") + ud;
            return "00" + tpdu;
        }

        public static string PduLength(string pdu)
        {
            return ((pdu.Length / 2) - 1).ToString();
        }

        public static List<SmsMsg> ParseCmgl(string resp)
        {
            var list = new List<SmsMsg>();
            if (string.IsNullOrEmpty(resp)) return list;
            string[] lines = resp.Replace("\r", "").Split('\n');
            SmsMsg cur = null;
            var body = new StringBuilder();
            Action flush = delegate
            {
                if (cur != null)
                {
                    cur.Body = DecodeBody(body.ToString().Trim());
                    list.Add(cur);
                    cur = null;
                    body.Length = 0;
                }
            };
            foreach (string raw in lines)
            {
                string line = raw.TrimEnd();
                if (line.StartsWith("+CMGL:"))
                {
                    flush();
                    Match m = Regex.Match(line, "^\\+CMGL:\\s*(\\d+),\"([^\"]*)\",\"([^\"]*)\",[^,]*,\"(.*)\"\\s*$");
                    if (m.Success)
                    {
                        cur = new SmsMsg();
                        cur.Index = int.Parse(m.Groups[1].Value);
                        cur.Stat = m.Groups[2].Value;
                        cur.Sender = m.Groups[3].Value;
                        cur.Date = m.Groups[4].Value;
                    }
                }
                else if (cur != null)
                {
                    string t = line.Trim();
                    if (t.Length == 0 || t == "OK" || t.StartsWith("ERROR") || t.StartsWith("+CMS")) continue;
                    body.AppendLine(line.Trim());
                }
            }
            flush();
            return list;
        }

        public static string DecodeBody(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string t = raw.Trim();
            if (t.Length >= 4 && t.Length % 4 == 0 && Regex.IsMatch(t, "^[0-9A-Fa-f]+$"))
            {
                try
                {
                    byte[] bytes = new byte[t.Length / 2];
                    for (int i = 0; i < bytes.Length; i++) bytes[i] = Convert.ToByte(t.Substring(i * 2, 2), 16);
                    string s = Encoding.BigEndianUnicode.GetString(bytes);
                    if (LooksText(s)) return s;
                }
                catch { }
            }
            return raw;
        }

        private static bool LooksText(string s)
        {
            if (s.Length == 0) return false;
            foreach (char c in s)
            {
                if (c == '\r' || c == '\n' || c == '\t') continue;
                if (c >= 0x20 && c <= 0x7E) continue;
                if (c >= 0xA0 && c <= 0xFF) continue;
                if (c >= 0x2000 && c <= 0x206F) continue;
                if (c >= 0x3000 && c <= 0x303F) continue;
                if (c >= 0x4E00 && c <= 0x9FFF) continue;
                if (c >= 0xD800 && c <= 0xDFFF) continue;
                if (c >= 0xFF00 && c <= 0xFFEF) continue;
                if (c == 0xFFFD) continue;
                return false;
            }
            return true;
        }

        public static string ParseCnum(string resp)
        {
            if (string.IsNullOrEmpty(resp)) return "";
            Match m = Regex.Match(resp, "\\+CNUM:\\s*\"[^\"]*\",\"([^\"]*)\"");
            return m.Success ? m.Groups[1].Value.Trim() : "";
        }

        public static string ParseCpms(string resp)
        {
            if (string.IsNullOrEmpty(resp)) return "";
            Match m = Regex.Match(resp, "\\+CPMS:\\s*\"([^\"]*)\",(\\d+),(\\d+)");
            if (!m.Success) return "";
            return m.Groups[1].Value + " " + m.Groups[2].Value + "/" + m.Groups[3].Value;
        }
    }

    public class MainForm : Form
    {
        private readonly LogHub _log = new LogHub();
        private readonly AtLink _at;
        private readonly PersistData _data;
        private readonly DeviceSnapshot _snap = new DeviceSnapshot();

        private ComboBox _cmbPort;
        private Button _btnConnect;
        private Label _lblConn, _lblStatus, _lblModel;
        private CheckBox _chkAutoStatus;
        private ListBox _nav;
        private Panel _content;
        private Panel[] _pages;
        private TextBox _logBox;
        private ComboBox _cmbLogFilter;
        private CheckBox _chkAutoScroll, _chkRedact;

        private System.Windows.Forms.Timer _tIdle, _tCall, _tStatus, _tProbe, _tReconnect;
        private bool _ringShown;
        private string _clip = "";
        private int _reconnectTries;
        private bool _loadingUi;

        // device page
        private TextBox _txtDevice;
        // connection page
        private TextBox _txtApn, _txtNics;
        private NumericUpDown _numCid;
        private Label _lblNetState, _lblAdapter;
        // voice page
        private TextBox _txtNumber;
        private CheckBox _chkAutoCall, _chkNotify;
        private Label _lblCall;
        // voice audio bridge (UAC2 <-> PC)
        private ComboBox _cmbAudioModIn, _cmbAudioPcOut, _cmbAudioPcIn, _cmbAudioModOut;
        private CheckBox _chkAudioAuto, _chkAudioMute, _chkAutoReboot;
        private bool _autoRebootArm, _autoRebootPending;
        private Label _lblAudioHint;
        private System.Windows.Forms.Timer _tVoiceAuto;
        private VoiceAudioPath _voicePathA, _voicePathB;
        private bool _voiceCallActive;
        // net diag page
        private TextBox _txtNet;
        // AT page
        private TextBox _txtCmd, _txtShell, _txtCap;
        private NumericUpDown _numTimeout;
        private ComboBox _cmbFav, _cmbHist;
        // SIM page
        private TextBox _txtSim;
        private Label _lblSimSlot;
        private System.Windows.Forms.Timer _tSimPoll;
        private int _simPollTries;
        private int _simPollTarget;
        // serial page
        private TextBox _txtSerial;
        // SMS page
        private ListView _lstSms;
        private TextBox _txtSmsView, _txtSmsTo, _txtSmsBody;
        private Label _lblSmsInfo, _lblSmsCount;
        private CheckBox _chkSmsAuto;
        private System.Windows.Forms.Timer _tSms;
        private List<SmsMsg> _smsList = new List<SmsMsg>();
        // probe
        private List<string> _probeList;
        private int _probeIdx;
        private readonly Dictionary<string, string> _cap = new Dictionary<string, string>();

        private static readonly string[] ProbeCommands = new string[]
        {
            "ATI", "AT+CGMR", "AT+CGSN", "AT+CCID", "AT+CPIN?", "AT+CSQ", "AT+CREG?", "AT+CGREG?",
            "AT+CEREG?", "AT+COPS?", "AT+GTRAT?", "AT+GTCCINFO?", "AT+GTCAINFO?", "AT+CGDCONT?",
            "AT+CGACT?", "AT+CGPADDR", "AT+GTRNDIS?", "AT+CNMI?", "AT+CLIP?", "AT+COLP?",
            "AT+CMGF?", "AT+CPMS?", "AT+QENG=\"servingcell\"", "AT+QCSQ", "AT+QCAINFO", "AT+CIREG?",
            "AT+QIMS?", "AT+GTUSBMODE?", "AT+ADBEN?", "AT+CLCC",
            "AT+GTSWITCHSIM?", "AT+GTDUALSIM?", "AT$QCSIMSTAT?", "AT$QCSIMAPP?"
        };

        public MainForm()
        {
            _at = new AtLink(_log);
            _data = Store.Load();
            Text = "VoGT+ Toolbox";
            ClientSize = new Size(1100, 670);
            MinimumSize = new Size(1000, 620);
            StartPosition = FormStartPosition.CenterScreen;
            Font = new Font("Microsoft YaHei UI", 9F);
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { try { Icon = SystemIcons.Application; } catch { } }

            _log.Added += OnLogAdded;
            _at.RingDetected += OnRingDetected;
            _at.ClipDetected += OnClipDetected;
            _at.CallEnded += OnCallEnded;

            BuildUi();

            Load += delegate
            {
                _chkAutoStatus.Checked = _data.Settings.AutoStatus;
                _chkNotify.Checked = _data.Settings.Notify;
                _chkAutoReboot.Checked = _data.Settings.AutoRebootAfterCall;
                _txtApn.Text = _data.Settings.Apn;
                _numCid.Value = Math.Max(1, Math.Min(10, _data.Settings.Cid));
                _txtNumber.Text = _data.Settings.Number;
                RefreshPorts();
                RefreshFavCombo();
                RefreshHistoryCombo();
                RefreshNics();
                RefreshSerialList();
                RefreshAudioDevices();
                if (_tVoiceAuto != null) _tVoiceAuto.Start();
                if (_data.Settings.LastPort.Length > 0 && _cmbPort.Items.Contains(_data.Settings.LastPort)) _cmbPort.Text = _data.Settings.LastPort;
                _nav.SelectedIndex = 0;
            };
            FormClosing += delegate
            {
                try { if (_tVoiceAuto != null) _tVoiceAuto.Stop(); } catch { }
                try { StopVoiceAudio(); } catch { }
                try { SaveSettings(); } catch { }
                try { _at.Close(); } catch { }
            };
        }

        private void SaveSettings()
        {
            _data.Settings.LastPort = _cmbPort.Text;
            _data.Settings.Apn = (_txtApn.Text ?? "").Trim();
            _data.Settings.Cid = (int)_numCid.Value;
            _data.Settings.Number = (_txtNumber.Text ?? "").Trim();
            _data.Settings.AutoStatus = _chkAutoStatus.Checked;
            _data.Settings.Notify = _chkNotify.Checked;
            _data.Settings.AutoRebootAfterCall = _chkAutoReboot != null && _chkAutoReboot.Checked;
            Store.Save(_data);
        }

        // ============================================================
        private void BuildUi()
        {
            var top = new Panel { Location = new Point(0, 0), Size = new Size(ClientSize.Width, 70), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            Controls.Add(top);

            top.Controls.Add(new Label { Text = "AT 串口:", AutoSize = true, Location = new Point(10, 12) });
            _cmbPort = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(70, 9), Size = new Size(120, 24) };
            top.Controls.Add(_cmbPort);
            var bRefreshPort = new Button { Text = "刷新", Location = new Point(196, 8), Size = new Size(56, 26) };
            top.Controls.Add(bRefreshPort);
            _btnConnect = new Button { Text = "连接", Location = new Point(256, 8), Size = new Size(76, 26) };
            top.Controls.Add(_btnConnect);
            _lblConn = new Label { Text = "未连接", ForeColor = Color.Firebrick, AutoSize = true, Location = new Point(342, 13) };
            top.Controls.Add(_lblConn);
            _lblModel = new Label { Text = "型号: —", AutoSize = true, Location = new Point(470, 13), Font = new Font("Microsoft YaHei UI", 9F, FontStyle.Bold) };
            top.Controls.Add(_lblModel);
            var logo = new PictureBox { Location = new Point(1060, 6), Size = new Size(30, 30), SizeMode = PictureBoxSizeMode.Zoom, Anchor = AnchorStyles.Top | AnchorStyles.Right };
            try
            {
                using (var rs = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("VoGTPlus.logo.png"))
                {
                    if (rs != null) logo.Image = Image.FromStream(rs);
                }
            }
            catch { }
            top.Controls.Add(logo);

            _lblStatus = new Label { Text = "未连接", AutoSize = true, Location = new Point(10, 40), ForeColor = Color.DimGray };
            top.Controls.Add(_lblStatus);
            _chkAutoStatus = new CheckBox { Text = "自动刷新(20s)", AutoSize = true, Location = new Point(860, 38), Checked = true };
            top.Controls.Add(_chkAutoStatus);
            var bStatus = new Button { Text = "刷新状态", Location = new Point(980, 35), Size = new Size(90, 26) };
            top.Controls.Add(bStatus);

            _nav = new ListBox { Location = new Point(0, 70), Size = new Size(150, ClientSize.Height - 70 - 150), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left, BorderStyle = BorderStyle.FixedSingle, Font = new Font("Microsoft YaHei UI", 10F), ItemHeight = 34 };
            _nav.Items.AddRange(new object[] { "设备", "SIM", "连接", "语音", "短信", "网络诊断", "AT 指令", "串口", "关于" });
            Controls.Add(_nav);

            _content = new Panel { Location = new Point(150, 70), Size = new Size(ClientSize.Width - 150, ClientSize.Height - 70 - 150), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right, BackColor = SystemColors.Control, Padding = new Padding(0), AutoScroll = false };
            Controls.Add(_content);

            _pages = new Panel[]
            {
                BuildDevicePage(), BuildSimPage(), BuildConnPage(), BuildVoicePage(), BuildSmsPage(), BuildNetDiagPage(), BuildAtPage(), BuildSerialPage(), BuildAboutPage()
            };
            foreach (var p in _pages) { p.Dock = DockStyle.Fill; p.Visible = false; _content.Controls.Add(p); }
            _pages[0].Visible = true;

            // bottom log
            var bottom = new Panel { Location = new Point(0, ClientSize.Height - 150), Size = new Size(ClientSize.Width, 150), Anchor = AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            Controls.Add(bottom);
            _cmbLogFilter = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(8, 3), Size = new Size(110, 24) };
            _cmbLogFilter.Items.AddRange(new object[] { "全部", "AT", "设备", "网络", "语音", "系统" });
            _cmbLogFilter.SelectedIndex = 0;
            bottom.Controls.Add(_cmbLogFilter);
            _chkAutoScroll = new CheckBox { Text = "自动滚动", AutoSize = true, Location = new Point(126, 5), Checked = true };
            bottom.Controls.Add(_chkAutoScroll);
            _chkRedact = new CheckBox { Text = "导出时脱敏", AutoSize = true, Location = new Point(232, 5), Checked = true };
            bottom.Controls.Add(_chkRedact);
            var bClear = new Button { Text = "清空", Location = new Point(356, 2), Size = new Size(56, 24) };
            bottom.Controls.Add(bClear);
            var bExport = new Button { Text = "导出", Location = new Point(418, 2), Size = new Size(56, 24) };
            bottom.Controls.Add(bExport);
            var bDir = new Button { Text = "数据目录", Location = new Point(480, 2), Size = new Size(72, 24) };
            bottom.Controls.Add(bDir);
            _logBox = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Location = new Point(0, 28), Size = new Size(ClientSize.Width, 122),
                Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right,
                Font = new Font("Consolas", 9F), BackColor = Color.FromArgb(24, 24, 24), ForeColor = Color.FromArgb(225, 225, 225)
            };
            bottom.Controls.Add(_logBox);

            bRefreshPort.Click += delegate { RefreshPorts(); _log.Add(LogSource.System, "已刷新串口列表"); };
            _btnConnect.Click += delegate
            {
                if (_at.IsOpen) { _at.Close(); SetDisconnectedUi(); _log.Add(LogSource.Device, "已断开"); }
                else { TryOpenSelected(); }
            };
            bStatus.Click += delegate { if (_at.IsOpen && !_at.Busy) { DeviceOps.UpdateStatus(_at, _snap); RenderSnapshot(); } };
            _nav.SelectedIndexChanged += delegate
            {
                int i = _nav.SelectedIndex;
                if (i < 0 || _pages == null) return;
                for (int k = 0; k < _pages.Length; k++) _pages[k].Visible = (k == i);
                if (i == 1 && _at.IsOpen && !_at.Busy) RefreshSimInfo();
                if (i == 4 && _at.IsOpen && !_at.Busy) RefreshSms();
            };
            _cmbLogFilter.SelectedIndexChanged += delegate { RebuildLogView(); };
            bClear.Click += delegate { _logBox.Clear(); };
            bDir.Click += delegate { try { Directory.CreateDirectory(Store.Dir); Process.Start(Store.Dir); } catch (Exception ex) { _log.Add(LogSource.System, "打开数据目录失败: " + ex.Message); } };
            bExport.Click += delegate
            {
                using (var dlg = new SaveFileDialog { Filter = "日志 (*.txt)|*.txt|所有文件 (*.*)|*.*", FileName = "VoGT_Toolbox_" + DateTime.Now.ToString("yyyyMMdd_HHmmss") + ".txt" })
                {
                    if (dlg.ShowDialog(this) != DialogResult.OK) return;
                    try
                    {
                        var sb = new StringBuilder();
                        foreach (var e in _log.Snapshot())
                        {
                            string line = "[" + e.Time.ToString("yyyy-MM-dd HH:mm:ss") + "][" + SrcShort(e.Source) + "] " + e.Text;
                            sb.AppendLine(_chkRedact.Checked ? Redact(line) : line);
                        }
                        File.WriteAllText(dlg.FileName, sb.ToString(), Encoding.UTF8);
                        _log.Add(LogSource.System, "日志已导出: " + dlg.FileName);
                    }
                    catch (Exception ex) { _log.Add(LogSource.System, "导出失败: " + ex.Message); }
                }
            };

            _tIdle = new System.Windows.Forms.Timer { Interval = 250 };
            _tIdle.Tick += delegate { if (!_at.Busy) _at.PollIdle(); };
            _tIdle.Start();

            _tCall = new System.Windows.Forms.Timer { Interval = 2000 };
            _tCall.Tick += delegate
            {
                if (_chkAutoCall != null && _chkAutoCall.Checked && _at.IsOpen && !_at.Busy) UpdateCallState();
            };
            _tCall.Start();

            _tStatus = new System.Windows.Forms.Timer { Interval = 20000 };
            _tStatus.Tick += delegate
            {
                if (_chkAutoStatus != null && _chkAutoStatus.Checked && _at.IsOpen && !_at.Busy)
                {
                    DeviceOps.UpdateStatus(_at, _snap);
                    RenderSnapshot();
                }
            };
            _tStatus.Start();

            _tSms = new System.Windows.Forms.Timer { Interval = 10000 };
            _tSms.Tick += delegate
            {
                if (_nav != null && _nav.SelectedIndex == 4 && _chkSmsAuto != null && _chkSmsAuto.Checked &&
                    _at.IsOpen && !_at.Busy)
                {
                    RefreshSms();
                }
            };
            _tSms.Start();
        }

        // ============================================================
        private Panel BuildDevicePage()
        {
            var p = new Panel();
            var g = new GroupBox { Text = "设备信息", Location = new Point(10, 10), Size = new Size(930, 260), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            _txtDevice = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Location = new Point(8, 22), Size = new Size(914, 230), Font = new Font("Consolas", 9F), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            g.Controls.Add(_txtDevice);
            p.Controls.Add(g);

            var g2 = new GroupBox { Text = "操作", Location = new Point(10, 278), Size = new Size(930, 164), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            p.Controls.Add(g2);

            var bRefresh = new Button { Text = "刷新信息", Location = new Point(14, 24), Size = new Size(110, 28) };
            var bAdbOn = new Button { Text = "打开 ADB", Location = new Point(132, 24), Size = new Size(110, 28) };
            var bAdbOff = new Button { Text = "关闭 ADB", Location = new Point(250, 24), Size = new Size(110, 28) };
            var bUsb31 = new Button { Text = "USB ECM 模式 (31)", Location = new Point(368, 24), Size = new Size(140, 28) };
            var bUsb30 = new Button { Text = "USB 私有模式 (30)", Location = new Point(516, 24), Size = new Size(140, 28) };
            var bReboot = new Button { Text = "重启模块 (CFUN=1,1)", Location = new Point(14, 60), Size = new Size(160, 28) };
            var bSound = new Button { Text = "启用声卡 (UAC2)", Location = new Point(182, 60), Size = new Size(140, 28) };
            var bSerialRef = new Button { Text = "刷新串口", Location = new Point(330, 60), Size = new Size(100, 28) };
            var bDriver = new Button { Text = "安装驱动 (AT/ADB/网卡)", Location = new Point(440, 60), Size = new Size(180, 28) };
            g2.Controls.Add(bDriver);
            g2.Controls.Add(bRefresh);
            g2.Controls.Add(bAdbOn);
            g2.Controls.Add(bAdbOff);
            g2.Controls.Add(bUsb31);
            g2.Controls.Add(bUsb30);
            g2.Controls.Add(bReboot);
            g2.Controls.Add(bSound);
            g2.Controls.Add(bSerialRef);
            g2.Controls.Add(new Label { Text = "切换 ADB / USB 模式 / 重启 / 启用声卡 会重新枚举 USB，工具会自动重连（最长约 75 秒）。", AutoSize = true, Location = new Point(14, 98), ForeColor = Color.Gray });
            g2.Controls.Add(new Label { Text = "USB 模式 31 = 标准 ECM（保留 AT 口，可上网）；30 = 大疆私有组合（无标准网卡）。", AutoSize = true, Location = new Point(14, 120), ForeColor = Color.Gray });

            bRefresh.Click += delegate { RefreshDeviceInfo(); };
            bAdbOn.Click += delegate
            {
                if (!Confirm("打开 ADB？模块会重新枚举 USB，完成后自动重连。")) return;
                _at.Send("AT+ADBEN=1", 1500, true);
                ReconnectAfterReenum(1500);
            };
            bAdbOff.Click += delegate
            {
                if (!Confirm("关闭 ADB？模块会重新枚举 USB，完成后自动重连。")) return;
                _at.Send("AT+ADBEN=0", 1500, true);
                ReconnectAfterReenum(1500);
            };
            bUsb31.Click += delegate
            {
                if (!Confirm("切换到 ECM 模式 (31)？模块会软重启并重新枚举 USB，完成后自动重连。")) return;
                _at.Send("AT+GTUSBMODE=31", 2000, true);
                ReconnectAfterReenum(3000);
            };
            bUsb30.Click += delegate
            {
                if (!Confirm("切换到大疆私有模式 (30)？切换后没有标准 ECM 网卡，模块会软重启。")) return;
                _at.Send("AT+GTUSBMODE=30", 2000, true);
                ReconnectAfterReenum(3000);
            };
            bReboot.Click += delegate
            {
                if (!Confirm("重启模块（AT+CFUN=1,1）？AT/ADB 会断开约 30~60 秒，之后自动重连。")) return;
                _autoRebootArm = false;
                _autoRebootPending = false;
                _at.Send("AT+CFUN=1,1", 2000, true);
                ReconnectAfterReenum(5000);
            };
            bSound.Click += delegate
            {
                if (!Confirm("执行 /etc/init.d/bw_soundcard（UAC2 声卡）？可能重新枚举 USB。")) return;
                _at.Send("AT+SYSCMD=/etc/init.d/bw_soundcard", 3000, true);
                ReconnectAfterReenum(2500);
            };
            bSerialRef.Click += delegate { RefreshPorts(); RefreshSerialList(); _log.Add(LogSource.Device, "已刷新串口列表"); };
            bDriver.Click += delegate
            {
                string exe = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "VoGT+ Driver Installer.exe");
                if (!File.Exists(exe)) { _log.Add(LogSource.System, "未找到驱动安装程序: " + exe); return; }
                if (!Confirm("运行“VoGT+ Driver Installer”？\n会弹出 UAC 管理员确认，安装 AT 串口 / ADB / NDIS 驱动。")) return;
                try
                {
                    var psi = new ProcessStartInfo(exe) { UseShellExecute = true, Verb = "runas" };
                    Process.Start(psi);
                }
                catch (Exception ex) { _log.Add(LogSource.System, "启动驱动安装程序失败: " + ex.Message); }
            };
            return p;
        }

        // ============================================================
        // ============================================================
        //  SIM slot switch (0 = physical SIM, 1 = built-in SIM)
        // ============================================================
        private Panel BuildSimPage()
        {
            var p = new Panel();
            var g = new GroupBox { Text = "SIM 卡槽切换", Location = new Point(10, 10), Size = new Size(930, 160), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            p.Controls.Add(g);
            var bPhy = new Button { Text = "切到物理 SIM (0)", Location = new Point(14, 28), Size = new Size(160, 30) };
            var bEmb = new Button { Text = "切到内置 SIM (1)", Location = new Point(184, 28), Size = new Size(160, 30) };
            var bRef = new Button { Text = "刷新 SIM 信息", Location = new Point(354, 28), Size = new Size(130, 30) };
            g.Controls.Add(bPhy);
            g.Controls.Add(bEmb);
            g.Controls.Add(bRef);
            _lblSimSlot = new Label { Text = "当前槽位：—", AutoSize = true, Location = new Point(14, 74), Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold) };
            g.Controls.Add(_lblSimSlot);
            g.Controls.Add(new Label { Text = "映射：0 = 物理 SIM（自己插的实体卡）；1 = 内置 SIM（模块自带）。切换后模组会重新搜网/注册，短暂断网。", AutoSize = true, Location = new Point(14, 104), ForeColor = Color.Gray });
            g.Controls.Add(new Label { Text = "物理卡切回后若显示 SIM ERROR：确认卡已插好，可稍等、拔插模块（断电重插）后再切一次；内置卡一般几秒就绪。", AutoSize = true, Location = new Point(14, 126), ForeColor = Color.Gray });

            var g2 = new GroupBox { Text = "SIM 信息", Location = new Point(10, 178), Size = new Size(930, 262), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom };
            p.Controls.Add(g2);
            _txtSim = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Location = new Point(8, 22), Size = new Size(910, 230), Font = new Font("Consolas", 9F), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            g2.Controls.Add(_txtSim);

            bPhy.Click += delegate { SwitchSim(0); };
            bEmb.Click += delegate { SwitchSim(1); };
            bRef.Click += delegate { RefreshSimInfo(); };
            return p;
        }

        private static string Flat(string s)
        {
            return (s ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
        }

        private void RefreshSimInfo()
        {
            if (!_at.IsOpen) { _txtSim.Text = "未连接"; _lblSimSlot.Text = "当前槽位：—"; return; }
            string sw = _at.Send("AT+GTSWITCHSIM?", 1000, false);
            string ds = _at.Send("AT+GTDUALSIM?", 1000, false);
            string dsall = _at.Send("AT+GTDUALSIM", 1000, false);
            string app = _at.Send("AT$QCSIMAPP?", 1000, false);
            string stat = _at.Send("AT$QCSIMSTAT?", 1000, false);
            string pin = _at.Send("AT+CPIN?", 1000, false);
            string ccid = _at.Send("AT+CCID", 1000, false);
            string cops = _at.Send("AT+COPS?", 1200, false);
            string cereg = _at.Send("AT+CEREG?", 1000, false);
            string slot = DeviceOps.Val(sw, @"\+GTSWITCHSIM:\s*(\d+)");
            if (slot.Length > 0)
            {
                _snap.SimSlot = slot;
                RenderSnapshot();
            }
            _lblSimSlot.Text = "当前槽位：" + (slot.Length > 0 ? slot + "（" + DeviceSnapshot.SimSlotName(slot) + "）" : "—");
            var sb = new StringBuilder();
            sb.AppendLine("== 槽位 ==");
            sb.AppendLine("AT+GTSWITCHSIM? : " + Flat(sw));
            sb.AppendLine("AT+GTDUALSIM?   : " + Flat(ds));
            sb.AppendLine("AT+GTDUALSIM    : " + Flat(dsall));
            sb.AppendLine("AT$QCSIMAPP?    : " + Flat(app));
            sb.AppendLine("AT$QCSIMSTAT?   : " + Flat(stat));
            sb.AppendLine();
            sb.AppendLine("== SIM 状态 ==");
            sb.AppendLine("AT+CPIN?        : " + Flat(pin));
            sb.AppendLine("AT+CCID         : " + Flat(ccid));
            sb.AppendLine("AT+COPS?        : " + Flat(cops));
            sb.AppendLine("AT+CEREG?       : " + Flat(cereg));
            sb.AppendLine();
            sb.AppendLine("说明：0 = 物理 SIM（自插实体卡）；1 = 内置 SIM（模块自带）。");
            sb.AppendLine("      AT+GTDUALSIM? 格式：<sim_app>,<sub_app>,<sys_mode>；SUB1=物理卡，SUB2=内置卡。");
            _txtSim.Text = sb.ToString();
        }

        private void SwitchSim(int slot)
        {
            if (!_at.IsOpen) { _log.Add(LogSource.System, "串口未连接"); return; }
            string name = slot == 0 ? "物理 SIM" : "内置 SIM";
            if (!Confirm("切换到 " + name + "（AT+GTSWITCHSIM=" + slot + "）？\n模块会重新搜网/注册，短暂断网。")) return;
            SwitchSimSilent(slot);
        }

        private void SwitchSimSilent(int slot)
        {
            if (!_at.IsOpen) { _log.Add(LogSource.System, "串口未连接，无法切换 SIM"); return; }
            string name = slot == 0 ? "物理 SIM" : "内置 SIM";
            _log.Add(LogSource.Device, "== 切换 SIM 卡槽到 " + name + "（槽 " + slot + "，无确认） ==");
            _at.Send("AT+GTSWITCHSIM=" + slot, 1500, true);
            _lblSimSlot.Text = "当前槽位：正在切换到 " + name + "…";
            StartSimPoll(slot);
        }

        private void StartSimPoll(int slot)
        {
            _simPollTarget = slot;
            _simPollTries = 0;
            if (_tSimPoll == null)
            {
                _tSimPoll = new System.Windows.Forms.Timer { Interval = 2000 };
                _tSimPoll.Tick += delegate { SimPollTick(); };
            }
            _tSimPoll.Start();
        }

        private void SimPollTick()
        {
            if (!_at.IsOpen || _at.Busy) return;
            _simPollTries++;
            string r = _at.Send("AT+CPIN?", 800, false);
            bool ready = r.IndexOf("READY", StringComparison.Ordinal) >= 0;
            if (ready || _simPollTries >= 15)
            {
                if (_tSimPoll != null) _tSimPoll.Stop();
                _log.Add(LogSource.Device, ready ? ("SIM 已就绪（槽 " + _simPollTarget + "）") : ("SIM 尚未就绪（槽 " + _simPollTarget + "）；可稍后刷新，或检查实体卡/拔插模块"));
                RefreshSimInfo();
                RefreshDeviceInfo();
            }
        }

        private Panel BuildConnPage()
        {
            var p = new Panel();
            var g = new GroupBox { Text = "APN / PDP / 数据拨号（ECM 模式）", Location = new Point(10, 10), Size = new Size(930, 165), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            p.Controls.Add(g);

            g.Controls.Add(new Label { Text = "APN:", AutoSize = true, Location = new Point(14, 32) });
            _txtApn = new TextBox { Text = "cmnet", Location = new Point(54, 29), Size = new Size(160, 24) };
            g.Controls.Add(_txtApn);
            g.Controls.Add(new Label { Text = "CID:", AutoSize = true, Location = new Point(228, 32) });
            _numCid = new NumericUpDown { Minimum = 1, Maximum = 10, Value = 1, Location = new Point(262, 29), Size = new Size(50, 24) };
            g.Controls.Add(_numCid);

            var bApn = new Button { Text = "设置APN (CGDCONT)", Location = new Point(326, 27), Size = new Size(150, 28) };
            var bAct = new Button { Text = "激活PDP (CGACT=1)", Location = new Point(484, 27), Size = new Size(140, 28) };
            var bDeact = new Button { Text = "去激活PDP (CGACT=0)", Location = new Point(632, 27), Size = new Size(150, 28) };
            g.Controls.Add(bApn);
            g.Controls.Add(bAct);
            g.Controls.Add(bDeact);

            var bStart = new Button { Text = "启动上网 (GTRNDIS=1)", Location = new Point(14, 64), Size = new Size(160, 28) };
            var bStop = new Button { Text = "断开上网 (GTRNDIS=0)", Location = new Point(182, 64), Size = new Size(160, 28) };
            var bStatus = new Button { Text = "查询状态", Location = new Point(350, 64), Size = new Size(100, 28) };
            var bNic = new Button { Text = "刷新网卡", Location = new Point(458, 64), Size = new Size(100, 28) };
            var bNetConn = new Button { Text = "打开网络连接", Location = new Point(566, 64), Size = new Size(120, 28) };
            var bRenew = new Button { Text = "刷新IP", Location = new Point(694, 64), Size = new Size(90, 28) };
            var bPing = new Button { Text = "测试连通性", Location = new Point(792, 64), Size = new Size(110, 28) };
            g.Controls.Add(bStart);
            g.Controls.Add(bStop);
            g.Controls.Add(bStatus);
            g.Controls.Add(bNic);
            g.Controls.Add(bNetConn);
            g.Controls.Add(bRenew);
            g.Controls.Add(bPing);

            _lblNetState = new Label { Text = "数据状态：—", AutoSize = true, Location = new Point(14, 104) };
            _lblAdapter = new Label { Text = "网卡：—", AutoSize = true, Location = new Point(14, 128) };
            g.Controls.Add(_lblNetState);
            g.Controls.Add(_lblAdapter);

            var nic = new GroupBox { Text = "Windows 网卡（查找 Baiwang / NDIS / ECM 适配器）", Location = new Point(10, 183), Size = new Size(930, 190), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom };
            p.Controls.Add(nic);
            _txtNics = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Location = new Point(8, 22), Size = new Size(910, 158), Font = new Font("Consolas", 9F), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            nic.Controls.Add(_txtNics);
            p.Controls.Add(new Label { Text = "ECM 拨号流程：CGDCONT=1,\"IP\",\"<APN>\" → CGACT=1,1 → GTRNDIS=0,1 → GTRNDIS=1,1 → Windows 网卡 DHCP 获取 IP（169.254.* 时点“刷新IP”）。", AutoSize = true, Location = new Point(14, 380), ForeColor = Color.Gray });

            bApn.Click += delegate { _at.Send("AT+CGDCONT=" + ((int)_numCid.Value) + ",\"IP\",\"" + ((_txtApn.Text ?? "").Trim()) + "\"", 1500, true); };
            bAct.Click += delegate { _at.Send("AT+CGACT=1," + ((int)_numCid.Value), 2500, true); };
            bDeact.Click += delegate { _at.Send("AT+CGACT=0," + ((int)_numCid.Value), 2000, true); };
            bStart.Click += delegate { StartData(); };
            bStop.Click += delegate { StopData(); };
            bStatus.Click += delegate { NetStatus(); };
            bNic.Click += delegate { RefreshNics(); };
            bNetConn.Click += delegate { try { Process.Start("ncpa.cpl"); } catch (Exception ex) { _log.Add(LogSource.Net, "打开网络连接失败: " + ex.Message); } };
            bRenew.Click += delegate { RunProcess("ipconfig", "/renew", true); RunLater(4000, delegate { RefreshNics(); }); };
            bPing.Click += delegate
            {
                Task.Run(delegate
                {
                    try
                    {
                        using (var png = new Ping())
                        {
                            var r = png.Send("223.5.5.5", 2500);
                            _log.Add(LogSource.Net, "Ping 223.5.5.5: " + r.Status + " " + r.RoundtripTime + " ms");
                        }
                    }
                    catch (Exception ex) { _log.Add(LogSource.Net, "Ping 失败: " + ex.Message); }
                });
            };
            return p;
        }

        // ============================================================
        private Panel BuildVoicePage()
        {
            var p = new Panel();
            var g = new GroupBox { Text = "语音通话", Location = new Point(10, 10), Size = new Size(930, 170), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            p.Controls.Add(g);

            g.Controls.Add(new Label { Text = "号码:", AutoSize = true, Location = new Point(14, 32) });
            _txtNumber = new TextBox { Text = "10086", Location = new Point(58, 29), Size = new Size(170, 24) };
            g.Controls.Add(_txtNumber);
            var bDial = new Button { Text = "拨打 (ATD号码;)", Location = new Point(240, 27), Size = new Size(140, 28) };
            var bHang = new Button { Text = "挂断 (ATH)", Location = new Point(390, 27), Size = new Size(100, 28) };
            var bAns = new Button { Text = "接听 (ATA)", Location = new Point(500, 27), Size = new Size(100, 28) };
            var bClcc = new Button { Text = "查询状态", Location = new Point(610, 27), Size = new Size(90, 28) };
            g.Controls.Add(bDial);
            g.Controls.Add(bHang);
            g.Controls.Add(bAns);
            g.Controls.Add(bClcc);

            _lblCall = new Label { Text = "通话状态：空闲", AutoSize = true, Location = new Point(14, 74), Font = new Font("Microsoft YaHei UI", 10F, FontStyle.Bold) };
            g.Controls.Add(_lblCall);
            _chkAutoCall = new CheckBox { Text = "自动刷新通话状态(2s)", AutoSize = true, Location = new Point(360, 72) };
            _chkNotify = new CheckBox { Text = "来电提醒（振铃时弹窗）", AutoSize = true, Location = new Point(580, 72), Checked = true };
            g.Controls.Add(_chkAutoCall);
            g.Controls.Add(_chkNotify);
            g.Controls.Add(new Label { Text = "拨号自动补英文分号（ATD10086;），挂断 ATH，接听 ATA。来电：是=接听，否=挂断，取消=忽略。", AutoSize = true, Location = new Point(14, 110), ForeColor = Color.Gray });

            // ---- UAC2 audio bridge + module voice bridge ----
            var g2 = new GroupBox { Text = "语音音频（ADB TCP 双向；UAC 声卡已停用）", Location = new Point(10, 190), Size = new Size(930, 245), Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right };
            p.Controls.Add(g2);

            g2.Controls.Add(new Label { Text = "（未使用）模块麦克风:", AutoSize = true, Location = new Point(14, 26) });
            _cmbAudioModIn = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(190, 23), Size = new Size(300, 24) };
            g2.Controls.Add(_cmbAudioModIn);
            g2.Controls.Add(new Label { Text = "播放到（我的扬声器）:", AutoSize = true, Location = new Point(14, 56) });
            _cmbAudioPcOut = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(190, 53), Size = new Size(300, 24) };
            g2.Controls.Add(_cmbAudioPcOut);
            g2.Controls.Add(new Label { Text = "我的麦克风:", AutoSize = true, Location = new Point(14, 86) });
            _cmbAudioPcIn = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(190, 83), Size = new Size(300, 24) };
            g2.Controls.Add(_cmbAudioPcIn);
            g2.Controls.Add(new Label { Text = "（未使用）模块扬声器:", AutoSize = true, Location = new Point(14, 116) });
            _cmbAudioModOut = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(190, 113), Size = new Size(300, 24) };
            g2.Controls.Add(_cmbAudioModOut);

            var bBridgeStart = new Button { Text = "启动语音桥", Location = new Point(510, 23), Size = new Size(100, 26) };
            var bVoiceInstall = new Button { Text = "安装语音桥", Location = new Point(616, 23), Size = new Size(100, 26) };
            var bAudioStart = new Button { Text = "接通音频", Location = new Point(722, 23), Size = new Size(100, 26) };
            var bAudioStop = new Button { Text = "停止上行", Location = new Point(828, 23), Size = new Size(90, 26) };
            var bAudioRefresh = new Button { Text = "刷新音频设备", Location = new Point(510, 53), Size = new Size(100, 26) };
            var bAudioTest = new Button { Text = "测试音频", Location = new Point(616, 53), Size = new Size(100, 26) };
            _chkAudioAuto = new CheckBox { Text = "通话时自动启用", AutoSize = true, Location = new Point(722, 55), Checked = true };
            _chkAudioMute = new CheckBox { Text = "静音（不发送我的声音）", AutoSize = true, Location = new Point(510, 86) };
            _chkAutoReboot = new CheckBox { Text = "通话后自动重启并切回物理SIM", AutoSize = true, Location = new Point(722, 86) };
            g2.Controls.Add(bBridgeStart);
            g2.Controls.Add(bVoiceInstall);
            g2.Controls.Add(bAudioStart);
            g2.Controls.Add(bAudioStop);
            g2.Controls.Add(bAudioRefresh);
            g2.Controls.Add(bAudioTest);
            g2.Controls.Add(_chkAudioAuto);
            g2.Controls.Add(_chkAudioMute);
            g2.Controls.Add(_chkAutoReboot);

            _lblAudioHint = new Label
            {
                Location = new Point(14, 142), Size = new Size(900, 92), AutoSize = false,
                ForeColor = Color.Gray, Text = "语音桥未启动。自动模式下拨通后会启动模块语音桥并接通音频；语音桥当前只绑定启动它的那一通电话；后续通话需重启模块。"
            };
            g2.Controls.Add(_lblAudioHint);

            bDial.Click += delegate
            {
                string num = (_txtNumber.Text ?? "").Trim();
                if (num.Length == 0) { _log.Add(LogSource.Voice, "请输入号码"); return; }
                _at.Send("ATD" + num + ";", 2500, true);
                RunLater(1500, delegate { UpdateCallState(); });
            };
            bHang.Click += delegate { _at.Send("ATH", 1500, true); _voiceCallActive = false; StopVoiceUplink(); RunLater(800, delegate { UpdateCallState(); }); RunLater(1600, delegate { ScheduleAutoRebootAfterCall(); }); };
            bAns.Click += delegate { _at.Send("ATA", 1500, true); RunLater(800, delegate { UpdateCallState(); }); };
            bClcc.Click += delegate { UpdateCallState(); };
            bBridgeStart.Click += delegate { StartModuleBridge(); };
            bVoiceInstall.Click += delegate { InstallVoiceBridge(); };
            bAudioStart.Click += delegate { StartVoiceAudio(); };
            bAudioStop.Click += delegate { StopVoiceUplink(); };
            bAudioRefresh.Click += delegate { RefreshAudioDevices(); };
            bAudioTest.Click += delegate { TestVoiceAudio(); };
            _chkAudioMute.CheckedChanged += delegate { ApplyVoiceMute(); };
            _chkAutoReboot.CheckedChanged += delegate
            {
                try
                {
                    _data.Settings.AutoRebootAfterCall = _chkAutoReboot.Checked;
                    Store.Save(_data);
                }
                catch { }
            };

            _tVoiceAuto = new System.Windows.Forms.Timer { Interval = 1200 };
            _tVoiceAuto.Tick += delegate { VoiceAutoTick(); };
            return p;
        }

        // ============================================================
        private Panel BuildNetDiagPage()
        {
            var p = new Panel();
            var b = new Button { Text = "刷新诊断", Location = new Point(10, 10), Size = new Size(110, 28) };
            p.Controls.Add(b);
            p.Controls.Add(new Label { Text = "数据源：AT+GTCCINFO?（LTE 服务/邻区）+ AT+CSQ + AT+COPS? + AT+CEREG?/CREG? + AT+GTRAT?（MCC/MNC、TAC/CellID/EARFCN 按 16 进制解析）", AutoSize = true, Location = new Point(130, 16), ForeColor = Color.Gray });
            _txtNet = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Location = new Point(10, 46), Size = new Size(930, 396), Font = new Font("Consolas", 9.5F), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            p.Controls.Add(_txtNet);
            b.Click += delegate { RefreshNetDiag(); };
            return p;
        }

        // ============================================================
        private Panel BuildAtPage()
        {
            var p = new Panel();
            p.Controls.Add(new Label { Text = "AT 命令:", AutoSize = true, Location = new Point(10, 18) });
            _txtCmd = new TextBox { Text = "ATI", Location = new Point(78, 15), Size = new Size(420, 24) };
            p.Controls.Add(_txtCmd);
            p.Controls.Add(new Label { Text = "超时(ms):", AutoSize = true, Location = new Point(510, 18) });
            _numTimeout = new NumericUpDown { Minimum = 200, Maximum = 20000, Value = 1500, Increment = 100, Location = new Point(588, 15), Size = new Size(70, 24) };
            p.Controls.Add(_numTimeout);
            var bSend = new Button { Text = "发送", Location = new Point(668, 13), Size = new Size(80, 28) };
            p.Controls.Add(bSend);

            string[] quick1 = { "ATI", "AT+CGMR", "AT+CGSN", "AT+CPIN?", "AT+CSQ", "AT+CEREG?", "AT+COPS?", "AT+GTCCINFO?" };
            string[] quick2 = { "AT+GTUSBMODE?", "AT+ADBEN?", "AT+GTRNDIS?", "AT+CGACT?", "AT+CGPADDR", "AT+GTDUALSIM?", "AT+GTSWITCHSIM?", "AT+CLCC" };
            int x = 10;
            foreach (string q in quick1)
            {
                var qb = new Button { Text = q, Location = new Point(x, 50), Size = new Size(104, 28) };
                string cmd = q;
                qb.Click += delegate { SendAtCommand(cmd); };
                p.Controls.Add(qb);
                x += 108;
            }
            x = 10;
            foreach (string q in quick2)
            {
                var qb = new Button { Text = q, Location = new Point(x, 84), Size = new Size(104, 28) };
                string cmd = q;
                qb.Click += delegate { SendAtCommand(cmd); };
                p.Controls.Add(qb);
                x += 108;
            }

            p.Controls.Add(new Label { Text = "收藏:", AutoSize = true, Location = new Point(10, 130) });
            _cmbFav = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(56, 127), Size = new Size(250, 24) };
            p.Controls.Add(_cmbFav);
            var bFavAdd = new Button { Text = "收藏当前", Location = new Point(314, 125), Size = new Size(80, 28) };
            var bFavDel = new Button { Text = "删除", Location = new Point(402, 125), Size = new Size(60, 28) };
            p.Controls.Add(bFavAdd);
            p.Controls.Add(bFavDel);
            p.Controls.Add(new Label { Text = "历史:", AutoSize = true, Location = new Point(478, 130) });
            _cmbHist = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(524, 127), Size = new Size(240, 24) };
            p.Controls.Add(_cmbHist);
            var bHistClear = new Button { Text = "清空历史", Location = new Point(772, 125), Size = new Size(80, 28) };
            p.Controls.Add(bHistClear);

            p.Controls.Add(new Label { Text = "模块 shell (AT+SYSCMD=):", AutoSize = true, Location = new Point(10, 170) });
            _txtShell = new TextBox { Text = "cat /sys/class/android_usb/android0/functions", Location = new Point(176, 167), Size = new Size(520, 24) };
            p.Controls.Add(_txtShell);
            var bShell = new Button { Text = "执行", Location = new Point(704, 165), Size = new Size(80, 28) };
            p.Controls.Add(bShell);

            var bProbe = new Button { Text = "探测指令支持", Location = new Point(10, 204), Size = new Size(130, 28) };
            p.Controls.Add(bProbe);
            p.Controls.Add(new Label { Text = "逐条发送安全查询指令，结果写入下方（当前会话）", AutoSize = true, Location = new Point(150, 210), ForeColor = Color.Gray });
            _txtCap = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Location = new Point(10, 240), Size = new Size(930, 204), Font = new Font("Consolas", 9F), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            p.Controls.Add(_txtCap);

            bSend.Click += delegate { SendAtCommand((_txtCmd.Text ?? "").Trim()); };
            _cmbFav.SelectedIndexChanged += delegate
            {
                if (_cmbFav.SelectedIndex >= 0) _txtCmd.Text = (string)_cmbFav.Items[_cmbFav.SelectedIndex];
            };
            _cmbHist.SelectedIndexChanged += delegate
            {
                if (_cmbHist.SelectedIndex >= 0) _txtCmd.Text = (string)_cmbHist.Items[_cmbHist.SelectedIndex];
            };
            bFavAdd.Click += delegate
            {
                string cmd = (_txtCmd.Text ?? "").Trim();
                if (cmd.Length == 0) return;
                if (!_data.Favorites.Contains(cmd))
                {
                    _data.Favorites.Add(cmd);
                    Store.Save(_data);
                    RefreshFavCombo();
                }
            };
            bFavDel.Click += delegate
            {
                if (_cmbFav.SelectedIndex < 0) return;
                string cmd = (string)_cmbFav.Items[_cmbFav.SelectedIndex];
                _data.Favorites.Remove(cmd);
                Store.Save(_data);
                RefreshFavCombo();
            };
            bHistClear.Click += delegate { _data.History.Clear(); Store.Save(_data); RefreshHistoryCombo(); };
            bShell.Click += delegate
            {
                string cmd = (_txtShell.Text ?? "").Trim();
                if (cmd.Length == 0) return;
                _at.Send("AT+SYSCMD=" + cmd, 3000, true);
            };
            bProbe.Click += delegate { StartProbe(); };
            return p;
        }

        // ============================================================
        private Panel BuildSmsPage()
        {
            var p = new Panel();
            var g = new GroupBox { Text = "收件箱", Location = new Point(10, 10), Size = new Size(930, 270) };
            p.Controls.Add(g);
            _lblSmsInfo = new Label { Text = "未连接", AutoSize = true, Location = new Point(10, 22), ForeColor = Color.DimGray };
            g.Controls.Add(_lblSmsInfo);
            var bRef = new Button { Text = "刷新短信", Location = new Point(10, 46), Size = new Size(90, 26) };
            g.Controls.Add(bRef);
            var bDel = new Button { Text = "删除选中", Location = new Point(106, 46), Size = new Size(90, 26) };
            g.Controls.Add(bDel);
            _chkSmsAuto = new CheckBox { Text = "自动刷新(10s)", AutoSize = true, Location = new Point(206, 50) };
            g.Controls.Add(_chkSmsAuto);
            _lstSms = new ListView
            {
                View = View.Details, FullRowSelect = true, HideSelection = false, MultiSelect = false,
                Location = new Point(10, 78), Size = new Size(910, 108),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            _lstSms.Columns.Add("序号", 46);
            _lstSms.Columns.Add("状态", 54);
            _lstSms.Columns.Add("号码", 140);
            _lstSms.Columns.Add("时间", 150);
            _lstSms.Columns.Add("摘要", 500);
            g.Controls.Add(_lstSms);
            _txtSmsView = new TextBox
            {
                Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                Location = new Point(10, 192), Size = new Size(910, 68),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right,
                Font = new Font("Consolas", 9F)
            };
            g.Controls.Add(_txtSmsView);

            var g2 = new GroupBox { Text = "发送短信", Location = new Point(10, 288), Size = new Size(930, 150) };
            p.Controls.Add(g2);
            g2.Controls.Add(new Label { Text = "号码", AutoSize = true, Location = new Point(10, 28) });
            _txtSmsTo = new TextBox { Location = new Point(50, 24), Size = new Size(230, 24) };
            g2.Controls.Add(_txtSmsTo);
            g2.Controls.Add(new Label { Text = "内容", AutoSize = true, Location = new Point(10, 60) });
            _txtSmsBody = new TextBox
            {
                Multiline = true, ScrollBars = ScrollBars.Vertical, MaxLength = 70,
                Location = new Point(50, 56), Size = new Size(740, 54),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right
            };
            g2.Controls.Add(_txtSmsBody);
            _lblSmsCount = new Label { Text = "0 / 70 字", AutoSize = true, Location = new Point(50, 116), ForeColor = Color.DimGray };
            g2.Controls.Add(_lblSmsCount);
            var bSend = new Button { Text = "发送短信", Location = new Point(806, 112), Size = new Size(110, 30), Anchor = AnchorStyles.Top | AnchorStyles.Right };
            g2.Controls.Add(bSend);
            g2.Controls.Add(new Label { Text = "中文按 UCS2 单条发送（最多 70 字）；号码可带开头 +", AutoSize = true, Location = new Point(300, 28), ForeColor = Color.DimGray });

            bRef.Click += delegate { RefreshSms(); };
            bDel.Click += delegate { DeleteSelectedSms(); };
            bSend.Click += delegate { SendSmsFromUi(); };
            _txtSmsBody.TextChanged += delegate { UpdateSmsCount(); };
            _lstSms.SelectedIndexChanged += delegate { ShowSelectedSms(); };
            return p;
        }

        private void UpdateSmsCount()
        {
            if (_lblSmsCount == null || _txtSmsBody == null) return;
            int n = _txtSmsBody.TextLength;
            _lblSmsCount.Text = n + " / 70 字";
            _lblSmsCount.ForeColor = n > 70 ? Color.Firebrick : Color.DimGray;
        }

        private void RefreshSms()
        {
            if (!_at.IsOpen) { if (_lblSmsInfo != null) _lblSmsInfo.Text = "未连接"; return; }
            if (_at.Busy) return;
            string cnum = _at.Send("AT+CNUM", 1200, false);
            string cpms = _at.Send("AT+CPMS?", 1200, false);
            _at.Send("AT+CMGF=1", 800, false);
            string resp = _at.Send("AT+CMGL=\"ALL\"", 15000, false);
            _at.Send("AT+CMGF=0", 800, false);
            List<SmsMsg> list = SmsCodec.ParseCmgl(resp);
            _smsList = new List<SmsMsg>(list.OrderByDescending(m => m.Index));
            _lstSms.BeginUpdate();
            _lstSms.Items.Clear();
            int unread = 0;
            foreach (SmsMsg m in _smsList)
            {
                if (m.Unread) unread++;
                var it = new ListViewItem(m.Index.ToString());
                it.SubItems.Add(m.StatShort);
                it.SubItems.Add(m.Sender);
                it.SubItems.Add(m.Date);
                string preview = (m.Body ?? "").Replace("\r", " ").Replace("\n", " ");
                if (preview.Length > 70) preview = preview.Substring(0, 70) + "…";
                it.SubItems.Add(preview);
                it.Tag = m;
                _lstSms.Items.Add(it);
            }
            _lstSms.EndUpdate();
            _txtSmsView.Text = "";
            string own = SmsCodec.ParseCnum(cnum);
            string cp = SmsCodec.ParseCpms(cpms);
            _lblSmsInfo.Text = "本机号码: " + (own.Length > 0 ? own : "—") + "    存储: " + (cp.Length > 0 ? cp : "—") + "    共 " + list.Count + " 条，未读 " + unread;
            _log.Add(LogSource.At, "短信已刷新: " + list.Count + " 条（未读 " + unread + "）");
        }

        private void ShowSelectedSms()
        {
            if (_lstSms.SelectedItems.Count == 0) { _txtSmsView.Text = ""; return; }
            var m = _lstSms.SelectedItems[0].Tag as SmsMsg;
            if (m == null) return;
            _txtSmsView.Text = "[" + m.StatShort + "] " + m.Sender + "   " + m.Date + "\r\n" + m.Body;
        }

        private void DeleteSelectedSms()
        {
            if (!_at.IsOpen) { _log.Add(LogSource.System, "串口未连接"); return; }
            if (_lstSms.SelectedItems.Count == 0) { _log.Add(LogSource.System, "请先在列表中选中一条短信"); return; }
            var m = _lstSms.SelectedItems[0].Tag as SmsMsg;
            if (m == null) return;
            if (MessageBox.Show(this, "删除第 " + m.Index + " 条短信（" + m.Sender + "）？", "删除短信", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            string r = _at.Send("AT+CMGD=" + m.Index, 2000, true);
            if (r.IndexOf("ERROR", StringComparison.Ordinal) >= 0)
            {
                _log.Add(LogSource.At, "删除短信失败 #" + m.Index);
                MessageBox.Show(this, "删除失败", "删除短信", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            else
            {
                _log.Add(LogSource.At, "已删除短信 #" + m.Index);
            }
            RefreshSms();
        }

        private void SendSmsFromUi()
        {
            if (!_at.IsOpen) { _log.Add(LogSource.System, "串口未连接"); return; }
            if (_at.Busy) return;
            string to = (_txtSmsTo.Text ?? "").Trim();
            string body = _txtSmsBody.Text ?? "";
            if (body.Trim().Length == 0) { MessageBox.Show(this, "短信内容为空", "发送短信", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            string err;
            string pdu = SmsCodec.BuildPdu(to, body, out err);
            if (pdu == null) { MessageBox.Show(this, err, "发送短信", MessageBoxButtons.OK, MessageBoxIcon.Warning); return; }
            _at.Send("AT+CMGF=0", 800, false);
            string resp = _at.SendPrompt("AT+CMGS=" + SmsCodec.PduLength(pdu), pdu, 15000, false);
            bool ok = resp.IndexOf("+CMGS", StringComparison.Ordinal) >= 0 && resp.IndexOf("OK", StringComparison.Ordinal) >= 0;
            if (ok)
            {
                _log.Add(LogSource.At, "短信发送成功 → " + to + "（" + (body.Length > 30 ? body.Substring(0, 30) + "…" : body) + "）");
                _txtSmsBody.Text = "";
                RefreshSms();
            }
            else
            {
                string info = (resp ?? "").Replace("\r", " ").Replace("\n", " ").Trim();
                if (info.Length > 300) info = info.Substring(0, 300);
                _log.Add(LogSource.At, "短信发送失败: " + info);
                MessageBox.Show(this, "发送失败:\n" + info, "发送短信", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private Panel BuildAboutPage()
        {
            var p = new Panel { Dock = DockStyle.Fill, BackColor = SystemColors.Control };

            var logo = new PictureBox { Location = new Point(18, 12), Size = new Size(86, 86), SizeMode = PictureBoxSizeMode.Zoom };
            try
            {
                using (var rs = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("VoGTPlus.logo.png"))
                {
                    if (rs != null) logo.Image = Image.FromStream(rs);
                }
            }
            catch { }
            p.Controls.Add(logo);

            p.Controls.Add(new Label { Text = "VoGT+ Toolbox", Font = new Font("Microsoft YaHei UI", 22F, FontStyle.Bold), AutoSize = true, Location = new Point(118, 10) });
            p.Controls.Add(new Label { Text = "DJI Cellular Dongle 2 / Fibocom NL668T-GL 工具箱", Font = new Font("Microsoft YaHei UI", 10F), AutoSize = true, Location = new Point(120, 52) });
            p.Controls.Add(new Label { Text = "Windows v1.2.0 · MIT License", ForeColor = Color.Gray, AutoSize = true, Location = new Point(120, 78) });

            var author = new GroupBox { Text = "开发者", Location = new Point(15, 108), Size = new Size(430, 194) };
            p.Controls.Add(author);

            var avatar = new PictureBox { Location = new Point(15, 30), Size = new Size(110, 110), SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.Transparent };
            try
            {
                using (var rs = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("VoGTPlus.avatar.jpg"))
                {
                    if (rs != null)
                    {
                        using (var src = Image.FromStream(rs)) avatar.Image = RoundImage(src, 110);
                    }
                }
            }
            catch { }
            author.Controls.Add(avatar);

            author.Controls.Add(new Label { Text = "iC1aude", Font = new Font("Microsoft YaHei UI", 14F, FontStyle.Bold), AutoSize = true, Location = new Point(140, 28) });
            author.Controls.Add(new Label { Text = "@byzyizhi-a11y", ForeColor = Color.Gray, AutoSize = true, Location = new Point(140, 60) });
            author.Controls.Add(new Label { Text = "爱折腾 Linux 的一个每天对着电脑荧幕的高中牲", Location = new Point(140, 86), Size = new Size(275, 46), AutoSize = false });
            var lnkProfile = new LinkLabel { Text = "GitHub 主页", AutoSize = true, Location = new Point(140, 144) };
            lnkProfile.LinkClicked += delegate { OpenUrl("https://github.com/byzyizhi-a11y"); };
            author.Controls.Add(lnkProfile);
            var lnkRepo = new LinkLabel { Text = "项目仓库", AutoSize = true, Location = new Point(260, 144) };
            lnkRepo.LinkClicked += delegate { OpenUrl("https://github.com/byzyizhi-a11y/VoGTPlus-Toolbox"); };
            author.Controls.Add(lnkRepo);

            var project = new GroupBox { Text = "项目", Location = new Point(455, 108), Size = new Size(480, 194) };
            p.Controls.Add(project);
            project.Controls.Add(new Label
            {
                Text = "VoGT+ Toolbox 是面向 DJI Cellular Dongle 2 / Fibocom NL668T-GL 的开源管理、诊断与语音工具。",
                Location = new Point(15, 24), Size = new Size(450, 44), AutoSize = false
            });
            project.Controls.Add(new Label
            {
                Text = "支持 AT / SIM / 短信 / 网络诊断 / ADB / 通话音频。\r\nWindows 语音通路：UAC 已停用，使用 ADB TCP 8k 原始音频。",
                Location = new Point(15, 72), Size = new Size(450, 48), AutoSize = false
            });
            var lRepo = new LinkLabel { Text = "GitHub 仓库", AutoSize = true, Location = new Point(15, 136) };
            lRepo.LinkClicked += delegate { OpenUrl("https://github.com/byzyizhi-a11y/VoGTPlus-Toolbox"); };
            project.Controls.Add(lRepo);
            var lRel = new LinkLabel { Text = "Releases", AutoSize = true, Location = new Point(125, 136) };
            lRel.LinkClicked += delegate { OpenUrl("https://github.com/byzyizhi-a11y/VoGTPlus-Toolbox/releases"); };
            project.Controls.Add(lRel);
            var lIss = new LinkLabel { Text = "Issues", AutoSize = true, Location = new Point(215, 136) };
            lIss.LinkClicked += delegate { OpenUrl("https://github.com/byzyizhi-a11y/VoGTPlus-Toolbox/issues"); };
            project.Controls.Add(lIss);
            var lReadme = new LinkLabel { Text = "使用说明", AutoSize = true, Location = new Point(290, 136) };
            lReadme.LinkClicked += delegate { OpenUrl("https://github.com/byzyizhi-a11y/VoGTPlus-Toolbox#readme"); };
            project.Controls.Add(lReadme);

            var lic = new GroupBox { Text = "许可与声明", Location = new Point(15, 312), Size = new Size(920, 120) };
            p.Controls.Add(lic);
            lic.Controls.Add(new Label
            {
                Text = "代码与文档采用 MIT License；随包的 ADB 工具遵循 Apache 2.0。\r\n本项目与 DJI、Fibocom、Qualcomm、BAIWANG 等厂商无隶属关系。\r\n使用本工具及改造硬件产生的任何后果由使用者自行承担，请遵守当地法律法规与运营商条款。\r\nCopyright © 2026–2027 iC1aude（@byzyizhi-a11y）",
                Location = new Point(15, 24), Size = new Size(890, 82), AutoSize = false, ForeColor = Color.DimGray
            });
            return p;
        }

        private Image RoundImage(Image src, int size)
        {
            var bmp = new Bitmap(size, size);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.Transparent);
                using (var path = new GraphicsPath())
                {
                    path.AddEllipse(0, 0, size - 1, size - 1);
                    g.SetClip(path);
                    g.DrawImage(src, new Rectangle(0, 0, size, size));
                }
                using (var pen = new Pen(Color.FromArgb(210, 210, 210), 1f)) g.DrawEllipse(pen, 0, 0, size - 1, size - 1);
            }
            return bmp;
        }

        private void OpenUrl(string url)
        {
            try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true }); }
            catch (Exception ex) { try { _log.Add(LogSource.System, "打开链接失败: " + ex.Message); } catch { } }
        }

        private Panel BuildSerialPage()
        {
            var p = new Panel();
            var b = new Button { Text = "刷新串口列表", Location = new Point(10, 10), Size = new Size(120, 28) };
            p.Controls.Add(b);
            p.Controls.Add(new Label { Text = "CH340 等非模块串口也会列出；MI_02 = AT，MI_00 = DIAG，MI_06 = ADB，MI_07 = UAC2", AutoSize = true, Location = new Point(140, 16), ForeColor = Color.Gray });
            _txtSerial = new TextBox { Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical, Location = new Point(10, 46), Size = new Size(930, 396), Font = new Font("Consolas", 9.5F), Anchor = AnchorStyles.Top | AnchorStyles.Bottom | AnchorStyles.Left | AnchorStyles.Right };
            p.Controls.Add(_txtSerial);
            b.Click += delegate { RefreshSerialList(); };
            return p;
        }

        // ============================================================
        //  top bar / connection
        // ============================================================
        private void RefreshPorts()
        {
            string cur = _cmbPort.Text;
            _cmbPort.Items.Clear();
            string[] names = SerialPort.GetPortNames();
            Array.Sort(names);
            foreach (string n in names) _cmbPort.Items.Add(n);
            string at = AtLink.FindAtPort();
            if (at != null && !_cmbPort.Items.Contains(at)) _cmbPort.Items.Add(at);
            if (cur.Length > 0 && _cmbPort.Items.Contains(cur)) _cmbPort.Text = cur;
            else if (at != null) _cmbPort.Text = at;
            else if (_cmbPort.Items.Count > 0) _cmbPort.SelectedIndex = 0;
        }

        private void TryOpenSelected()
        {
            string name = _cmbPort.Text;
            if (name.Length == 0) { RefreshPorts(); name = _cmbPort.Text; }
            if (name.Length == 0) { _log.Add(LogSource.System, "没有可用串口（检查模块是否插入）"); return; }
            if (_at.Open(name))
            {
                _data.Settings.LastPort = name;
                Store.Save(_data);
                OnConnected(name);
            }
            else SetDisconnectedUi();
        }

        private void OnConnected(string name)
        {
            _btnConnect.Text = "断开";
            _lblConn.Text = "已连接 " + name;
            _lblConn.ForeColor = Color.ForestGreen;
            RefreshDeviceInfo();
            RefreshNics();
        }

        private void SetDisconnectedUi()
        {
            _btnConnect.Text = "连接";
            _lblConn.Text = "未连接";
            _lblConn.ForeColor = Color.Firebrick;
            _lblModel.Text = "型号: —";
            _lblStatus.Text = "未连接";
        }

        private bool Confirm(string text)
        {
            return MessageBox.Show(this, text, "确认", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) == DialogResult.OK;
        }

        private void RunLater(int ms, Action a)
        {
            var t = new System.Windows.Forms.Timer { Interval = ms };
            t.Tick += delegate { t.Stop(); t.Dispose(); try { a(); } catch (Exception ex) { _log.Add(LogSource.System, "延迟任务错误: " + ex.Message); } };
            t.Start();
        }

        private void ReconnectAfterReenum(int initialDelayMs, bool switchPhysicalSim = false)
        {
            _at.Close();
            SetDisconnectedUi();
            RunLater(initialDelayMs, delegate
            {
                _reconnectTries = 0;
                var t = new System.Windows.Forms.Timer { Interval = 1000 };
                _tReconnect = t;
                t.Tick += delegate
                {
                    _reconnectTries++;
                    string p = AtLink.FindAtPort();
                    if (p != null)
                    {
                        RefreshPorts();
                        _cmbPort.Text = p;
                        if (_at.Open(p))
                        {
                            t.Stop();
                            t.Dispose();
                            _tReconnect = null;
                            _data.Settings.LastPort = p;
                            Store.Save(_data);
                            OnConnected(p);
                            _log.Add(LogSource.Device, "已自动重连 " + p);
                            if (switchPhysicalSim)
                            {
                                _log.Add(LogSource.Device, "自动重启完成，正在切回物理 SIM...");
                                RunLater(1200, AutoSwitchPhysicalSimAfterReboot);
                            }
                            return;
                        }
                    }
                    if (_reconnectTries > 75)
                    {
                        t.Stop();
                        t.Dispose();
                        _tReconnect = null;
                        _autoRebootPending = false;
                        _log.Add(LogSource.Device, "等待重连超时（约 75 秒），请手动刷新串口并连接");
                    }
                };
                t.Start();
                _log.Add(LogSource.Device, "等待模块重新枚举 USB（最多约 75 秒）...");
            });
        }

        private void AutoSwitchPhysicalSimAfterReboot()
        {
            if (_at == null || !_at.IsOpen || _at.Busy)
            {
                RunLater(1000, AutoSwitchPhysicalSimAfterReboot);
                return;
            }
            string r = _at.Send("AT+GTSWITCHSIM?", 1000, false);
            string slot = DeviceOps.Val(r, @"\+GTSWITCHSIM:\s*(\d+)");
            _autoRebootPending = false;
            if (slot == "0")
            {
                _log.Add(LogSource.Device, "自动重启后来电：SIM 已是物理槽 0");
                SetAudioHint("模块已自动重启并切回物理 SIM。\r\n等注册到 46000 后即可拨下一通（下一通为重启后首通）。");
                return;
            }
            if (slot == "1")
            {
                SwitchSimSilent(0);
                SetAudioHint("模块已自动重启，正在自动切回物理 SIM0（46000）。\r\n请等 SIM 注册完成后再拨下一通；下一通为重启后首通。");
                return;
            }
            _log.Add(LogSource.Device, "自动重启后读取 SIM 槽失败，请手动切到物理 SIM0");
            SetAudioHint("模块已自动重启，但自动切换物理 SIM 失败。\r\n请在 SIM 页手动切到物理 SIM (0)，等注册后再拨。");
        }

        // ============================================================
        //  snapshot / device
        // ============================================================
        private void RenderSnapshot()
        {
            _lblModel.Text = _snap.RenderModelLine();
            _lblStatus.Text = _snap.RenderStatus();
            _txtDevice.Text = _snap.RenderDeviceText();
        }

        private void RefreshDeviceInfo()
        {
            if (!_at.IsOpen) { _txtDevice.Text = "未连接"; return; }
            var s = DeviceOps.ReadAll(_at);
            CopySnap(s);
            RenderSnapshot();
            _log.Add(LogSource.Device, "设备信息已刷新");
        }

        private void CopySnap(DeviceSnapshot s)
        {
            _snap.Port = s.Port;
            _snap.Manufacturer = s.Manufacturer;
            _snap.Model = s.Model;
            _snap.Revision = s.Revision;
            _snap.Imei = s.Imei;
            _snap.Iccid = s.Iccid;
            _snap.Sim = s.Sim;
            _snap.SimSlot = s.SimSlot;
            _snap.Operator = s.Operator;
            _snap.SignalShort = s.SignalShort;
            _snap.Rssi = s.Rssi;
            _snap.Reg = s.Reg;
            _snap.RegShort = s.RegShort;
            _snap.UsbMode = s.UsbMode;
            _snap.Adb = s.Adb;
            _snap.Gtr = s.Gtr;
            _snap.Ip = s.Ip;
            _snap.Pdp = s.Pdp;
            _snap.CidIp = s.CidIp;
        }

        // ============================================================
        //  log
        // ============================================================
        private static string SrcShort(LogSource s)
        {
            switch (s)
            {
                case LogSource.At: return "AT";
                case LogSource.Device: return "DEV";
                case LogSource.Net: return "NET";
                case LogSource.Voice: return "VOICE";
                case LogSource.System: return "SYS";
            }
            return "?";
        }

        private bool MatchesFilter(LogEntry e)
        {
            int idx = _cmbLogFilter != null ? _cmbLogFilter.SelectedIndex : 0;
            return idx <= 0 || (int)e.Source == idx - 1;
        }

        private void OnLogAdded(LogEntry e)
        {
            if (InvokeRequired)
            {
                try { BeginInvoke(new Action<LogEntry>(OnLogAdded), e); } catch { }
                return;
            }
            if (_logBox == null || !MatchesFilter(e)) return;
            AppendLogLine(e);
        }

        private void AppendLogLine(LogEntry e)
        {
            if (_logBox.TextLength > 120000) _logBox.Text = _logBox.Text.Substring(_logBox.TextLength - 60000);
            _logBox.AppendText("[" + e.Time.ToString("HH:mm:ss") + "][" + SrcShort(e.Source) + "] " + e.Text + "\r\n");
            if (_chkAutoScroll.Checked)
            {
                _logBox.SelectionStart = _logBox.TextLength;
                _logBox.ScrollToCaret();
            }
        }

        private void RebuildLogView()
        {
            _logBox.Clear();
            if (InvokeRequired) return;
            foreach (var e in _log.Snapshot())
            {
                if (MatchesFilter(e)) AppendLogLine(e);
            }
        }

        private static string Redact(string s)
        {
            return Regex.Replace(s ?? "", @"\b\d{7,}\b", delegate(Match m)
            {
                string v = m.Value;
                if (v.Length <= 5) return v;
                return v.Substring(0, 3) + new string('*', v.Length - 5) + v.Substring(v.Length - 2);
            });
        }

        // ============================================================
        //  AT page
        // ============================================================
        private void SendAtCommand(string cmd)
        {
            if (cmd.Length == 0) return;
            _at.Send(cmd, (int)_numTimeout.Value, true);
            AddHistory(cmd);
        }

        private void AddHistory(string cmd)
        {
            _data.History.Remove(cmd);
            _data.History.Insert(0, cmd);
            while (_data.History.Count > 50) _data.History.RemoveAt(_data.History.Count - 1);
            Store.Save(_data);
            RefreshHistoryCombo();
        }

        private void RefreshFavCombo()
        {
            _loadingUi = true;
            _cmbFav.Items.Clear();
            foreach (var f in _data.Favorites) _cmbFav.Items.Add(f);
            _loadingUi = false;
        }

        private void RefreshHistoryCombo()
        {
            _loadingUi = true;
            _cmbHist.Items.Clear();
            foreach (var h in _data.History) _cmbHist.Items.Add(h);
            _loadingUi = false;
        }

        private void StartProbe()
        {
            if (!_at.IsOpen) { _log.Add(LogSource.System, "串口未连接"); return; }
            _probeList = new List<string>(ProbeCommands);
            _probeIdx = 0;
            _cap.Clear();
            _txtCap.Text = "正在探测…\r\n";
            if (_tProbe == null)
            {
                _tProbe = new System.Windows.Forms.Timer { Interval = 120 };
                _tProbe.Tick += delegate { ProbeTick(); };
            }
            _tProbe.Start();
        }

        private void ProbeTick()
        {
            if (!_at.IsOpen || _probeList == null) { if (_tProbe != null) _tProbe.Stop(); return; }
            if (_at.Busy) return;
            if (_probeIdx >= _probeList.Count)
            {
                _tProbe.Stop();
                _log.Add(LogSource.At, "能力探测完成");
                return;
            }
            string c = _probeList[_probeIdx++];
            string r = _at.Send(c, 1000, false);
            string res;
            if (r.IndexOf("ERROR", StringComparison.Ordinal) >= 0 || r.IndexOf("COMMAND NOT SUPPORT", StringComparison.Ordinal) >= 0) res = "不支持";
            else if (r.Trim().Length == 0) res = "无响应";
            else res = "支持";
            _cap[c] = res;
            _txtCap.AppendText(c + "  →  " + res + "\r\n");
        }

        // ============================================================
        //  voice
        // ============================================================
        private void OnRingDetected(string clip)
        {
            UpdateCallLabelFromRing();
            if (_chkNotify == null || !_chkNotify.Checked) return;
            if (_ringShown) return;
            _ringShown = true;
            string num = _clip.Length > 0 ? _clip : (clip ?? "");
            DialogResult r = MessageBox.Show(this,
                "来电：" + (num.Length > 0 ? num : "未知号码") + "\n\n是 = 接听     否 = 挂断     取消 = 忽略",
                "VoGT+ Toolbox 来电提醒", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Information, MessageBoxDefaultButton.Button1);
            if (r == DialogResult.Yes) _at.Send("ATA", 1500, true);
            else if (r == DialogResult.No) _at.Send("ATH", 1500, true);
            _clip = "";
        }

        private void OnClipDetected(string clip)
        {
            _clip = clip ?? "";
            if (_lblCall != null && !_at.Busy && _tCall != null)
            {
                // do not overwrite an active call state label too eagerly
            }
            UpdateCallLabelFromRing();
        }

        private void OnCallEnded()
        {
            _ringShown = false;
            _clip = "";
            if (_lblCall != null) _lblCall.Text = "通话状态：空闲";
            ScheduleAutoRebootAfterCall();
        }

        private void UpdateCallLabelFromRing()
        {
            if (_lblCall != null) _lblCall.Text = "通话状态：来电振铃 " + (_clip.Length > 0 ? _clip : "");
        }

        private void UpdateCallState()
        {
            if (!_at.IsOpen || _at.Busy) return;
            string r = _at.Send("AT+CLCC", 1200, false);
            var sb = new StringBuilder();
            bool any = false;
            foreach (string raw in r.Replace("\r", "").Split('\n'))
            {
                var m = Regex.Match(raw, @"\+CLCC:\s*(\d+),(\d+),(\d+),(\d+),(\d+),""([^""]*)"",(\d+)");
                if (!m.Success) continue;
                any = true;
                int dir = int.Parse(m.Groups[2].Value);
                int stat = int.Parse(m.Groups[3].Value);
                string num = m.Groups[6].Value;
                string st = stat == 0 ? "通话中" : stat == 1 ? "保持" : stat == 2 ? "呼出中" : stat == 3 ? "振铃(呼出)" : stat == 4 ? "来电振铃" : stat == 5 ? "等待" : ("状态" + stat);
                sb.Append((dir == 0 ? "呼出 " : "来电 ") + (num.Length > 0 ? num + " " : "") + st + "；");
            }
            _lblCall.Text = "通话状态：" + (any ? sb.ToString() : "空闲");
            if (!any) { _ringShown = false; _clip = ""; }
        }

        // ============================================================
        //  voice audio bridge (module UAC2 <-> PC)
        // ============================================================
        private AudioDev SelectedAudioDev(ComboBox cb)
        {
            if (cb == null) return null;
            return cb.SelectedItem as AudioDev;
        }

        private bool IsVoiceAudioRunning()
        {
            return (_voicePathA != null && _voicePathA.IsRunning) || (_voicePathB != null && _voicePathB.IsRunning);
        }

        private void SetAudioHint(string text)
        {
            if (_lblAudioHint != null) _lblAudioHint.Text = text ?? "";
        }

        private void RefreshAudioDevices()
        {
            if (_cmbAudioModIn == null) return;
            List<AudioDev> ins = VoiceAudioPath.GetInputDevices();
            List<AudioDev> outs = VoiceAudioPath.GetOutputDevices();
            string keepModIn = SelectedAudioDev(_cmbAudioModIn) != null ? SelectedAudioDev(_cmbAudioModIn).Name : "";
            string keepPcIn = SelectedAudioDev(_cmbAudioPcIn) != null ? SelectedAudioDev(_cmbAudioPcIn).Name : "";
            string keepModOut = SelectedAudioDev(_cmbAudioModOut) != null ? SelectedAudioDev(_cmbAudioModOut).Name : "";
            string keepPcOut = SelectedAudioDev(_cmbAudioPcOut) != null ? SelectedAudioDev(_cmbAudioPcOut).Name : "";

            _cmbAudioModIn.Items.Clear(); _cmbAudioPcIn.Items.Clear();
            _cmbAudioModOut.Items.Clear(); _cmbAudioPcOut.Items.Clear();
            foreach (AudioDev d in ins)
            {
                bool mod = d.Name.IndexOf("Source/Sink", StringComparison.OrdinalIgnoreCase) >= 0;
                if (mod) _cmbAudioModIn.Items.Add(d); else _cmbAudioPcIn.Items.Add(d);
            }
            foreach (AudioDev d in outs)
            {
                bool mod = d.Name.IndexOf("Source/Sink", StringComparison.OrdinalIgnoreCase) >= 0;
                if (mod) _cmbAudioModOut.Items.Add(d); else _cmbAudioPcOut.Items.Add(d);
            }
            SelectAudioByName(_cmbAudioModIn, keepModIn);
            SelectAudioByName(_cmbAudioPcIn, keepPcIn);
            SelectAudioByName(_cmbAudioModOut, keepModOut);
            SelectAudioByName(_cmbAudioPcOut, keepPcOut);

            bool pcReady = _cmbAudioPcIn.Items.Count > 0 && _cmbAudioPcOut.Items.Count > 0;
            if (!pcReady)
            {
                SetAudioHint("没有找到完整的电脑麦克风/扬声器设备。\r\n请检查系统音频设备，然后点“刷新音频设备”。");
            }
            else
            {
                SetAudioHint("已发现电脑音频设备（语音走 ADB TCP 双向，UAC 声卡已停用）。\r\n自动模式下，拨通电话后会自动启动模块语音桥并接通音频；模块语音桥当前只绑定本通电话；下一通需重启模块。");
            }
        }

        private void SelectAudioByName(ComboBox cb, string name)
        {
            if (cb == null || cb.Items.Count == 0) return;
            if (!string.IsNullOrEmpty(name))
            {
                for (int i = 0; i < cb.Items.Count; i++)
                {
                    AudioDev d = cb.Items[i] as AudioDev;
                    if (d != null && string.Equals(d.Name, name, StringComparison.OrdinalIgnoreCase))
                    {
                        cb.SelectedIndex = i;
                        return;
                    }
                }
            }
            cb.SelectedIndex = 0;
        }

        private bool EnsureUplinkForward(int port)
        {
            string adb = FindAdbPath();
            if (adb == null) { _log.Add(LogSource.Voice, "上行 ADB：找不到 adb.exe"); return false; }
            int ec;
            string devOut = RunToolCapture(adb, "devices", 6000, out ec);
            string serial = null;
            foreach (string raw in (devOut ?? "").Replace("\r", "").Split('\n'))
            {
                Match m = Regex.Match(raw.Trim(), @"^(\S+)\s+device$");
                if (m.Success) { serial = m.Groups[1].Value; break; }
            }
            if (serial == null)
            {
                _log.Add(LogSource.Voice, "上行 ADB：未发现 ADB 设备。请先在设备页打开 ADB。");
                return false;
            }
            foreach (int p in new int[] { port, 9124 })
            {
                string o = RunToolCapture(adb, "-s " + serial + " forward tcp:" + p + " tcp:" + p, 6000, out ec);
                if (ec != 0 || (o ?? "").IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    _log.Add(LogSource.Voice, "ADB forward " + p + " 失败：" + TrimText(o));
                    return false;
                }
            }
            return true;
        }

        private bool StartVoicePathB()
        {
            bool muted = _chkAudioMute != null && _chkAudioMute.Checked;
            if (_voicePathB != null && _voicePathB.IsRunning) { _voicePathB.MuteInput = muted; return true; }
            AudioDev pcIn = SelectedAudioDev(_cmbAudioPcIn);
            if (pcIn == null)
            {
                _log.Add(LogSource.Voice, "电脑麦克风未选择，无法建立上行音频");
                return false;
            }
            if (!EnsureUplinkForward(9123))
            {
                _log.Add(LogSource.Voice, "上行音频未启动：ADB forward 失败");
                return false;
            }
            string err;
            _voicePathB = new VoiceAudioPath();
            if (!_voicePathB.StartTcp(pcIn.Index, 9123, out err))
            {
                _log.Add(LogSource.Voice, "上行 TCP 打开失败（我的麦克风→ADB 9123）: " + err + "；电脑麦克风=" + pcIn.Name);
                try { _voicePathB.Dispose(); } catch { }
                _voicePathB = null;
                return false;
            }
            _voicePathB.MuteInput = muted;
            _log.Add(LogSource.Voice, "上行已打开：电脑麦克风(" + pcIn.Name + ") → ADB TCP 9123（UAC 已停用）" + (muted ? " [静音]" : ""));
            return true;
        }

        private bool StartVoiceAudio()
        {
            bool aRunning = _voicePathA != null && _voicePathA.IsRunning;
            bool bRunning = _voicePathB != null && _voicePathB.IsRunning;
            if (aRunning)
            {
                // Keep the downlink/host UAC capture stream alive across calls;
                // only the uplink path is opened per call.
                if (_chkAudioMute != null && _chkAudioMute.Checked)
                {
                    if (bRunning) { _voicePathB.MuteInput = true; return true; }
                    // Keep the module UAC capture stream open even when muted; only
                    // the captured samples are zeroed.  Closing this stream can make
                    // the module bridge lose the call downlink.
                    StartVoicePathB();
                    return true;
                }
                if (bRunning) { _voicePathB.MuteInput = false; return true; }
                if (StartVoicePathB())
                {
                    SetAudioHint("电脑音频已接通（双向）。\r\n模块 CVP → ADB TCP 9124 → 电脑扬声器；电脑麦克风 → ADB TCP 上行。\r\n模块语音桥当前只绑定本通电话；下一通需重启模块。");
                    return true;
                }
                SetAudioHint("下行音频保持接通，但上行音频打开失败。\r\n请检查电脑麦克风是否被占用，或点“刷新音频设备”后重试。");
                return false;
            }
            if (_cmbAudioPcOut == null || _cmbAudioPcIn == null) return false;
            // Re-read the list immediately before opening: plugging in a headset
            // changes the waveOut ids.
            RefreshAudioDevices();
            AudioDev pcOut = SelectedAudioDev(_cmbAudioPcOut);
            if (pcOut == null)
            {
                _log.Add(LogSource.Voice, "电脑扬声器未选择，无法建立下行音频");
                SetAudioHint("没有选择电脑扬声器。请点“刷新音频设备”。");
                return false;
            }
            string err;
            _voicePathA = new VoiceAudioPath();
            if (!_voicePathA.StartTcpDownlink(pcOut.Index, 9124, out err))
            {
                _log.Add(LogSource.Voice, "下行 TCP 打开失败（ADB 9124→电脑扬声器）: " + err + "；电脑扬声器=" + pcOut.Name);
                try { _voicePathA.Dispose(); } catch { }
                _voicePathA = null;
                SetAudioHint("下行音频打开失败：" + err);
                return false;
            }
            _log.Add(LogSource.Voice, "下行已打开：模块 CVP(8k) → ADB TCP 9124 → 电脑扬声器(" + pcOut.Name + ")（UAC 声卡不再使用）");
            bool bOk = StartVoicePathB();
            if (_chkAudioMute != null && _chkAudioMute.Checked)
                _log.Add(LogSource.Voice, "已静音上行（不发送电脑麦克风声音）");
            if (_chkAudioMute != null && _chkAudioMute.Checked)
                SetAudioHint("电脑音频已接通（上行静音）。\r\n模块 CVP → ADB TCP 9124 → 电脑扬声器。\r\n模块语音桥当前只绑定本通电话；下一通需重启模块。");
            else if (bOk)
                SetAudioHint("电脑音频已接通（双向）。\r\n模块 CVP → ADB TCP 9124 → 电脑扬声器；电脑麦克风 → ADB TCP 上行。\r\n模块语音桥当前只绑定本通电话；下一通需重启模块。");
            else
                SetAudioHint("下行音频已接通（模块麦克风 → 电脑扬声器），但上行音频打开失败。\r\n请检查电脑麦克风是否被占用，或点“刷新音频设备”后重试。");
            return bOk || (_chkAudioMute != null && _chkAudioMute.Checked);
        }

        private void StopVoiceUplink()
        {
            if (_voicePathB == null) return;
            try { _voicePathB.Stop(); } catch { }
            try { _voicePathB.Dispose(); } catch { }
            _voicePathB = null;
            _log.Add(LogSource.Voice, "上行已停止（保留下行 TCP 通路）");
        }

        private void StopVoiceAudio()
        {
            bool had = _voicePathA != null || _voicePathB != null;
            if (_voicePathA != null) { try { _voicePathA.Stop(); } catch { } try { _voicePathA.Dispose(); } catch { } _voicePathA = null; }
            if (_voicePathB != null) { try { _voicePathB.Stop(); } catch { } try { _voicePathB.Dispose(); } catch { } _voicePathB = null; }
            if (had) SetAudioHint("电脑音频已停止。\r\n模块语音桥保持常驻；当前只绑定本通电话，下一通需重启模块。");
        }

        private void ApplyVoiceMute()
        {
            if (_chkAudioMute == null) return;
            bool runningA = _voicePathA != null && _voicePathA.IsRunning;
            if (!runningA) return;
            bool muted = _chkAudioMute.Checked;
            if (_voicePathB != null) _voicePathB.MuteInput = muted;
            if (_voicePathB == null || !_voicePathB.IsRunning)
            {
                // Open/retain the UAC uplink stream even while muted; zeroing the
                // samples is enough to mute, and keeping the stream open keeps the
                // module voice bridge's downlink alive.
                StartVoicePathB();
            }
            if (muted)
            {
                _log.Add(LogSource.Voice, "上行已静音（ADB TCP 上行为静音样本）");
                SetAudioHint("电脑音频已接通（上行静音）。\r\n模块 CVP → ADB TCP 9124 → 电脑扬声器。");
            }
            else
            {
                if (StartVoicePathB()) { _log.Add(LogSource.Voice, "上行已恢复：电脑麦克风 → ADB TCP 上行"); SetAudioHint("电脑音频已接通（双向）。\r\n模块 CVP → ADB TCP 9124 → 电脑扬声器；电脑麦克风 → ADB TCP 上行。"); }
            }
        }

        private void TestVoiceAudio()
        {
            StartVoiceAudio();
            _log.Add(LogSource.Voice, "音频测试 4 秒……");
            RunLater(4000, delegate { StopVoiceUplink(); _log.Add(LogSource.Voice, "音频测试结束（下行通路保留）"); });
        }

        private string FindAdbPath()
        {
            try
            {
                string baseDir = AppDomain.CurrentDomain.BaseDirectory;
                string[] cand = new string[]
                {
                    Path.Combine(baseDir, "platform-tools", "adb.exe"),
                    Path.Combine(baseDir, "adb.exe"),
                    Path.Combine(baseDir, "tools", "adb.exe")
                };
                foreach (string p in cand) if (File.Exists(p)) return p;
                string path = Environment.GetEnvironmentVariable("PATH") ?? "";
                foreach (string d in path.Split(';'))
                {
                    string dir = (d ?? "").Trim().Trim('"');
                    if (dir.Length == 0) continue;
                    string p = Path.Combine(dir, "adb.exe");
                    if (File.Exists(p)) return p;
                }
            }
            catch { }
            return null;
        }

        private string RunToolCapture(string file, string args, int timeoutMs, out int exitCode)
        {
            exitCode = -1;
            try
            {
                var psi = new ProcessStartInfo(file, args)
                {
                    UseShellExecute = false, CreateNoWindow = true,
                    RedirectStandardOutput = true, RedirectStandardError = true,
                    WorkingDirectory = Path.GetDirectoryName(file)
                };
                using (var p = Process.Start(psi))
                {
                    string o = p.StandardOutput.ReadToEnd();
                    string e = p.StandardError.ReadToEnd();
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } }
                    else exitCode = p.ExitCode;
                    return ((o ?? "") + ((e ?? "").Length > 0 ? "\r\n" + e : "")).Trim();
                }
            }
            catch (Exception ex) { return "ERROR: " + ex.Message; }
        }

        private void InstallVoiceBridge()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            string vdir = Path.Combine(baseDir, "voice");
            string bin = Path.Combine(vdir, "vogt_voice");
            string s1 = Path.Combine(vdir, "voice_start.sh");
            string s2 = Path.Combine(vdir, "voice_stop.sh");
            if (!File.Exists(bin) || !File.Exists(s1) || !File.Exists(s2))
            {
                _log.Add(LogSource.Voice, "找不到语音桥文件（voice\\vogt_voice、voice_start.sh、voice_stop.sh）");
                SetAudioHint("找不到语音桥安装文件。请确认程序目录下有 voice 文件夹（发布包应包含）。");
                return;
            }
            string adb = FindAdbPath();
            if (adb == null)
            {
                _log.Add(LogSource.Voice, "找不到 adb.exe（程序目录 platform-tools 或 PATH）");
                SetAudioHint("找不到 adb.exe。\r\n请把 platform-tools 文件夹放在程序目录，或在系统 PATH 中安装 adb 后重试。");
                return;
            }
            int ec;
            string devOut = RunToolCapture(adb, "devices", 8000, out ec);
            string serial = null;
            foreach (string raw in (devOut ?? "").Replace("\r", "").Split('\n'))
            {
                string line = raw.Trim();
                Match m = Regex.Match(line, @"^(\S+)\s+device$");
                if (m.Success) { serial = m.Groups[1].Value; break; }
            }
            if (serial == null)
            {
                _log.Add(LogSource.Voice, "安装语音桥：未发现 ADB 设备。请先在“设备”页点击“打开 ADB”，并确认 ADB 驱动已安装/已授权。");
                SetAudioHint("未发现 ADB 设备，无法安装语音桥。\r\n请先在“设备”页点击“打开 ADB”（会重新枚举 USB），等本工具/系统识别 ADB 后再试。\r\n" + TrimText(devOut));
                return;
            }
            _log.Add(LogSource.Voice, "安装语音桥：发现 ADB 设备 " + serial);
            string newPath = "\"" + bin + "\"";
            string p1 = RunToolCapture(adb, "-s " + serial + " push " + newPath + " /data/vogt_voice", 20000, out ec);
            bool ok = ec == 0;
            string p2 = ok ? RunToolCapture(adb, "-s " + serial + " push \"" + s1 + "\" /data/voice_start.sh", 12000, out ec) : "";
            ok = ok && ec == 0;
            string p3 = ok ? RunToolCapture(adb, "-s " + serial + " push \"" + s2 + "\" /data/voice_stop.sh", 12000, out ec) : "";
            ok = ok && ec == 0;
            string p4 = ok ? RunToolCapture(adb, "-s " + serial + " shell chmod 755 /data/vogt_voice /data/voice_start.sh /data/voice_stop.sh", 8000, out ec) : "";
            ok = ok && ec == 0;
            int pidEc;
            string pidOut = RunToolCapture(adb, "-s " + serial + " shell pidof vogt_voice", 5000, out pidEc);
            bool running = !string.IsNullOrEmpty(pidOut) && pidOut.IndexOf("ERROR:", StringComparison.Ordinal) < 0;
            _log.Add(LogSource.Voice, "安装语音桥：" + (ok ? "成功" : "失败") + "。" + TrimText(p1 + " " + p2 + " " + p3 + " " + p4));
            if (ok)
            {
                SetAudioHint("语音桥已推送到模块 /data。\r\n" + (running ? "模块语音桥当前正在运行，新文件要等重启模块后才会生效。" : "请在通话接通后启动（自动模式会自动启动）；当前只绑定本通电话，下一通需重启模块。"));
                _log.Add(LogSource.Voice, running ? "语音桥文件已更新；模块重启后生效" : "语音桥文件已安装完成");
            }
            else
            {
                SetAudioHint("语音桥安装失败，请查看底部日志。\r\n请确认“设备”页已打开 ADB、驱动正常、且模块 /data 有足够空间。");
            }
        }

        private void StartModuleBridge()
        {
            if (_at == null || !_at.IsOpen)
            {
                _log.Add(LogSource.Voice, "串口未连接，无法启动模块语音桥");
                return;
            }
            if (!HasActiveVoiceCall())
            {
                _log.Add(LogSource.Voice, "当前没有已接通的电话：模块语音桥需在通话接通后启动");
                SetAudioHint("当前没有已接通的电话。\r\n请先拨打或接听，等通话接通后再启动语音桥；自动模式下会自行启动。");
                return;
            }
            // The module bridge needs the Windows UAC2 playback stream to be
            // open when its IVPCM RX path starts; open/repair the computer audio
            // first, then launch the bridge.
            if (!StartVoiceAudio() && !IsVoiceAudioRunning())
            {
                _log.Add(LogSource.Voice, "电脑音频未就绪，暂不启动模块语音桥");
                return;
            }
            string r = _at.Send("AT+SYSCMD=sh /data/voice_start.sh", 1800, true);
            _log.Add(LogSource.Voice, "已发送启动模块语音桥（需在通话中使用；已运行时复用，但语音只绑定启动它的那一通）");
            SetAudioHint("模块语音桥启动命令已发送。\r\n若模块首次启动语音桥，请等 1~2 秒后再拨号/接听；当前只绑定本通电话，下一通需重启模块。\r\n" + (r.IndexOf("ERROR", StringComparison.Ordinal) >= 0 ? "AT 返回 ERROR，请检查 /data/voice_start.sh 是否存在。" : ""));
        }

        private void StopModuleBridge()
        {
            StopVoiceAudio();
            if (_at == null || !_at.IsOpen)
            {
                _log.Add(LogSource.Voice, "串口未连接，无法停止模块语音桥");
                return;
            }
            _at.Send("AT+SYSCMD=sh /data/voice_stop.sh", 1200, true);
            _log.Add(LogSource.Voice, "已发送停止模块语音桥命令");
            SetAudioHint("模块语音桥已停止，电脑音频已关闭。");
        }

        private bool HasActiveVoiceCall()
        {
            if (_at == null || !_at.IsOpen || _at.Busy) return false;
            string r = _at.Send("AT+CLCC", 900, false);
            foreach (string raw in r.Replace("\r", "").Split('\n'))
            {
                Match m = Regex.Match(raw, @"\+CLCC:\s*(\d+),(\d+),(\d+),(\d+),(\d+),""([^""]*)"",(\d+)");
                if (!m.Success) continue;
                int stat = int.Parse(m.Groups[3].Value);
                string num = m.Groups[6].Value;
                // The module firmware drops the number after a call is connected
                // (empty-number +CLCC entries).  Once we have a real active call,
                // an empty-number connected entry must keep it alive; otherwise
                // the app falsely ends the call and stops the uplink mid-call.
                // Empty entries before any real call remain ignored as phantoms.
                if (stat == 0 && (num.Length > 0 || _voiceCallActive)) return true;
            }
            return false;
        }

        private void VoiceAutoTick()
        {
            if (_at == null || !_at.IsOpen || _at.Busy) return;
            if (_chkAudioAuto == null) return;
            if (!_chkAudioAuto.Checked && !(_chkAutoReboot != null && _chkAutoReboot.Checked) && !_voiceCallActive && !IsVoiceAudioRunning()) return;

            bool active = HasActiveVoiceCall();
            if (active == _voiceCallActive) return;
            _voiceCallActive = active;
            if (active)
            {
                _autoRebootArm = true;
                _log.Add(LogSource.Voice, "检测到通话已接通");
                if (_chkAudioAuto.Checked)
                {
                    // Open the host UAC2 audio path BEFORE launching the module
                    // voice bridge.  The IVPCM RX downlink only arms when the
                    // UAC playback stream is already open while the bridge
                    // starts; otherwise calls connect but there is no remote audio.
                    if (StartVoiceAudio())
                    {
                        if (_at.IsOpen && !_at.Busy)
                            _at.Send("AT+SYSCMD=sh /data/voice_start.sh", 1800, true);
                        if (_chkAudioMute != null && _chkAudioMute.Checked)
                            SetAudioHint("通话中：模块语音桥保持运行，电脑音频已接通（上行静音）。\r\n模块 CVP → ADB TCP 9124 → 电脑扬声器。\r\n当前语音桥只绑定本通电话；下一通需重启模块。");
                        else
                            SetAudioHint("通话中：模块语音桥保持运行，电脑音频已接通（双向）。\r\n模块 CVP → ADB TCP 9124 → 电脑扬声器；电脑麦克风 → ADB TCP 上行。\r\n当前语音桥只绑定本通电话；下一通需重启模块。");
                    }
                }
                else
                {
                    SetAudioHint("通话中（自动音频未启用）。可点“接通音频”；语音桥需已在运行或点“启动语音桥”。");
                }
                RunLater(500, delegate { if (_at != null && _at.IsOpen && !_at.Busy) UpdateCallState(); });
            }
            else
            {
                StopVoiceUplink();
                _log.Add(LogSource.Voice, "通话结束，上行已停止；下行 TCP 通路保持，模块语音桥常驻");
                SetAudioHint("通话结束，上行已停止；下行通路保持、模块语音桥常驻。\r\n注意：当前语音桥只绑定本通电话，下一通需先重启模块；请勿关闭工具箱窗口。");
                ScheduleAutoRebootAfterCall();
            }
        }

        private void ScheduleAutoRebootAfterCall()
        {
            if (!_autoRebootArm) return;
            if (_chkAutoReboot == null || !_chkAutoReboot.Checked)
            {
                _autoRebootArm = false;
                return;
            }
            if (_autoRebootPending) return;
            _autoRebootArm = false;
            _autoRebootPending = true;
            _log.Add(LogSource.Voice, "通话结束；已启用“通话后自动重启模块”，1.5 秒后自动重启并切回物理 SIM");
            SetAudioHint("通话结束，正在准备自动重启模块并切回物理 SIM…\r\n请等重连和 SIM 注册完成后再拨下一通。");
            RunLater(1500, delegate
            {
                if (_chkAutoReboot == null || !_chkAutoReboot.Checked)
                {
                    _autoRebootPending = false;
                    return;
                }
                PerformAutoRebootAfterCall();
            });
        }

        private void PerformAutoRebootAfterCall()
        {
            if (_at == null || !_at.IsOpen)
            {
                _autoRebootPending = false;
                _log.Add(LogSource.Voice, "自动重启模块失败：串口未连接");
                return;
            }
            if (_at.Busy)
            {
                RunLater(500, PerformAutoRebootAfterCall);
                return;
            }
            _autoRebootArm = false;
            try { StopVoiceAudio(); } catch { }
            _voiceCallActive = false;
            _log.Add(LogSource.Voice, "自动重启模块（AT+CFUN=1,1），随后自动切回物理 SIM0");
            SetAudioHint("模块正在自动重启并切回物理 SIM0。\r\n约需 40~60 秒；重连并注册 46000 后即可拨下一通（下一通为重启后首通）。");
            _at.Send("AT+CFUN=1,1", 2000, true);
            ReconnectAfterReenum(5000, true);
        }

        // ============================================================
        //  net diag
        // ============================================================
        private void RefreshNetDiag()
        {
            if (!_at.IsOpen) { _txtNet.Text = "未连接"; return; }
            _txtNet.Text = "正在读取 AT+GTCCINFO? ...";
            Application.DoEvents();
            string text = DiagOps.ReadNet(_at);
            _txtNet.Text = text;
        }

        // ============================================================
        //  connection
        // ============================================================
        private void StartData()
        {
            if (!_at.IsOpen) { _log.Add(LogSource.Net, "串口未连接"); return; }
            string apn = (_txtApn.Text ?? "").Trim();
            int cid = (int)_numCid.Value;
            _log.Add(LogSource.Net, "== 启动上网: APN=" + apn + " CID=" + cid + " ==");
            _at.Send("AT+CGDCONT=" + cid + ",\"IP\",\"" + apn + "\"", 1500, true);
            _at.Send("AT+CGACT=1," + cid, 2500, true);
            Thread.Sleep(500);
            _at.Send("AT+GTRNDIS=0," + cid, 1500, true);
            Thread.Sleep(300);
            _at.Send("AT+GTRNDIS=1," + cid, 3000, true);
            Thread.Sleep(600);
            NetStatus();
            _log.Add(LogSource.Net, "上网命令已发送。若网卡 IP 仍为 169.254.*，稍等几秒再点“刷新IP / 刷新网卡”。");
        }

        private void StopData()
        {
            if (!_at.IsOpen) { _log.Add(LogSource.Net, "串口未连接"); return; }
            int cid = (int)_numCid.Value;
            _log.Add(LogSource.Net, "== 断开上网 ==");
            _at.Send("AT+GTRNDIS=0," + cid, 1500, true);
            _at.Send("AT+CGACT=0," + cid, 1500, true);
            RefreshNics();
        }

        private void NetStatus()
        {
            if (!_at.IsOpen) { _log.Add(LogSource.Net, "串口未连接"); return; }
            string r1 = _at.Send("AT+GTUSBMODE?", 1200, true);
            string r2 = _at.Send("AT+GTRNDIS?", 1500, true);
            _at.Send("AT+CGACT?", 1500, true);
            _at.Send("AT+CGPADDR=1", 1500, true);
            _at.Send("AT+CEREG?", 1200, true);
            _at.Send("AT+CSQ", 1200, true);
            string mode = DeviceOps.Val(r1, @"\+GTUSBMODE:\s*(\d+)");
            string st, ip;
            DeviceOps.ParseGtr(r2, out st, out ip);
            _lblNetState.Text = "数据：GTRNDIS=" + st + (ip.Length > 0 ? "  IP=" + ip : "") + "  |  USB模式=" + (mode.Length > 0 ? mode : "?");
            _lblNetState.ForeColor = (st == "1") ? Color.ForestGreen : Color.DarkOrange;
            RefreshNics();
        }

        private void RefreshNics()
        {
            var sb = new StringBuilder();
            string pickName = null, pickDesc = null, pickIp = null;
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                    string ip4 = "";
                    try
                    {
                        foreach (var ua in ni.GetIPProperties().UnicastAddresses)
                        {
                            if (ua.Address.AddressFamily == AddressFamily.InterNetwork) { ip4 = ua.Address.ToString(); break; }
                        }
                    }
                    catch { }
                    string desc = ni.Description ?? "";
                    string nm = ni.Name ?? "";
                    sb.AppendLine(nm + " | " + desc + " | " + ni.OperationalStatus + " | " + ip4);
                    bool cand = (desc.IndexOf("Baiwang", StringComparison.OrdinalIgnoreCase) >= 0) ||
                                (desc.IndexOf("NDIS", StringComparison.OrdinalIgnoreCase) >= 0) ||
                                (desc.IndexOf("ECM", StringComparison.OrdinalIgnoreCase) >= 0) ||
                                (desc.IndexOf("Remote", StringComparison.OrdinalIgnoreCase) >= 0) ||
                                (desc.IndexOf("USB", StringComparison.OrdinalIgnoreCase) >= 0) ||
                                (desc.IndexOf("RNDIS", StringComparison.OrdinalIgnoreCase) >= 0);
                    if (cand)
                    {
                        bool curBad = pickIp == null || pickIp.Length == 0 || pickIp.StartsWith("169.254");
                        bool newGood = ip4.Length > 0 && !ip4.StartsWith("169.254");
                        if (pickName == null || (curBad && newGood))
                        {
                            pickName = nm; pickDesc = desc; pickIp = ip4;
                        }
                    }
                }
            }
            catch (Exception ex) { sb.AppendLine("枚举网卡失败: " + ex.Message); }
            _txtNics.Text = sb.ToString();
            if (pickName != null)
            {
                _lblAdapter.Text = "网卡：" + pickName + " | " + pickDesc + " | IP=" + (pickIp != null && pickIp.Length > 0 ? pickIp : "无");
                _lblAdapter.ForeColor = (pickIp != null && pickIp.Length > 0 && !pickIp.StartsWith("169.254")) ? Color.ForestGreen : Color.DarkOrange;
            }
            else
            {
                _lblAdapter.Text = "网卡：未找到 Baiwang/NDIS/ECM 适配器";
                _lblAdapter.ForeColor = Color.Firebrick;
            }
        }

        private void RunProcess(string file, string args, bool hidden)
        {
            Task.Run(delegate
            {
                try
                {
                    var psi = new ProcessStartInfo(file, args) { UseShellExecute = false, CreateNoWindow = hidden, RedirectStandardOutput = true, RedirectStandardError = true };
                    using (var p = Process.Start(psi))
                    {
                        string o = p.StandardOutput.ReadToEnd();
                        string er = p.StandardError.ReadToEnd();
                        p.WaitForExit(15000);
                        _log.Add(LogSource.Net, "[" + file + " " + args + "]\r\n" + TrimText(o) + (er.Length > 0 ? "\r\n" + TrimText(er) : ""));
                    }
                }
                catch (Exception ex) { _log.Add(LogSource.Net, "运行失败: " + ex.Message); }
            });
        }

        private static string TrimText(string s)
        {
            s = (s ?? "").Trim();
            if (s.Length > 1500) s = s.Substring(0, 1500) + " ...";
            return s;
        }

        // ============================================================
        //  serial page
        // ============================================================
        private void RefreshSerialList()
        {
            var sb = new StringBuilder();
            sb.AppendLine("=== 串口（COM） ===");
            var ports = AtLink.ListPorts();
            foreach (var pd in ports)
            {
                sb.AppendLine(pd.Port + "  |  " + pd.Kind + "  |  " + pd.Interface + "  |  " + pd.Name);
                sb.AppendLine("        PNP: " + pd.PnpId);
            }
            sb.AppendLine();
            sb.AppendLine("=== 模块 USB 接口（VID_2CA3） ===");
            foreach (string s in AtLink.ListModuleInterfaces()) sb.AppendLine(s);
            sb.AppendLine();
            sb.AppendLine("当前 AT 口候选: " + (AtLink.FindAtPort() ?? "未找到"));
            sb.AppendLine("当前工具连接: " + (_at.IsOpen ? _at.PortName : "未连接"));
            _txtSerial.Text = sb.ToString();
        }

        // ============================================================
        //  self test (headless)
        // ============================================================
        public static void RunSelfTest(string outFile)
        {
            var sb = new StringBuilder();
            try
            {
                var log = new LogHub();
                var at = new AtLink(log);
                string p = AtLink.FindAtPort();
                sb.AppendLine("AT port: " + (p ?? "(none)"));
                if (p != null && at.Open(p))
                {
                    var snap = DeviceOps.ReadAll(at);
                    sb.AppendLine(snap.RenderDeviceText());
                    sb.AppendLine("STATUS: " + snap.RenderStatus());
                    sb.AppendLine();
                    sb.AppendLine(DiagOps.ReadNet(at));
                    sb.AppendLine();
                    sb.AppendLine("=== AT log ===");
                    foreach (var e in log.Snapshot()) sb.AppendLine("[" + SrcShort(e.Source) + "] " + e.Text);
                    at.Close();
                }
                else sb.AppendLine("open failed");
            }
            catch (Exception ex) { sb.AppendLine("selftest error: " + ex.ToString()); }
            try { File.WriteAllText(outFile, sb.ToString(), Encoding.UTF8); } catch { }
        }

        [STAThread]
        public static void Main(string[] args)
        {
            if (args != null && args.Length > 0 && args[0] == "--selftest")
            {
                RunSelfTest(args.Length > 1 ? args[1] : "selftest.txt");
                return;
            }
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            try
            {
                Application.Run(new MainForm());
            }
            catch (Exception ex)
            {
                MessageBox.Show("VoGT+ Toolbox 启动失败:\n" + ex.ToString(), "VoGT+ Toolbox", MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }
    }
}


