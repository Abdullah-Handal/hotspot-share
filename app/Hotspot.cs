// Required Notice: Copyright 2026 Abdullah Handal (https://github.com/Abdullah-Handal/hotspot-share)
// PolyForm Noncommercial License 1.0.0, see LICENSE.md and NOTICE.md
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Management;
using System.Net.NetworkInformation;
using System.ServiceProcess;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Win32;
using Windows.Foundation;
using Windows.Networking;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

public sealed class HotspotException : Exception { public HotspotException(string m) : base(m) { } }

public sealed class Device { public string Mac, Name, Ip; }

public sealed class ShareState
{
    public List<Device> Devices = new List<Device>();
    public string Upstream;      // network the laptop is on, null when it is on none
    public bool Internet, IsOn;
    public bool Wanted;          // switched on by the user; stays true while a Wi-Fi drop has it down
    public int Clients;
    public string Note;          // something the user should know right now, null when all is well
}

public sealed class WifiSettings { public string Name, Password; public bool FiveGhz, No5Ghz; }

// The Windows mobile hotspot plus the TTL fix, turned on and off together.
// Every Windows network call runs on a background thread, one at a time: once a background thread has used
// NetworkInformation, the same call on the window's thread returns null ("no internet") although there is internet.
public sealed class Hotspot
{
    const string Key = @"HKEY_LOCAL_MACHINE\SOFTWARE\HotspotShare", HeldValue = "TimeoutHeld";
    const string Helping = "Windows turned the hotspot off. Turning it on again";
    public const string NoInternet = "This laptop has no internet to share. Connect it to Wi-Fi first";

    readonly SemaphoreSlim gate = new SemaphoreSlim(1);
    NetworkOperatorTetheringManager manager;
    string managerFor;
    Guid shared;                 // the adapter a running hotspot shares, empty while it is off
    TtlFix fix;
    bool wanted;                 // the user wants it on, even if a Wi-Fi drop took it down
    string stopped;              // why it went off without the user, kept until it is on again or they press the button
    DateTime lastOffline = DateTime.MinValue, nextTry = DateTime.MinValue, lostSince = DateTime.MaxValue, onSince;
    bool helping;                // switched off from outside, being turned on again
    DateTime helped = DateTime.MinValue;   // the last time that happened
    int clients;                 // at the last look

    public static string Check(string name, string password)
    {
        if (name.Trim().Length == 0) return "Type a Wi-Fi name";
        if (Encoding.UTF8.GetByteCount(name) > 32) return "The Wi-Fi name is too long. Use up to 32 English letters or 16 Arabic letters";
        if (password.Length < 8 || password.Length > 63) return "The password needs 8 to 63 characters";
        if (password.Any(c => c < 32 || c > 126)) return "The password can only use English letters, numbers and symbols";
        return null;
    }

    public Task<ShareState> RefreshAsync() { return Run(Refresh); }
    public Task<ShareState> StartAsync(WifiSettings s) { return Run(async () => { await Start(s); return await Refresh(); }); }
    public Task<ShareState> StopAsync() { return Run(async () => { await Stop(); return await Refresh(); }); }

    // null while Windows has no network to hang the hotspot on
    public Task<WifiSettings> ReadSettingsAsync()
    {
        return Run(() =>
        {
            Find();
            if (manager == null) return Task.FromResult<WifiSettings>(null);
            var c = manager.GetCurrentAccessPointConfiguration();
            return Task.FromResult(new WifiSettings { Name = c.Ssid, Password = c.Passphrase, FiveGhz = c.Band == TetheringWiFiBand.FiveGigahertz, No5Ghz = !Can5Ghz(c) });
        });
    }

    static bool Can5Ghz(NetworkOperatorTetheringAccessPointConfiguration c)
    {
        try { return c.IsBandSupported(TetheringWiFiBand.FiveGigahertz); }
        catch (Exception) { return true; }   // Windows cannot tell: leave the choice open
    }

    async Task<T> Run<T>(Func<Task<T>> work)
    {
        await gate.WaitAsync().ConfigureAwait(false);
        try { return await Task.Run(work).ConfigureAwait(false); }
        finally { gate.Release(); }
    }

    // The network to share, null when there is none. A running hotspot stays with the one it was started on,
    // also when Windows comes to prefer another one (a VPN, a cable).
    ConnectionProfile Find()
    {
        ConnectionProfile p = NetworkInformation.GetInternetConnectionProfile();
        if (p == null || p.NetworkAdapter == null || shared != Guid.Empty && p.NetworkAdapter.NetworkAdapterId != shared)
            p = NetworkInformation.GetConnectionProfiles().FirstOrDefault(x => x.NetworkAdapter != null && x.GetNetworkConnectivityLevel() != NetworkConnectivityLevel.None
                && (shared == Guid.Empty || x.NetworkAdapter.NetworkAdapterId == shared));
        if (p == null)
        {
            // Any saved network can tell if the hotspot is on. Needed when the program is opened while the laptop is offline.
            var any = manager != null ? null : NetworkInformation.GetConnectionProfiles().FirstOrDefault(x => x.NetworkAdapter != null);
            if (any != null) manager = NetworkOperatorTetheringManager.CreateFromConnectionProfile(any);
            return null;
        }
        string id = p.NetworkAdapter.NetworkAdapterId + p.ProfileName;
        if (managerFor != id) { manager = NetworkOperatorTetheringManager.CreateFromConnectionProfile(p); managerFor = id; }
        return p;
    }

    async Task<ShareState> Refresh()
    {
        ConnectionProfile p = Find();
        var s = new ShareState { Upstream = p == null ? null : p.ProfileName };
        s.Internet = p != null && p.GetNetworkConnectivityLevel() == NetworkConnectivityLevel.InternetAccess;
        s.IsOn = IsOn();
        if (!s.Internet) { lastOffline = DateTime.UtcNow; helping = false; }
        if (p != null) lostSince = DateTime.MaxValue; else if (lostSince == DateTime.MaxValue) lostSince = DateTime.UtcNow;
        if (s.IsOn && DateTime.UtcNow - lostSince > TimeSpan.FromSeconds(4))
        {
            // Seen on a Realtek 8822CE: the card cannot rejoin its Wi-Fi while it runs the hotspot, so step aside until it has.
            wanted = true; nextTry = DateTime.MinValue;
            await Switch(false);
            s.IsOn = false;
            Log.Write("Paused, the laptop lost its Wi-Fi");
        }

        if (s.IsOn)
        {
            if (!wanted) { onSince = DateTime.UtcNow; Log.Write("Found already on"); HoldTimeout(); }
            wanted = true; stopped = null;
            if (p != null) TryFix(p, s);
            if (p == null) s.Note = "The laptop lost its Wi-Fi. Phones get internet again when it reconnects";
        }
        else if (wanted)
        {
            StopFix();
            string back = helping ? Helping : "The Wi-Fi is back. Turning the hotspot on again";
            if (DateTime.UtcNow - lastOffline > TimeSpan.FromSeconds(30))   // nothing dropped: Windows or somebody switched it off, or it does not start again
            {
                if (helping) Log.Write("Given up, it does not turn on again");
                else Log.Write("SWITCHED OFF FROM OUTSIDE after " + (int)(DateTime.UtcNow - onSince).TotalSeconds + " s, "
                    + (manager.GetCurrentAccessPointConfiguration().Band == TetheringWiFiBand.FiveGigahertz ? "5 GHz, " : "2.4 GHz, ")
                    + (clients == 1 ? "1 device" : clients + " devices") + " at the last look, state " + manager.TetheringOperationalState
                    + ", adapter " + string.Join("+", Adapters().Select(a => a.Value)));
                helping = !helping && DateTime.UtcNow - helped > TimeSpan.FromSeconds(60);   // once: off again within a minute means somebody wants it off
                if (helping) { helped = lastOffline = DateTime.UtcNow; s.Note = Helping; }   // the next look turns it on, the stop is still under way now
                else { wanted = false; ReleaseTimeout(); stopped = "The hotspot was turned off in Windows"; }
            }
            else if (s.Internet && DateTime.UtcNow >= nextTry)
            {
                nextTry = DateTime.UtcNow.AddSeconds(8); if (!helping) lastOffline = DateTime.UtcNow;
                try { await Switch(true); s.IsOn = true; onSince = DateTime.UtcNow; lastOffline = DateTime.MinValue; Log.Write(helping ? "On again" : "On again, the Wi-Fi is back"); helping = false; TryFix(p, s); }
                catch (Exception e) { if (!helping) lastOffline = DateTime.UtcNow; s.Note = back; Log.Write("Not on again yet: " + e.Message); }
            }
            else s.Note = s.Internet ? back
                : p != null ? "Connected, but Windows sees no internet yet. The hotspot turns on again when it does"
                : "The laptop lost its Wi-Fi. The hotspot turns on again when it reconnects";
        }
        else { StopFix(); ReleaseTimeout(); }
        s.Wanted = wanted;
        s.Note = s.Note ?? stopped;
        if (!s.IsOn) shared = Guid.Empty; else if (p != null) shared = p.NetworkAdapter.NetworkAdapterId;
        if (s.IsOn)
        {
            s.Clients = clients = (int)manager.ClientCount;
            foreach (var c in manager.GetTetheringClients())
            {
                var d = new Device { Mac = c.MacAddress.Replace('-', ':').ToUpperInvariant() };
                foreach (HostName h in c.HostNames)
                    if (h.Type == HostNameType.DomainName) d.Name = h.DisplayName.Replace(".mshome.net", "").TrimEnd('.');
                    else if (h.Type == HostNameType.Ipv4) d.Ip = h.DisplayName;
                s.Devices.Add(d);
            }
        }
        return s;
    }

    bool IsOn() { return manager != null && manager.TetheringOperationalState == TetheringOperationalState.On; }

    async Task Start(WifiSettings s)
    {
        stopped = null; helping = false; helped = DateTime.MinValue;
        ConnectionProfile p = Find();
        if (p == null) throw new HotspotException(NoInternet);
        var c = manager.GetCurrentAccessPointConfiguration();
        var band = s.FiveGhz ? TetheringWiFiBand.FiveGigahertz : TetheringWiFiBand.TwoPointFourGigahertz;
        if (c.Ssid != s.Name || c.Passphrase != s.Password || c.Band != band)
        {
            c.Ssid = s.Name; c.Passphrase = s.Password; c.Band = band;
            await Done(manager.ConfigureAccessPointAsync(c));
        }
        try { StartFix(p); await Switch(true); }
        catch { if (!IsOn()) StopFix(); throw; }
        wanted = true; onSince = DateTime.UtcNow;
        Log.Write("On");
        HoldTimeout();
    }

    async Task Stop()
    {
        wanted = false; stopped = null;
        if (manager != null && manager.TetheringOperationalState != TetheringOperationalState.Off) { await Switch(false); Log.Write("Off"); }
        StopFix(); ReleaseTimeout();
    }

    async Task Switch(bool on)
    {
        if (on) { RepairAdapter(); ForgetOldTimer(); }
        var r = await Done(on ? manager.StartTetheringAsync() : manager.StopTetheringAsync());
        if (on && r.Status == TetheringOperationStatus.WiFiDeviceOff && RepairAdapter()) r = await Done(manager.StartTetheringAsync());
        if (r.Status == TetheringOperationStatus.Success || IsOn() == on) return;
        switch (r.Status)
        {
            case TetheringOperationStatus.WiFiDeviceOff: throw new HotspotException("Windows could not start the hotspot adapter. Turn Wi-Fi off and on, or restart the laptop");
            case TetheringOperationStatus.OperationInProgress: throw new HotspotException("Windows is still busy with the hotspot. Try again in a few seconds");
            default: throw new HotspotException("Windows could not turn the hotspot " + (on ? "on" : "off") + " (" + r.Status + ")");
        }
    }

    // The hidden adapters that carry the hotspot: their id and the error code Windows gives them, 0 when all is well.
    static Dictionary<string, int> Adapters()
    {
        var all = new Dictionary<string, int>();
        try
        {
            using (var found = new ManagementObjectSearcher("SELECT PNPDeviceID,ConfigManagerErrorCode FROM Win32_PnPEntity WHERE PNPDeviceID LIKE '%VWIFIMP_WFD%'").Get())
                foreach (ManagementObject d in found) all[(string)d["PNPDeviceID"]] = Convert.ToInt32(d["ConfigManagerErrorCode"]);
        }
        catch (Exception) { }   // the repair is optional: when it cannot look, the start itself says what is wrong
        return all;
    }

    // Such an adapter can fail to start when the laptop wakes from sleep (seen on a Realtek 8822CE);
    // Windows then says "Wi-Fi is off". Restarting it leaves the laptop's own Wi-Fi connected. True if something was repaired.
    static bool RepairAdapter()
    {
        bool repaired = false;
        foreach (var d in Adapters().Where(a => a.Value != 0))
        {
            string verb = d.Value == 22 ? "/enable-device" : "/restart-device";   // 22: disabled
            var run = new ProcessStartInfo(System.IO.Path.Combine(Environment.SystemDirectory, "pnputil.exe"), verb + " \"" + d.Key + "\"") { UseShellExecute = false, CreateNoWindow = true };
            using (var p = Process.Start(run)) if (p.WaitForExit(15000) && p.ExitCode == 0) repaired = true;
        }
        if (repaired) Thread.Sleep(1000);   // Windows needs a moment to see it
        return repaired;
    }

    // When the laptop loses its Wi-Fi, Windows gives a running hotspot 20 more minutes. It forgets that only if the Wi-Fi returns while
    // the hotspot runs, and here it is off by then (see Refresh): the new hotspot would be switched off in the middle of its work.
    // A restart of Windows' hotspot service forgets it; Windows starts the service again by itself.
    void ForgetOldTimer()
    {
        if (manager.TetheringOperationalState != TetheringOperationalState.Off) return;
        try { using (var s = new ServiceController("icssvc")) { s.Stop(); s.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10)); } }
        catch (Exception) { }        // not running: nothing to forget. Any other reason must not block the start
        managerFor = null; Find();   // the old one belongs to the stopped service
    }

    // Windows switches an empty hotspot off after 5 minutes. That is held while sharing and noted in the registry,
    // so it is given back even if the program was killed.
    static void HoldTimeout()
    {
        if (!NetworkOperatorTetheringManager.IsNoConnectionsTimeoutEnabled()) return;
        Registry.SetValue(Key, HeldValue, 1);
        NetworkOperatorTetheringManager.DisableNoConnectionsTimeout();
    }

    static void ReleaseTimeout()
    {
        if (!(Registry.GetValue(Key, HeldValue, 0) is int) || (int)Registry.GetValue(Key, HeldValue, 0) == 0) return;
        NetworkOperatorTetheringManager.EnableNoConnectionsTimeout();
        Registry.SetValue(Key, HeldValue, 0);
    }

    // The hotspot stays on when the fix cannot run; the window says why.
    void TryFix(ConnectionProfile p, ShareState s)
    {
        try { StartFix(p); }
        catch (Exception e) { s.Note = e.Message; Log.Write("The TTL fix is not running: " + e.Message); }
    }

    void StartFix(ConnectionProfile p)
    {
        string id = p.NetworkAdapter.NetworkAdapterId.ToString("B");
        var nic = NetworkInterface.GetAllNetworkInterfaces().FirstOrDefault(n => n.Id.Equals(id, StringComparison.OrdinalIgnoreCase));
        if (nic == null) throw new HotspotException("Could not find the adapter this laptop gets internet from");
        int index = nic.GetIPProperties().GetIPv4Properties().Index;
        if (fix != null && fix.Running && fix.IfIndex == index) return;
        StopFix();
        fix = new TtlFix(index);
    }

    void StopFix() { if (fix != null) { fix.Dispose(); fix = null; } }

    // The framework's own AsTask() cannot be referenced by the compiler that ships with Windows.
    static Task Done(IAsyncAction a)
    {
        var t = new TaskCompletionSource<bool>();
        a.Completed = (op, status) => { if (status == AsyncStatus.Completed) t.TrySetResult(true); else t.TrySetException(op.ErrorCode ?? new OperationCanceledException()); };
        return InTime(t.Task);
    }

    static Task<T> Done<T>(IAsyncOperation<T> a)
    {
        var t = new TaskCompletionSource<T>();
        a.Completed = (op, status) => { if (status == AsyncStatus.Completed) t.TrySetResult(op.GetResults()); else t.TrySetException(op.ErrorCode ?? new OperationCanceledException()); };
        return InTime(t.Task);
    }

    static async Task<T> InTime<T>(Task<T> work)
    {
        if (await Task.WhenAny(work, Task.Delay(30000)) != work) throw new HotspotException("Windows did not answer in 30 seconds. Try again");
        return await work;
    }
}
