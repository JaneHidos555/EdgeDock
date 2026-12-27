https://github.com/user-attachments/assets/231b711f-3982-4fce-85de-90245630b6de

<div align="center">
  <h1>Portside</h1>
  <p>Portside (formerly EdgeDock) is a left-side taskbar for Windows. Keep apps, websites and files at the edge of your Windows desktop. Slide out the panel to switch windows, stash clipboard items or adjust volume and brightness.</p>
  <p>
    <a href="https://github.com/user-attachments/assets/231b711f-3982-4fce-85de-90245630b6de">Watch demo</a> ·
    <a href="https://github.com/JaneHidos555/EdgeDock/releases/latest">Download</a> ·
    <a href="https://github.com/JaneHidos555/EdgeDock/issues">Issues</a> ·
    <a href="src/codes/group.png">Community QR code</a> ·
    English · <a href="README.md">中文</a>
  </p>
  <p><a href="SIGNING.md">代码签名说明 / Code signing</a></p>
  <p>
  <a href="https://github.com/JaneHidos555/EdgeDock/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/JaneHidos555/EdgeDock?label=version&amp;color=0078d4"></a>
  <a href="https://github.com/JaneHidos555/EdgeDock/releases/latest"><img alt="Windows x64" src="https://img.shields.io/badge/platform-Windows%20x64-0078d4"></a>
  <a href="src"><img alt="C#" src="https://img.shields.io/badge/language-C%23-6f42c1"></a>
  <a href="build.ps1"><img alt=".NET Framework 4.8" src="https://img.shields.io/badge/.NET%20Framework-4.8-512bd4"></a>
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-16865c"></a>
  </p>
</div>

## Download and run

Open the [latest release](https://github.com/JaneHidos555/EdgeDock/releases/latest). Choose the Windows x64 portable ZIP for Windows 10 or 11, or the ZIP marked `windows7` for Windows 7 SP1 x64. Extract the entire archive to a writable folder and run `Portside.exe`. Leave the legacy update folder intact. Older versions use it during automatic updates. Requires .NET Framework 4.8.

## Features

- **Workspaces** — Save apps, websites, folders and window positions together. Choose whether to reopen closed windows for each workspace. If you switch again mid-restore, the last workspace you select takes priority.
- **System tray** — Portside fills in missing icons automatically. These extra icons open the app on click but lack its native context menu.
- **World clocks** — Right-click a city clock to rename or remove it.
- **Alerts** — Click the card at the left edge of the screen to open the app requesting attention. Once Portside detects a flashing tray icon for an app, it ignores taskbar flashes for that app to reduce false alerts.
- **Custom shortcuts** — Distinguish icons with colors, symbols or text and choose a browser for each website.
- **Edge panel** — Slide it out to open pinned apps, files and websites.
- **Launcher** — Press **Alt + Q** to search, then **Enter** to launch.
- **Stash** — Keep files and clipboard items close at hand. Choose where to store images and when to clear old items.
- **App categories** — Right-click an app to change its category.
- **Folders** — Paste a path and press Enter, search subfolders, or drag and paste files into the current folder.
- **Image viewer** — Click a stashed image to open it full screen. Scroll to zoom, drag to pan and press Esc to return. Click outside the image on its card to copy it.
- **Emoji tags** — Use the smiley to tag items and filter your stash. Expand the picker with **+** and drag favorites to the first row. The picker remembers your order.
- **Undo** — Press **Ctrl + Z** to undo a rename, deletion, creation, copy or move in the panel.
- **Selection** — Drag a selection box or use Ctrl or Shift to select multiple files.
- **Appearance** — Customize themes, skins, shortcuts and transition speed, or disable animations.
- **Window previews** — Hover over an app icon and click a preview to switch windows.
- **Control Center** — Switch audio outputs, adjust per-app volume or scroll to change brightness.
- **Updates** — Check GitHub Releases automatically. Turn off automatic updates in About.
- **Community** — Find the group QR code in About.

## Build from source

On 64-bit Windows 10 or 11, run PowerShell in the repository root.

```powershell
.\build.ps1
```

Add `-Win7` for the Windows 7 build. The script uses the .NET Framework C# compiler and Windows Runtime metadata. Portside stores settings and stashed content in `data/` next to the executable.

## Feedback and license

[Report an issue](https://github.com/JaneHidos555/EdgeDock/issues) with your Windows version and steps to reproduce. The source code is available under the [MIT license](LICENSE).



