# CLIPBOARD MANAGER (Windows 10 / 11 Desktop Application)

Everything You Copy, Always Within Reach.

## Architecture
- **Runtime**: .NET 8 WPF (`net8.0-windows10.0.19041.0`) — Self-contained single-file EXE support
- **Storage**: SQLite (`Microsoft.Data.Sqlite`) with WAL mode, B-Tree indexes, and FTS5 full-text search
- **Images**: Stored locally as PNG files outside SQLite (`%LocalAppData%\ClipboardManager\Images\`) with metadata & paths tracked in SQLite
- **Clipboard Listener**: Win32 `AddClipboardFormatListener` (`WM_CLIPBOARDUPDATE`) with zero polling CPU overhead
- **Quick Access**: Standalone floating window triggered globally via `RegisterHotKey` (`Ctrl + Shift + V`), works even when `MainWindow` is closed to system tray

## Build Self-Contained EXE on Windows
1. Install **.NET 8 Desktop SDK** on Windows 10/11.
2. Open PowerShell in `ClipboardManager` folder and run:
   ```powershell
   .\build-self-contained.ps1
   ```
3. Output executable: `.\publish\win-x64\ClipboardManager.exe`
4. Optional Setup Installer: Install **Inno Setup 6** and the script automatically builds `.\publish\installer\ClipboardManager-Setup.exe`.
