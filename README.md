# Client Effects & Weather 0.8.8

Testers complained. I listened. Mostly.

## Changes

- **Street lamps are cheaper.** Lamp positions are cached, glows stop at 30 km and only the nearest 1,024 lamps light the ground. Pool radius defaults to 35 m, because Better Night's 250 m pools stacked dozens deep over every town and your GPU noticed.
- Street pool radius and brightness now actually do something, compact lighting or not.
- Compact street lighting, street glow reduction at altitude, sun glare and harness strain now start off on new installs. Your saved settings are left alone.
- Sun glare no longer shines through your own aircraft. Turns out wings are opaque.
- Harness strain sounds less like an afterburner.
- Night vision has its own **NVG** tab. Pick **Enhanced** (the game's NVG plus the KROP effects) or **Shader** ([ShaderNightVision](https://github.com/the-cat-d/ShaderNightVision/releases/tag/1.1.3), separate download). **Auto** uses Shader if it's installed. One at a time, because two sets of goggles is one too many.
- Canopy rain stays off HUD combiners and other small interior glass, and no longer draws twice on canopies with an inner shell. The HUD was always on top; the rain was just overachieving.
- F1 entries now sit together, and the ocean is no longer filed under weather.
- MET OFFICE Simple names is a checkbox. Try to contain your excitement.
- Removed a few whole-scene searches that caused a small hitch every couple of seconds.

## Install

**[BepInEx 5.4.23.6](https://github.com/BepInEx/BepInEx/releases/tag/v5.4.23.6) (Windows x64, Mono) is required and not included.**

1. Close the game. Delete the old `BepInEx/plugins/UnifiedEffects` folder and `BepInEx/patchers/UnifiedEffectsStartup.dll`. Keep your config files.
2. Extract **KellysClientEffects-v0.8.8-CLIENT.zip** beside `NuclearOption.exe`, merging the `BepInEx` folder. It's one DLL now. You're welcome.
3. In a mission, open the map MFD and press **FX**, or press **Ctrl+F8**.

Don't load standalone KROP, Boscali Summer or Better Night alongside it. They're already in here.

Optional, separate downloads: [ShaderNightVision 1.1.3](https://github.com/the-cat-d/ShaderNightVision/releases/tag/1.1.3) for Shader NVG, [NOAtmoFX 1.4.0](https://github.com/paulleonard1314-lang/NoAtmoFX/releases/tag/1.4.0) for Volumetric weather, [Configuration Manager](https://github.com/BepInEx/BepInEx.ConfigurationManager/releases) for the F1 menu.

Older changes are in [RELEASE-NOTES.md](RELEASE-NOTES.md) and the [releases page](https://github.com/Kelly-D-Ripper/Kellys-Client-Effects/releases).

[Credits](CREDITS.md) | [Source notes](SOURCE-NOTES.md)
