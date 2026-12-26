<p align="center"><img src="docs/banner.svg" width="100%" alt="Hotspot Share. Gets your phones online when the laptop's hotspot doesn't."></p>

<p align="center"><a href="https://github.com/Abdullah-Handal/hotspot-share/releases/latest/download/HotspotShare.exe"><img src="docs/download.svg" height="52" alt="Download for Windows"></a></p>

<p align="center">One file, nothing to install. Windows 10 version 2004 or newer, 64-bit. Free for noncommercial use.</p>

## The problem it fixes

Some Wi-Fi networks mark every packet so that it can travel only one step further (a TTL of 1). It reaches the laptop and stops there. Hotspot Share turns on the Windows hotspot and raises that mark, so Windows can pass the packets on to your phones.

<img src="docs/how.svg" width="100%" alt="With the Windows hotspot alone, packets with TTL 1 stop at the laptop. Hotspot Share raises the TTL to 64, so they reach the phone.">

To check if this is your problem, run `ping 8.8.8.8` on the laptop. Replies that say `TTL=1` mean yes.

## What you get

<table>
<tr>
<td width="33%" align="center"><img src="docs/screen-main.png" alt="Main window with the hotspot on, sharing Home Wi-Fi with two devices"></td>
<td width="33%" align="center"><img src="docs/screen-qr.png" alt="QR code to join the hotspot"></td>
<td width="33%" align="center"><img src="docs/screen-devices.png" alt="List of connected devices with MAC and IP address"></td>
</tr>
<tr>
<td align="center"><b>One button</b><br>Your own name, password and band</td>
<td align="center"><b>Join by QR code</b><br>No password to type</td>
<td align="center"><b>See who is connected</b><br>Name, MAC and IP address</td>
</tr>
</table>

It keeps sharing from the system tray when you close the window, and turns the hotspot back on after the laptop loses its Wi-Fi and reconnects. Phones need no app.

## Before you run it

> [!IMPORTANT]
> Use it only on a network whose owner allows you to share the connection.

- **Administrator rights.** It asks for them because it loads the WinDivert network driver.
- **Warnings.** The program is not code-signed, so Windows may warn you the first time. Some antivirus programs also flag WinDivert, because it can change network packets. The code is here for you to read.
- **Your data.** The program itself has no code that contacts a server. It keeps a small log of when the hotspot went on and off, in `C:\Program Files\HotspotShare\log.txt`. There are no names, passwords or addresses in it.
- **Windows' hotspot service.** Windows switches a hotspot off 20 minutes after the laptop lost its Wi-Fi, even when the Wi-Fi is back. To clear that, the program restarts the Windows Mobile Hotspot Service (`icssvc`) each time it turns the hotspot on. If something else switches the hotspot off, the program turns it on again once.
- **Windows 11** has not been tested.

<details>
<summary><b>How to remove it</b></summary>

Turn the hotspot off, exit the program and restart the laptop. Then delete the exe, the folder `C:\Program Files\HotspotShare` and the registry key `HKEY_LOCAL_MACHINE\SOFTWARE\HotspotShare`.

</details>

## Build it yourself

It builds with the C# compiler that comes with Windows. In Git Bash:

```bash
bash app/build.sh C:/Temp/hotspot-pictures
```

This writes `dist/HotspotShare.exe`, runs the checks, and draws every window state into the folder you name. The checks do not touch your hotspot.

## License

[PolyForm Noncommercial 1.0.0](LICENSE.md), © 2026 Abdullah Handal. In short:

- You may use it, change it and share it for any noncommercial purpose.
- You may not sell it, or use it or anything built from its code commercially.
- Whatever you share must keep the license and this line: `Required Notice: Copyright 2026 Abdullah Handal (https://github.com/Abdullah-Handal/hotspot-share)`

The license text is what counts, not this summary. For commercial use, ask me first.

If you write your own program from this idea, please mention this repo.

WinDivert, by basil, is included unchanged under its own license (GNU LGPL v3 or GPL v2). See [NOTICE.md](NOTICE.md).
