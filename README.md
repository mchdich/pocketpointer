# Pocket Pointer

Use an iPhone as a wireless touchpad or motion pointer for Windows. The phone connects through Safari over your local Wi-Fi.

## Get started

1. Download [PocketPointer.exe](https://github.com/mchdich/pocketpointer/releases/latest/download/PocketPointer.exe) and open it on Windows.
2. Connect the iPhone and PC to the same trusted network. Scan the QR code in the Windows app with the iPhone Camera.
3. Turn the phone sideways for the touchpad, or tap **Motion aiming** and follow the one-time HTTPS certificate and motion permission prompts. You can check the certificate fingerprint using **Motion certificate** in the Windows app.

In touchpad mode, slide to move the cursor, tap to click, and scroll with two fingers. In motion mode, point the top edge of the phone at the display. Tap a text field to type from the phone, hold still for a right-click, or hold and flick to scroll. Use **Recenter** to reset your aim.

## Build on Windows

With .NET Framework 4.8 installed, run the following in PowerShell from the repository root.

```powershell
.\build.ps1
```

The executable is written to `build\PocketPointer.exe`. The bundled QRCoder library includes its [MIT license](work/src/QR-license.txt).
