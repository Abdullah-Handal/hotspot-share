// Required Notice: Copyright 2026 Abdullah Handal (https://github.com/Abdullah-Handal/hotspot-share)
// PolyForm Noncommercial License 1.0.0, see LICENSE.md and NOTICE.md
using System;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;

// Raises the TTL of packets arriving on the upstream adapter, so Windows can pass them on to hotspot clients.
public sealed class TtlFix : IDisposable
{
    const int AddrSize = 80, MaxBatch = 64, BufSize = 1 << 20;
    const byte NewTtl = 64;
    const ulong DropFlag = 2;
    static readonly IntPtr Invalid = new IntPtr(-1);

    [DllImport("WinDivert.dll", SetLastError = true, CharSet = CharSet.Ansi)]
    static extern IntPtr WinDivertOpen(string filter, int layer, short priority, ulong flags);
    [DllImport("WinDivert.dll", SetLastError = true)]
    static extern bool WinDivertRecvEx(IntPtr h, byte[] buf, uint len, out uint recvLen, ulong flags, byte[] addr, ref uint addrLen, IntPtr ov);
    [DllImport("WinDivert.dll", SetLastError = true)]
    static extern bool WinDivertSendEx(IntPtr h, byte[] buf, uint len, out uint sendLen, ulong flags, byte[] addr, uint addrLen, IntPtr ov);
    [DllImport("WinDivert.dll", SetLastError = true)]
    static extern bool WinDivertShutdown(IntPtr h, int how);
    [DllImport("WinDivert.dll", SetLastError = true)]
    static extern bool WinDivertClose(IntPtr h);

    readonly IntPtr handle, quiet;
    readonly Thread worker;
    long packets, sendErrors;
    public readonly int IfIndex;
    public bool Running { get { return worker.IsAlive; } }
    public long Packets { get { return Interlocked.Read(ref packets); } }
    public long SendErrors { get { return Interlocked.Read(ref sendErrors); } }

    public TtlFix(int upstreamIfIndex)
    {
        IfIndex = upstreamIfIndex;
        string filter = "inbound and !loopback and !impostor and ip.TTL < 5 and ip.DstAddr < 224.0.0.0 and ifIdx == " + upstreamIfIndex;
        Driver.Load();
        handle = Open(filter, 0);
        // Windows NAT also sees the untouched TTL=1 twin of every packet, drops it, and would tell each server "expired".
        try { quiet = Open("outbound and icmp.Type == 11 and ifIdx == " + upstreamIfIndex, DropFlag); }
        catch { WinDivertClose(handle); throw; }
        worker = new Thread(Loop);
        worker.IsBackground = true;
        worker.Priority = ThreadPriority.AboveNormal;
        worker.Start();
    }

    static IntPtr Open(string filter, ulong flags)
    {
        IntPtr h = WinDivertOpen(filter, 0, 0, flags);
        if (h != Invalid) return h;
        int code = Marshal.GetLastWin32Error();
        throw new HotspotException(code == 577 || code == 1275 || code == 225
            ? "Windows or the antivirus blocked the sharing driver (WinDivert). Allow it, then try again"
            : "The sharing driver did not start: " + new Win32Exception(code).Message);
    }

    void Loop()
    {
        byte[] buf = new byte[BufSize], addr = new byte[AddrSize * MaxBatch];
        while (true)
        {
            uint got, sent, addrLen = (uint)addr.Length;
            if (!WinDivertRecvEx(handle, buf, BufSize, out got, 0, addr, ref addrLen, IntPtr.Zero)) return;
            Interlocked.Add(ref packets, Raise(buf, (int)got));
            if (!WinDivertSendEx(handle, buf, got, out sent, 0, addr, addrLen, IntPtr.Zero)) Interlocked.Increment(ref sendErrors);
        }
    }

    // Packets lie back to back in the buffer. Returns how many were changed.
    public static int Raise(byte[] b, int len)
    {
        int n = 0, p = 0;
        while (p + 20 <= len && b[p] >> 4 == 4)
        {
            int header = (b[p] & 15) * 4, total = b[p + 2] << 8 | b[p + 3];
            if (header < 20 || total < header || p + total > len) break;
            b[p + 8] = NewTtl;
            b[p + 10] = b[p + 11] = 0;
            uint sum = 0;
            for (int i = 0; i < header; i += 2) sum += (uint)(b[p + i] << 8 | b[p + i + 1]);
            while (sum >> 16 != 0) sum = (sum & 0xffff) + (sum >> 16);
            sum = ~sum;
            b[p + 10] = (byte)(sum >> 8); b[p + 11] = (byte)sum;
            p += total; n++;
        }
        return n;
    }

    public void Dispose()
    {
        WinDivertShutdown(handle, 1);   // stop taking packets, let the queued ones through
        worker.Join(2000);
        WinDivertClose(handle);
        WinDivertClose(quiet);
    }
}
