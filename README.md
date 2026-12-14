**English** | [한국어](README.ko.md)

# PhysicalMonitorSizeChanger

A **WinUI 3** desktop utility for safely modifying and restoring the **EDID physical dimensions (cm/mm)** of displays registered in the Windows Registry.

---

## Motivation

- I frequently use a remote Windows desktop via **Moonlight** on my **Galaxy Z Fold 8**, and it was frustrating that the **Windows touch keyboard would not dock** to the bottom of the screen like it does on a Microsoft Surface.
- When docked, the touch keyboard automatically pushes active windows upward when opened, making touch usage significantly more comfortable.
- However, Windows only enables the touch keyboard docking button when the display's reported physical size (EDID) is **below a certain threshold (around 18 inches)**.
- While digging through Microsoft documentation, I discovered that the Windows Registry supports **EDID Override**, which allows changing the physical dimensions reported to the OS.
- This is **my very first project built while learning C#**, with rough edges refined and filled in with the help of AI.

---

## Use Cases

- **Remote streaming (e.g., Moonlight)**: Set a virtual display's physical size to tablet dimensions so Windows behaves more like a **Surface-like tablet** with a dockable touch keyboard.
- **Force-enabling missing keyboard docking**: Re-enable the touch keyboard docking button if it disappeared due to a Windows quirk or inaccurate monitor EDID.

---

## How to Use

1. Run `PhysicalMonitorSizeChanger.exe` *(approve the UAC administrator prompt)*.
2. Select the target display from **Detected Display** at the top *(click `Refresh` if the list is out of date)*.
3. On the right card, pick a **Preset** (`8"`, `11"`, `12"`, `13"`) or enter a **Custom** diagonal size (`5"–60"`).
4. Check or uncheck **Keep current display scale** at the bottom *(checked by default: prevents Windows from automatically changing your DPI scaling percentage after the EDID size changes)*.
5. Click **Apply** and confirm. The screen will briefly flicker while the display driver and touch keyboard restart with the new setting.
6. To revert to factory defaults, click **Restore** to reinstate the automatically saved `EDID_BACKUP`.

---

## Key Features

- **Active Display Detection**: Uses Win32 `EnumDisplayDevices` to enumerate active displays and read their EDID from the Registry.
- **Aspect-Ratio-Preserving Size Calculation**: Computes target width/height (cm) for the desired diagonal size while preserving the display's native aspect ratio (with active resolution fallback via `EnumDisplaySettings`).
- **EDID Patching & Checksum Recalculation**:
  - Updates both basic physical size (`Byte 21–22`, cm) and all valid Detailed Timing Descriptors (`DTD1–DTD4`, mm) in EDID Block 0.
  - Recalculates the `Byte 127` checksum to maintain VESA EDID compliance.
- **Automatic Backup & Safe Restore**:
  - Saves the original EDID to `EDID_BACKUP` on first modification and always patches from the original backup.
  - Restores cleanly by injecting the backup, restarting the device so the kernel reloads original dimensions, and then removing `EDID_OVERRIDE`.
- **Automatic DPI Scale Preservation (Optional)**:
  - Uses the Windows CCD API (`QueryDisplayConfig` / `DisplayConfigSetDeviceInfo`) to keep your exact DPI scale percentage even when Windows recalculates its recommended scale for the new screen size.
- **Instant Apply**: Restarts the target display device via `pnputil.exe /restart-device` and restarts the Windows 11 touch keyboard (`TextInputHost.exe`).
- **Localization**: Automatic Korean (`ko-KR`) and English (`en-US`) UI support.

---

## Requirements

- **OS**: Windows 10 (version 1809 / Build 17763) or later, or Windows 11
- **Privileges**: Administrator privileges required (UAC elevation on launch)
- **Build Environment**: .NET 10 SDK (`net10.0-windows10.0.26100.0`), Windows App SDK

---

## Build & Test

```powershell
# Build solution (x64)
dotnet build PhysicalMonitorSizeChanger.slnx -p:Platform=x64

# Run pure unit tests (hardware-independent)
dotnet test Tests\Tests.csproj --filter "Category!=Hardware"

# Run full test suite (includes local display integration tests)
dotnet test Tests\Tests.csproj

# Publish Release standalone single-file .exe (x64 / ARM64)
dotnet publish PhysicalMonitorSizeChanger\PhysicalMonitorSizeChanger.csproj -c Release -p:Platform=x64 -p:PublishProfile=win-x64
dotnet publish PhysicalMonitorSizeChanger\PhysicalMonitorSizeChanger.csproj -c Release -p:Platform=ARM64 -p:PublishProfile=win-arm64
```

---

## Caveats & Known Side Effects

- **Webpages may appear zoomed in**: Because the OS reports a smaller physical display size, some browsers or websites may scale content larger. You can adjust the browser's zoom level manually to compensate.
- This app modifies registry values under `HKLM\SYSTEM\CurrentControlSet\Enum\DISPLAY\...\Device Parameters`.
- Your display will briefly flicker while the display driver restarts during Apply or Restore.
- If `EDID_OVERRIDE` was created by another tool (such as CRU) without an `EDID_BACKUP` entry, Restore will stop safely rather than overwriting unknown data.

---

## License

[Apache License 2.0](LICENSE.txt)
