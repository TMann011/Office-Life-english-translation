# OfficeLife English Translation — Installation & Troubleshooting Guide (v1.1.0)

## Step-by-Step Installation
1. Locate your **Office Life** installation folder in Steam:
   - Open Steam → Right-click **Office Life** → **Manage** → **Browse local files**.
   - Typical path: `C:\Program Files (x86)\Steam\steamapps\common\OfficeLife`
2. Extract **`OfficeLife-EN-v1.1.0.zip`** directly into that folder.
   - Confirm that `winhttp.dll` and `doorstop_config.ini` sit right next to `OfficeLife.exe` (not inside an extra nested folder).
   - Confirm `OfficeLife_Data\StreamingAssets\Play\eng.json` exists next to `zh.json`.
3. Launch the game normally through Steam.

## Configuration (`BepInEx/config/com.officelife.en.cfg`)
Created automatically after first launch:
- `ForceEnglishOnStartup = true` — Forces English on boot so story scripts load `/Play/eng.json`.
- `AutoFitTranslatedUiText = true` — Enables automatic word-wrap and best-fit text scaling for longer English UI labels.
- `LogUntranslatedStrings = true` — Records any unseen runtime Chinese text to `BepInEx\plugins\OfficeLifeEN\untranslated_log.txt`.

## Clean Uninstall
Delete these items from your game folder (no Steam file verification needed):
- `winhttp.dll`
- `doorstop_config.ini`
- `BepInEx\` folder
- `OfficeLife_Data\StreamingAssets\Play\eng.json`

## Troubleshooting
- **Game launches in Chinese:** Make sure `winhttp.dll` is in the same folder as `OfficeLife.exe` (not inside a subfolder), and check `BepInEx\LogOutput.log` for `[OfficeLife English Localization]` lines.
- **Steam Workshop vs. GitHub Release:** Steam Workshop mods cannot load C# plugins or override `localization.json` / `xml.unity3d`. Always use this GitHub release for the complete 100% English experience.
