# 0.8.8

Testers complained. I listened. Mostly.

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

Configuration: four defaults start off on new installs; saved settings are kept. Database: none.

# 0.8.5 candidate - optional NVG and sound changes

Built on the complete 0.8.4 draft. New visual and sound switches start off. Camera changes no longer automatically select NVGs while the pack's KROP module is enabled; manual NVG use still works.

- Added optional green, white and amber NVG phosphor, bloom, grain, sensor specks, nuclear specks, brightness auto-gain and a raise/lower transition.
- Added a separate camera auto-NVG permission, off by default. Enabling it restores the game's behaviour and still respects its Camera Auto NVG preference. Saved game preferences are not rewritten.
- Added optional world-sound travel time, engine travel time and gun-loop fade. Supported sounds are delayed locally; warnings and nearby cockpit sounds stay immediate, and the game's existing explosion propagation is retained.
- Added all 18 controls to both FX interfaces, including colour, strength and bounded audio queue/history controls.
- Preserved native audio playback clocks used by gun sequencing and pooled effects, retained each sound's optional filter settings, and added cleanup when features are disabled or cameras/scenes change.

This is a selective client-side adaptation, not every KROP sound hook. Some prefab/startup sounds retain native timing. See FEATURES-0.8.5.md for the exact gap check and scope.

## Included from the unpublished 0.8.4 draft

Based on the complete public 0.8.3 pack, retaining runway grounding, optional NOAtmoFX support and the single DOORMAN entry.

- Added 29 opt-in switches and three fuel-effect sliders to both FX interfaces.
- Added optional filtering for turbine startup, engine fires, split airbrakes, scrapes, launchers, VLS boosters, lasers, ship engines, ambient sounds, escape capsules, lift intake doors, missile startup/motor/flight sounds, pylon release, warhead effects, canopy jettison, ejection seats, countermeasure sounds and fuel ignition.
- Added optional canopy-state and Ibis open-cabin muffling, without controlling or damaging aircraft parts.
- Added optional shortened/high-pass bullet cracks and aircraft boom non-repeat selection.
- Added optional KROP missile recordings to the existing local detector, with native fallback.
- Added bounded visual-only fuel explosions, moving embers, optional audio and live cleanup. Original prefab scripts, damage, colliders and network components are not copied.
- Added optional KROP fixed-wing fast-pass water spray with automatic Boscali hand-off, and delayed lifeboat beacon activation. KROP mode replaces all Boscali aircraft spray/wash and needs Air wake effects; leave it off for rotorcraft and slower-flight wash.
- Added explicit AudioListener exclusion and missile-warning filter protection.
- Fixed pack-owner lifetime and settings discovery with a clean BepInEx installation and no optional add-ons. The included startup helper now protects the owner without requiring NOAtmoFX or DOORMAN; it does not change loader configuration.
- Added explicit BepInEx 5 Windows x64/Mono requirements and extraction instructions. BepInEx is not bundled. DOORMAN, Blueprinter and NOAtmoFX remain optional.

All new effect switches default off. Existing configs and values are retained. No configuration files are shipped. New entries use the existing KROP and missile module configs.

No projectile/ammunition changes, countermeasure automation, AI-control changes or destructive canopy logic. Manual doors/ramps and parked-aircraft rendering remain withheld pending a separately verified client-only implementation.

Configuration impact: additive optional entries, with camera auto-NVG permission defaulting off; no replacement of existing preferences. Database impact: none. Installation/publication: not performed. Live multiplayer, listening and sustained performance acceptance remain open.
