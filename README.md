# Juggernaut Class Carrier

**Patty5 Games | v1.0.0 | Nuclear Option 0.35.4 | Single-player only**

<p align="center">
  <img src="JuggernautClassCarrier-poster.png" alt="Juggernaut Class Carrier — Patty5 Games cover artwork" width="800">
</p>

Bring flat-deck catapult-assisted takeoffs to Nuclear Option. Juggernaut is a separate mission-editor carrier variant that uses the stock carrier installed with your game. The mod adds its own deck equipment and procedural markings at runtime, leaving the stock Hyperion untouched by default.

## Features

- Flat flight deck with no ski-jump.
- Two independently usable catapults: CAT 1 and the staggered CAT 2.
- Marked hookup zones, moving launch shuttles, steam and animated jet blast deflectors.
- Optional manual connection with **Insert**; automatic nose-wheel alignment after you choose to connect.
- Deck-relative hold at full throttle for three uninterrupted seconds.
- Progressive, distance-based acceleration to a minimum 200 knots of indicated and deck-relative forward speed before normal release.
- Carrier-relative motion handling; a developer flight test passed while the ship was underway.
- Compact launch-status HUD with optional diagnostics.
- Separate Juggernaut Class Carrier name in the mission editor and persistent unit record.

## Installation

1. Close Nuclear Option. Install **BepInEx 5** for the game if it is not already installed.
2. Download **CarrierCatapultLab.dll** from [Releases](https://github.com/Patty5-Games/JuggernautClassCarrier/releases).
3. In Steam, right-click Nuclear Option and select **Manage > Browse local files**. Copy the DLL into `BepInEx/plugins/`. If upgrading a previous lab build, replace its DLL; do not keep two copies.
4. Start Nuclear Option. Once the NOMNOM registry submission is accepted, installation through NOMM will also be available.

## How to launch

1. In the mission editor, select **Juggernaut Class Carrier** as a friendly ship, save a mission, and start single-player.
2. Taxi a supported aircraft into either painted CAT 1 or CAT 2 hookup box, nose toward the bow, and come nearly to a stop.
3. Press **Insert** to connect and auto-align. The selected blast deflector raises.
4. Release brakes and hold full throttle (including afterburner where applicable) for three uninterrupted seconds. The launch begins automatically once ready.
5. Allow progressive acceleration along the rail. Fly away on release. Press Insert again to abort/disconnect.

The compact HUD shows connection and spool status. Nearby aircraft in the launch path can inhibit spool-up.

## Configuration and compatibility

The config file is `BepInEx/config/patty5.carrier.catapultlab.cfg`. Restart the game after changing configuration.

- `[Controls] LaunchKey`: default Insert.
- `[Display] ShowAlignmentHUD`: compact HUD on/off.
- `[Display] ShowDiagnosticHUD`: extra wheel, alignment, speed and ship-motion metrics (off by default).
- `[Display] AnimateBlastDeflector`, `ShowDeckSteam`, `DetailedDeckArt`: cosmetic settings.
- `[Carrier] EnableSecondaryCatapult`: enable CAT 2 (on by default).

**Single-player only in v1.0.0. Multiplayer support is planned for a future update; there is no release date yet.** Catapult forces and runtime deck conversion are disabled in multiplayer; no AI or simultaneous multi-aircraft catapult service is provided. Do not use Juggernaut missions in multiplayer. Deflectors are visual only, not protective collision or damage shields. CAT 2 is omitted if runtime layout verification fails; CAT 1 remains available. Supported aircraft must meet the deck-contact and launch-envelope checks; a 200-knot release is not guaranteed if the pilot aborts, the deck ends prematurely, or conditions exceed the limits. Later game versions may break the mod.

## Uninstall

Close the game and remove the mod DLL from `BepInEx/plugins/`. Keep a backup of missions containing Juggernaut: custom ship entries require this plugin to load as intended. To make a vanilla-compatible mission, replace the custom ship with a stock ship before uninstalling.

## Verification and issues

The v0.4.1 flight-test code was verified against Nuclear Option 0.35.4 and BepInEx 5.4.23.4. CAT 1 and CAT 2 completed launches at approximately 206 and 207 knots respectively in private tests. The developer confirmed a separate successful moving-carrier launch. The 1.0.0 release is a version/metadata and license promotion of that gameplay code; 116 automated rule checks pass, including simplified moving-deck models. Individual turning-carrier, aircraft-type and multiplayer cases were not verified. The persistent name synchronization and final CAT 1 launch are recorded in the v0.4.1 log; kill-feed rendering and HUD appearance were not independently observed.

If you encounter issues, include the game and mod versions, aircraft model, selected catapult and relevant lines from `BepInEx/LogOutput.log` (especially layout, contact and RELEASE TELEMETRY lines).

## Source and license

[Build from source](BUILDING.md) · [Changelog](CHANGELOG.md) · [MIT License](LICENSE)

Created by Patty5 Games with substantial AI assistance, including code, procedural visual assets and build/testing support. This is an unofficial modification, not affiliated with Shockfront Studios. No extracted Nuclear Option assets, recordings, game assemblies or third-party binaries are distributed. A legally installed copy of the game supplies the original ship at runtime; the MIT license applies only to this mod's original source and assets.
