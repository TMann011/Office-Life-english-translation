# OfficeLife — Complete English Translation (v1.1.0)

A full, non-destructive English localization mod for **Office Life** (*职场浮生记*, Steam AppID `1360810`), covering **99.96%** of the game's text (**104,618 / 104,660** unique strings across UI, cards, items, events, news, NPCs, and all **7,801** story scripts).

## Features
- **Full UI & System Menus (`100%`):** Replaces all incomplete built-in strings (`localization.json`), Settings language dropdown (`English`), and static Unity prefab labels.
- **All Data Tables (`100%`):** Overrides `xml.unity3d` in-memory via BepInEx 5 (`27,937` card, item, affair, news, job, achievement, and NPC entries).
- **Full Story & Dialogue (`99.95%`):** Native `StreamingAssets/Play/eng.json` covering `95,166 / 95,212` dialogue/choice lines across all 7,801 scripts.
- **Runtime Formatting Fixes (`OfficeLifeEN.dll`):**
  - Forces `Language.English` before `DataSys.LoadConfig` runs so story scripts always load `/Play/eng.json`.
  - Bypasses the game's Chinese *kinsoku* line-breaker (`SetKinsokuText*`) so English word spacing is never stripped.
  - Formats currency cleanly in `K` / `M` / `B`, fixes date phases (`Early` / `Late`), spaces player surnames & given names (`<<>>`), and separates Company · Department nameplates cleanly.
- **100% Non-Destructive:** Does not modify `resources.assets`, `xml.unity3d`, `Assembly-CSharp.dll`, or `Play/zh.json`. Remove 3 files/folders to uninstall completely.

---

## Quick Install (2 Minutes)
1. Download **`OfficeLife-EN-v1.1.0.zip`** from this repository (or the Releases tab).
2. Open your Steam game folder:
   - Right-click **Office Life** in Steam → **Manage** → **Browse local files**
   - Default path: `C:\Program Files (x86)\Steam\steamapps\common\OfficeLife`
3. Extract the contents of `OfficeLife-EN-v1.1.0.zip` directly into that folder (overwrite/merge when prompted).
   - You should see `winhttp.dll`, `doorstop_config.ini`, and `BepInEx\` next to `OfficeLife.exe`, plus `OfficeLife_Data\StreamingAssets\Play\eng.json`.
4. Launch **Office Life** via Steam as usual!

*(See [INSTALL_GUIDE.md](INSTALL_GUIDE.md) for troubleshooting, configuration, and clean uninstall steps.)*

---

## Repository Layout
- `OfficeLife-EN-v1.1.0.zip` — Ready-to-extract player release archive
- `dist/` — Unpacked mod files (`BepInEx 5.4.23.2` x64 + `OfficeLifeEN.dll` + translation JSONs + `Play/eng.json`)
- `src/` — Open-source C# BepInEx plugin (`Plugin.cs` & `OfficeLifeEN.csproj`)

## Building From Source
```powershell
dotnet build src\OfficeLifeEN.csproj -c Release -p:GameDir="C:\Program Files (x86)\Steam\steamapps\common\OfficeLife"
```

## License
Plugin code and translation pipeline are licensed under the MIT License ([LICENSE](LICENSE)). Original game assets belong to their respective developers.
