# Project Living Room

Project Living Room is a Windows app that packages game ROMs and their emulator settings into standalone game EXEs. Pick the emulator settings in the injector, export the game, and start it by double-clicking the EXE or a shortcut. You can also add the EXE to Steam as a non-Steam game.

Each exported EXE contains the native player, the ROM, and its settings, plus an optional BIOS and icon. Arcade exports also embed their matching MAME core DLL. To change those settings after export, create a new EXE. The current player supports cartridge saves and fixed keyboard and controller mappings. Shader presets are being worked on, however save states are not planned.

## Supported systems

| System | Libretro core | ROMs |
| --- | --- | --- |
| Game Boy, Game Boy Color, Game Boy Advance, Super Game Boy | mGBA | `.gb`, `.gbc`, `.gba`, `.sgb` |
| NES and Famicom cartridges | Nestopia | `.nes`, `.unf`, `.unif` |
| Super Nintendo and Super Famicom cartridges | Snes9x | `.sfc`, `.smc`, `.swc`, `.fig` |
| Atari 2600 cartridges | Stella | `.a26`, `.bin` |
| TurboGrafx-16 and PC Engine HuCards | Beetle PCE or Beetle PCE Fast | `.pce` |
| SuperGrafx HuCards | Beetle PCE | `.sgx` |
| Arcade ROM sets | MAME (Current) - 289, MAME (2016) - 174, or MAME 2003-Plus - 0.78+ (b713018) | Full non-merged `.zip` |

NES, Famicom, and standard SNES and Atari 2600 cartridges use the first controller and require no BIOS. Snes9x exports support single-ROM cartridges. Satellaview, Sufami Turbo, and external MSU-1 files are outside this workflow. Famicom Disk System images (`.fds`) require firmware and are outside the current export support. PC Engine and SuperGrafx HuCards need no BIOS. TurboGrafx-CD and PC Engine CD are outside the current export support.

## Run the injector

- Use 64-bit Windows with [Microsoft .NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) installed. The .NET SDK may also be used.
- Extract the complete release folder and open `Project Living Room.exe`. When running from a source build, it will build to `build/`. Keep the EXE with its adjacent DLL and JSON files and the `Players` and `Resources` folders.
- If you are missing the .NET 10 Desktop Runtime please download it using the link above, or the link will be provided to you upon attempting to run Project Living Room.

Exported games run on 64-bit Windows without the .NET Desktop Runtime, the injector, or a separate emulator install. The player and SDL3 are linked into each exported EXE.

## Export a game

1. Choose **File → Open ROM** and select a cartridge image or a ZIP archive. A ZIP with one supported ROM opens directly. If it contains multiple supported ROMs, choose one from the list. The injector reads that entry directly and exports one game at a time.
2. Choose the emulator settings you want baked into this export. The injector selects the core based on the file extension. When multiple cores match, use the **Emulator** dropdown. `.pce` defaults to Beetle PCE, and switching cores restores each core's settings from the current session.
3. For mGBA, optionally use **Browse BIOS** to provide a BIOS for the hardware model shown. Use **Remove** to clear the bios if the current version is unwanted. The bios is verified against the current emulator's requirements, so refer to the original emulator's documentation for bios hashes and usage.
4. Optionally use **Browse Icon** to pick a PNG, JPG, JPEG, BMP, or GIF for the game EXE's icon.
5. Under **Save executable to**, enter a path or use **Browse**. Choose **Create EXE** and launch the resulting file.

Use cartridge images, BIOS files, and artwork you have permission to use. Check the rights to those assets before sharing a generated EXE.

## Export an arcade game

Choose **File → Open Arcade ROM Set** and select a full non-merged ZIP up to 32 MiB using its original MAME set filename. Pick **MAME (Current) - 289** for 0.289 ROM sets, **MAME (2016) - 174** for 0.174 ROM sets, or **MAME 2003-Plus - 0.78+ (b713018)** for sets that match the pinned 2003-Plus core. The 2003-Plus ROM set includes changes beyond stock MAME 0.78. The injector compares the files in the ZIP against the selected revision's database. A failed check keeps the ZIP open and disables **Create EXE** so you can select the other revision and recheck. Games that require a CHD are outside this workflow.

## Play an exported game

An SDL3-recognized gamepad can be plugged in before or during play. The first recognized controller is assigned to Player 1. Xbox, PlayStation, and other supported controllers map by button position through Libretro's RetroPad layout.

| Action | Keyboard |
| --- | --- |
| D-pad | Arrow keys |
| A / B | X / Z |
| L / R | Q / W |
| Start / Select | Enter / Backspace |
| Core license and source information | F1 |
| Close the game | Esc |

For Stella, use the arrow keys for the joystick, **Z** for Fire, **Enter** for Reset, and **Backspace** for Select. Paddle games can use the D-pad or an analog stick. Atari 2600 .a26 and .bin cartridges can also be opened from ZIP archives.

Battery-backed saves are stored in `%LOCALAPPDATA%\Project Living Room\Saves\` in the subfolder named for the core (such as `mGBA`, `Nestopia`, or `Beetle PCE`). The save filename is based on the ROM contents, so exports built from the same ROM share a save for that Windows user. Arcade games use the MAME revision and ROM-set name under `%LOCALAPPDATA%\Project Living Room\Saves\MAME\`. All games exported using Project Living Room share the same ID in the Windows Audio Mixer so that sound adjustments will not reset between games.

## Build from source

Build on 64-bit Windows. Install the [.NET 10 SDK (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0), PowerShell, [CMake](https://cmake.org/download/) 3.22 or later, [Ninja](https://ninja-build.org/), and the x64 Windows [LLVM-MinGW UCRT toolchain](https://github.com/mstorsjo/llvm-mingw/releases). Put the tools on your PATH. The script accepts explicit paths through `-Cmake`, `-Ninja`, `-Clang`, and `-ClangXX` if needed.

The MAME arcade player uses precompiled Windows x64 Libretro cores. Run `.\Project Living Room\Source\Prepare-Mame.ps1` once to download the pinned DLLs into `Build Resources/Mame/`. The script verifies the downloads before staging them. The MAME 2003-Plus database combines the ROM and CHD DATs generated by the pinned core. The [0.289 release XML](https://github.com/mamedev/mame/releases/tag/mame0289) and [0.174 arcade DAT](https://docs.libretro.com/guides/arcade-getting-started/#step-2-choose-an-arcade-emulator) are in `Resources/Mame/`. Keep a copy of the matching core ZIPs in `Build Resources/Mame/Archives/`, or pass their folder as `-ArchiveDirectory`, for builds after the nightly downloads change.

Run the full build from the folder containing `Project Living Room.slnx`.

```powershell
& '.\Project Living Room\Source\Build.ps1'
```

The script builds the native players from the bundled core and SDL3 source archives, generates their options catalogs, and builds the WinForms injector into `build/`. Once the native player has been built, use the following command for injector-only changes.

```powershell
dotnet build '.\Project Living Room.slnx' --configuration Release
```

| Location | Contents |
| --- | --- |
| `Project Living Room/Source/` | WinForms injector, native player, and build scripts |
| `Project Living Room/Build Resources/` | Build inputs including the app icon, wood texture, and SDL3 source archive |
| `Project Living Room/Resources/` | Runtime resources copied into the build, including the pinned core source archives and third-party notices |
| `build/` | The completed build of Project Living Room |

## Help and credits

Use **Help → About** for the injector version and **Help → Credits** for third-party attribution, license information, and links to the matching emulator source. The Help menu also has GitHub and Discord links.

mGBA is developed by Jeffrey Pfau and contributors under the [Mozilla Public License 2.0](https://www.mozilla.org/MPL/2.0/). Nestopia credits Martin Freij, the Nestopia UE contributors, and Rupert Carmichael and is licensed under the [GNU GPL v2 or later](https://github.com/libretro/nestopia/blob/d071ee07c39b5501bb7de5122beae05e11649fc6/README). Distributing a Nestopia-based game EXE or an injector package containing its player template requires GPL-compliant distribution of the linked player, including access to its complete corresponding source. Snes9x permits noncommercial distribution with its license and copyright notices. The linked SNES player also includes the LGPL-licensed snes_ntsc filter, whose distribution terms apply alongside the Snes9x license. Releases and exported games that include Snes9x are subject to these terms. [Snes9x license](https://github.com/libretro/snes9x/blob/af870e0e46e02c64818d02db221040cc06d4aafc/LICENSE)

Stella credits Bradford W. Mott, Stephen Anthony, and the Stella Team and uses the [GNU GPL v2 or later](https://github.com/libretro/stella2023/blob/9bb2ed4063bab39342e4a1e7a8547a63e90b7b25/Copyright.txt). Distributing its linked player requires the complete corresponding source, including the player and its build files.

Beetle PCE and Beetle PCE Fast are Libretro ports from the Mednafen project. The [Beetle PCE license](https://github.com/libretro/libretro-core-info/blob/master/mednafen_pce_libretro.info) is GPLv2 or later, and [Beetle PCE Fast](https://github.com/libretro/beetle-pce-fast-libretro/blob/master/COPYING) uses GPLv2. Distribution of either linked player requires its matching complete corresponding source, including the player and build files.

SDL3 is distributed under the [zlib license](https://www.libsdl.org/license.php). The injector background is [Synthetic Wood](https://polyhaven.com/a/synthetic_wood) by Charlotte Baglioni and Dario Barresi, published by Poly Haven under CC0.

MAME Current and MAME 2016 are GPLv2 or later. Distributing either player requires the applicable license notices and complete matching source, including the Project Living Room player and its build files. [MAME license](https://docs.mamedev.org/license.html)

MAME 2003-Plus uses the classic MAME non-commercial license. Its notice includes the exact core source revision and is included in exported EXEs. External sample packs are outside the arcade export workflow. [MAME 2003-Plus license](https://github.com/libretro/mame2003-plus-libretro/blob/b713018f26dcc26c68bbca8cbe1665fd21a42388/LICENSE.md)
