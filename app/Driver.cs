// Required Notice: Copyright 2026 Abdullah Handal (https://github.com/Abdullah-Handal/hotspot-share)
// PolyForm Noncommercial License 1.0.0, see LICENSE.md and NOTICE.md
using System;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;

// WinDivert travels inside the program. Windows needs its driver as a real file, so it is unpacked once to
// Program Files, where only an administrator can replace it, and compared with the built-in copy on every start.
static class Driver
{
    [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string path);
    static bool loaded;

    public static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "HotspotShare", "WinDivert-2.2.2"); } }

    public static void Load()
    {
        if (loaded) return;
        try
        {
            Directory.CreateDirectory(Folder);
            foreach (string name in new[] { "WinDivert.dll", "WinDivert64.sys", "LICENSE.txt" })
            {
                byte[] want = Resource(name);
                string path = Path.Combine(Folder, name);
                if (!File.Exists(path) || !File.ReadAllBytes(path).SequenceEqual(want)) File.WriteAllBytes(path, want);
            }
        }
        catch (Exception e) { throw new HotspotException("Could not unpack the sharing driver to " + Folder + ": " + e.Message); }
        if (LoadLibrary(Path.Combine(Folder, "WinDivert.dll")) == IntPtr.Zero)
            throw new HotspotException("Could not load the sharing driver: " + new Win32Exception(Marshal.GetLastWin32Error()).Message);
        loaded = true;
    }

    static byte[] Resource(string name)
    {
        using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
        using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
    }
}
