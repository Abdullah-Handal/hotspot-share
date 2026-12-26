// Required Notice: Copyright 2026 Abdullah Handal (https://github.com/Abdullah-Handal/hotspot-share)
// PolyForm Noncommercial License 1.0.0, see LICENSE.md and NOTICE.md
using System;
using System.Globalization;
using System.IO;

// A short diary of what turned the hotspot on and off. Never a Wi-Fi name, password, MAC or IP address.
static class Log
{
    // Beside the driver: this program runs as administrator, and in a user's folder another program could redirect what it writes.
    public static readonly string Home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "HotspotShare", "log.txt");
    public static string File;   // null until the program sets it, so the checks write nothing
    static readonly object one = new object();
    static string last;

    public static void Write(string what)
    {
        if (File == null) return;
        lock (one)
        {
            if (what == last) return;   // the window looks every 2 seconds and can fail the same way each time
            try
            {
                var f = new FileInfo(File);
                f.Directory.Create();
                if (f.Exists && f.Length > 256 * 1024)
                {
                    string old = Path.Combine(f.DirectoryName, "log-old.txt");
                    System.IO.File.Delete(old);
                    f.MoveTo(old);
                }
                System.IO.File.AppendAllText(File, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + what + "\r\n");
                last = what;
            }
            catch (Exception) { }   // sharing goes on without the diary
        }
    }
}
