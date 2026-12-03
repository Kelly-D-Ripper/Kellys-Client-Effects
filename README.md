<p align="center">
  <img src="docs/assets/banner.svg" alt="Client Effects & Weather for Nuclear Option" width="100%">
</p>

<p align="center">
  <a href="../../releases/latest"><img alt="Version 0.8.8" src="https://img.shields.io/badge/version-0.8.8-58e187?style=flat-square"></a>
  <img alt="BepInEx 5.4.23.6" src="https://img.shields.io/badge/BepInEx-5.4.23.6%20(x64%2C%20Mono)-457b9d?style=flat-square">
  <img alt="Client only" src="https://img.shields.io/badge/client-only-7dae7d?style=flat-square">
</p>

<p align="center">
  <b>Weather, cockpit sounds, ocean, night lighting, night vision and other shiny distractions for Nuclear Option.</b><br>
  One DLL. One DOORMAN entry. Considerably more rain than you asked for.
</p>

<p align="center">
  <a href="#-whats-new-in-088">What's new</a> ·
  <a href="#-install">Install</a> ·
  <a href="#-optional-add-ons">Optional add-ons</a> ·
  <a href="#-controls">Controls</a> ·
  <a href="#-features">Features</a> ·
  <a href="#-building-from-source">Build</a> ·
  <a href="https://discord.gg/FhsqkbgtWS">Discord</a>
</p>

---

## 🆕 What's new in 0.8.8

Testers complained. I listened. Mostly.

| | |
|---|---|
| 🥽 **NVG tab** | Pick **Enhanced** (the game's NVG plus the KROP effects) or **Shader** ([ShaderNightVision](https://github.com/the-cat-d/ShaderNightVision/releases/tag/1.1.3), separate download). **Auto** uses Shader if it's installed. Two sets of goggles is one too many, so only one runs. |
| 🏙️ **Cheaper street lamps** | Cached lamp positions, glows capped at 30 km, ground light from the nearest 1,024 lamps and 35 m pools. Better Night's 250 m pools stacked dozens deep over every town, and your GPU noticed. |
| 💡 **Pool sliders that work** | Street pool radius and brightness now do something, compact lighting or not. |
| ☀️ **Opaque wings** | Sun glare no longer shines through your own aircraft. |
| 🌧️ **Tidier canopy rain** | Stays off HUD combiners and small interior glass, and no longer draws twice on canopies with an inner shell. |
| 🎚️ **Saner defaults** | Compact street lighting, street glow reduction at altitude, sun glare and harness strain start off on new installs. Your saved settings are left alone. |
| 🧰 **Housekeeping** | F1 entries sit together, the ocean is no longer filed under weather, harness strain sounds less like an afterburner, Simple names is a checkbox, and a few periodic hitches are gone. |

Full history: [RELEASE-NOTES.md](RELEASE-NOTES.md) and the [releases page](../../releases).

## 📦 Install

> Requires **Nuclear Option for Windows** and **[BepInEx 5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6)** (`BepInEx_win_x64_5.4.23.6.zip`). BepInEx 6 / IL2CPP is not supported.

1. Download `KellysClientEffects-v0.8.8-CLIENT.zip` from **[Releases](../../releases/latest)**. GitHub's "Source code" ZIP is not the mod.
2. Close the game. Delete the old `BepInEx/plugins/UnifiedEffects` folder and `BepInEx/patchers/UnifiedEffectsStartup.dll` if you have them. Keep your config files.
3. Extract the ZIP beside `NuclearOption.exe`, merging the `BepInEx` folder. You should end up with `BepInEx/plugins/UnifiedEffects/UnifiedEffects.dll`. That's it. One DLL.

Don't load standalone **KROP**, **Boscali Summer** or **Better Night** alongside it. They're already in here, and they'll fight.

## 🧩 Optional add-ons

None of these are required or included. Install them separately if you want what they do.

| Add-on | What it adds | Tested |
|---|---|---|
| 🥽 **[ShaderNightVision](https://github.com/the-cat-d/ShaderNightVision/releases/tag/1.1.3)** by byt0rpilot | **New.** Goggle mask, distortion, noise and pixelated NVG. Pick **Shader** on the **NVG** tab; its settings live there too. | 1.1.3 |
| ☁️ **[NOAtmoFX](https://github.com/paulleonard1314-lang/NoAtmoFX/releases/tag/1.4.0)** by Paul Leonard | Volumetric clouds. Unlocks **Volumetric** weather mode, seven presets and fast cloud transitions. | 1.4.0 |
| ⚙️ **[Configuration Manager](https://github.com/BepInEx/BepInEx.ConfigurationManager/releases)** | The **F1** settings menu, with every pack setting grouped under "Client Effects & Weather". | 19.1 |
| 🚪 **[DOORMAN](https://github.com/Kelly-D-Ripper/Kelly-s-DOORMAN/releases)** | Lists the whole pack as one entry, with its description and links. | |

## ⌨️ Controls

| Action | How |
|---|---|
| Effects and weather panel | Expand the map and press **FX** on the MFD bezel |
| Keyboard effects panel | <kbd>Ctrl</kbd> + <kbd>F8</kbd> |
| Every setting, grouped | <kbd>F1</kbd> (with Configuration Manager) |
| Volumetric weather page | <kbd>O</kbd> while Volumetric mode is selected |

Weather and time controls are single-player only. Everything else is client-side and needs nothing on the server.

## ✨ Features

| | |
|---|---|
| 🌦️ **Weather** | Boscali weather director, fronts and storms, MET OFFICE console with plain-English or technical names, time controls and an extreme storm with low fog. |
| 🌧️ **Rain** | Rain streaks and sound, canopy droplets and runoff, wet terrain, rain haze, lightning, thunder, sun shafts, aurora, sprites and jets, optional darker nights. |
| 🌊 **Ocean** | Waves, aircraft sea spray, foam and wakes, or KROP's fast-pass spray. |
| 🛩️ **Cockpit** | Pilot body and motion, kneeboard, head inertia, shake, ground-roll vibration, Mach buffet, visor reflections, sun glare, cockpit lighting and instrument glow. |
| 🔊 **Sound** | Breathing, G strain, airframe creaks, cockpit and distance muffling, near-miss cracks, sonic booms, optional sound travel time and voice warnings. |
| 🏙️ **Night lighting** | City windows, street and vehicle lights, runway and approach lighting, approximate PAPI, taxiways, hangars, helipads, industry and ports. |
| 🥽 **Night vision** | Enhanced: phosphor colours, bloom, grain, speckles, auto gain and raise/lower animation. Shader: ShaderNightVision, if installed. |
| 💥 **Battlefield** | Contrails, low-flight dust, extra fuel fireballs and smoke, cook-off audio, cosmetic lifeboats and impact marks. None of it adds damage or network traffic. |

Nearly every effect has its own switch, and anything optional starts off. Updating never turns the whole lot on.

<details>
<summary><b>Configuration and compatibility</b></summary>

- Settings live in the usual `BepInEx/config` files and carry over between versions. New settings are added; your saved values are kept.
- The pack is client-only and changes presentation, not damage, ammunition, countermeasures or AI.
- With NOAtmoFX installed, its own multiplayer cloud sync applies. The pack only sends weather presets in single player.
- Missing menus? Check `BepInEx/LogOutput.log` for `Loading [Client Effects & Weather 0.8.8]`, errors and incompatible plugins. If DOORMAN is installed, make sure the pack is enabled. A full MFD bezel can leave no room for the FX button; Ctrl+F8 still works.

</details>

## 🐞 Reporting a problem

Post in the [Kelly D Rippers Mods Discord](https://discord.gg/FhsqkbgtWS) or open an issue. Include the full `BepInEx/LogOutput.log`, the game version, your aircraft, and what you were doing when it went wrong. A screenshot helps.

## 🛠️ Building from source

**Prerequisites:** Windows, the [.NET SDK](https://dotnet.microsoft.com/download) 8.0 or newer, and Nuclear Option with BepInEx 5 installed. The build references the game's own assemblies.

```powershell
# Build every module and the single plugin DLL
./Build-Candidate.ps1

# Run the isolated in-game test mission (launches a hidden copy of the game)
./tests/Run-MetOfficeMission.ps1 -IncludeConfigManager -IncludeShaderNV
```

The private modules are compiled into `Payloads/` and embedded in `Weather/bin/Release/netstandard2.1/BoscaliUnifiedWeather.dll`, which ships as `UnifiedEffects.dll`.

## 🙏 Credits

**Boscali Summer** by awatarnieadekwatny · **Better Night** by Julmari · **[KROP](https://github.com/KcTries/KROP)** by kctries · canopy rain shader based on toadstorm's **RainyGlassShader**. Optional add-ons: **NOAtmoFX** by Paul Leonard and **ShaderNightVision** by byt0rpilot. Integration, controls and the bits that broke along the way by **Kelly-D-Ripper**.

Effect-by-effect credits are in [CREDITS.md](CREDITS.md). Licence notices ship in the release ZIP.

<p align="center"><sub>Community and support: <a href="https://discord.gg/FhsqkbgtWS">Kelly D Rippers Mods on Discord</a></sub></p>
