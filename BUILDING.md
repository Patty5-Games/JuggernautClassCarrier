# Build from source (optional)

Players do not need to build from source. Download the precompiled DLL from the GitHub Releases page, or use NOMM after acceptance.

Requirements: Windows PowerShell; an installed copy of Nuclear Option (tested on 0.35.4) with BepInEx 5; a .NET SDK or Unity Editor containing Roslyn. Optional tests also require Mono (available with the Unity Editor).

From the repository root:

```powershell
.\Source\build.ps1
.\Source\check.ps1
```

The build script finds the Steam library and available compiler, references the locally installed game and framework assemblies, and writes `release/CarrierCatapultLab.dll`. It does not modify the game directory or bundle its assemblies.

If autodiscovery fails, specify paths:

```powershell
.\Source\build.ps1 -GameRoot 'D:\SteamLibrary\steamapps\common\Nuclear Option'
.\Source\check.ps1 -GameRoot 'D:\SteamLibrary\steamapps\common\Nuclear Option'
```

Optionally pass `-UnityEditorData` pointing to your Unity installation's Editor/Data directory. The checks exercise pure launch and hold rules, geometry bounds, identity isolation, traffic and kinematic motion. They are not a substitute for live gameplay.
