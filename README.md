# Project Living Room

Project Living Room is a Windows app that packages game ROMs and their emulator settings into standalone game EXEs. Pick the emulator settings in the injector, export the game, and start it by double-clicking the EXE or a shortcut. You can also add the EXE to Steam as a non-Steam game.

Each exported EXE contains the native player, the ROM, and its settings, plus an optional BIOS and icon. Arcade exports also embed their matching MAME core DLL. To change those settings after export, create a new EXE. The current player supports cartridge saves and fixed keyboard and controller mappings. Cartridge, arcade, and disc exports support shader presets.

## Supported systems

| System | Player or core | File types |
| --- | --- | --- |
| Flash | Ruffle | `.swf` |
| Game Boy, Game Boy Color, Game Boy Advance, Super Game Boy | mGBA | `.gb`, `.gbc`, `.gba`, `.sgb` |
| NES and Famicom cartridges | Nestopia | `.nes`, `.unf`, `.unif` |
| Super Nintendo and Super Famicom cartridges | Snes9x | `.sfc`, `.smc`, `.swc`, `.fig` |
| Atari 2600 cartridges | Stella | `.a26`, `.bin` |
| TurboGrafx-16 and PC Engine HuCards | Beetle PCE or Beetle PCE Fast | `.pce` |
| SuperGrafx HuCards | Beetle PCE | `.sgx` |
| Sega Genesis / Mega Drive | Genesis Plus GX (default) or PicoDrive | `.md`, `.gen`, `.smd`, `.bin`, `.68k` (both), `.mdx` (Genesis Plus GX) |
| Sega 32X | PicoDrive | `.32x`, `.bin` |
| Nintendo GameCube | Dolphin | `.rvz`, `.iso`, `.gcm`, `.gcz` |
| Sega Dreamcast | Flycast | `.chd`, `.gdi`, `.cue`, `.cdi`, `.m3u` |
| Sony PlayStation | SwanStation or PCSX ReARMed | `.chd`, `.cue`, `.m3u`, `.pbp`, `.iso` |
| Sony PlayStation Portable | PPSSPP | `.iso`, `.cso`, `.chd`, `.pbp` |
| Arcade ROM sets | MAME (Current) - 289, MAME (2016) - 174, or MAME 2003-Plus - 0.78+ (b713018) | Full non-merged `.zip` |

NES, Famicom, and standard SNES and Atari 2600 cartridges use the first controller and require no BIOS. Snes9x exports support single-ROM cartridges. Satellaview, Sufami Turbo, and external MSU-1 files are outside this workflow. Famicom Disk System images (`.fds`) require firmware and are outside the current export support. PC Engine and SuperGrafx HuCards need no BIOS. TurboGrafx-CD, PC Engine CD, and Sega CD are outside the current export support. Genesis and 32X cartridge exports require no separate BIOS.

## Run the injector

- Use 64-bit Windows with [Microsoft .NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0) installed. The .NET SDK may also be used.
- Extract the complete release folder and open `Project Living Room.exe`. When running from a source build, it will build to `build/`. Keep the EXE with its adjacent DLL and JSON files and the `Players` and `Resources` folders.
- If you are missing the .NET 10 Desktop Runtime please download it using the link above, or the link will be provided to you upon attempting to run Project Living Room.

Exported games run on 64-bit Windows without the .NET Desktop Runtime, the injector, or a separate emulator install. Cartridge and arcade exports use the native SDL3 player. Disc exports carry the RetroArch graphics runtime and the selected Libretro core.

## Export a game

1. Open **Open Rom**, choose the system, then select a cartridge image or ZIP. The systems are listed alphabetically. For a cartridge ZIP, the injector lists only entries with formats supported by the selected system. If one entry matches, it opens directly. If several match, choose the game from the list.
2. Choose the emulator settings you want baked into this export. The system you selected determines which cores are available. When multiple cores support the selected file, use the **Emulator** dropdown. Genesis cartridges default to Genesis Plus GX and `.pce` defaults to Beetle PCE. Switching cores restores each core's settings from the current session.
3. For mGBA, optionally use **Browse BIOS** to provide a BIOS for the hardware model shown. Use **Remove** to clear the bios if the current version is unwanted. The bios is verified against the current emulator's requirements, so refer to the original emulator's documentation for bios hashes and usage.
4. Optionally use **Browse Icon** to pick a PNG, JPG, JPEG, BMP, or GIF for the game EXE's icon.
5. Under **Save executable to**, enter a path or use **Browse**. Choose **Create EXE** and launch the resulting file.

Use **Save…** beside the **Preset** dropdown to name a reusable set of emulator and playback settings. Saving under the same name replaces that preset. Select a preset and click **Load** to apply it, or click **Delete** and confirm to remove it. Each emulator has its own presets, which are available after restarting the injector. Set the window title, BIOS file, icon, and export path separately from the preset.

Use cartridge images, BIOS files, and artwork you have permission to use. Check the rights to those assets before sharing a generated EXE.

## Use shaders in a game export

Open a game and choose **Shaders**. The injector looks for RetroArch's configured shader directory. Use **Browse Folder…** to select a library, **Open Preset…** to open an existing preset elsewhere, or **Download Slang Shaders…** or **Download GLSL Shaders…** to install the library for the selected renderer into Project Living Room's local data folder. You can browse the original categories or search by preset name or folder.

Select a preset to inspect its passes and adjust the parameters it exposes. **Save As…** saves a copy in **My Presets**. Choose **Use Preset** to activate the current settings for the export, or **Turn Off** to export without a shader. Cartridge and arcade exports use Slang presets through Direct3D 11. RetroArch disc exports use Slang with the supported Direct3D 11 and Vulkan configurations, or GLSL with the OpenGL configuration. Presets that rely on dynamic paths such as game-specific bezel wildcards need a preset with fixed paths for export.

The export embeds the active preset, its referenced shader code and textures, and license notices found with those files. Review the applicable licenses before embedding or sharing a shader. Exported games do not need access to the shader library. Cartridge and arcade exports with an active Slang preset also include the librashader runtime. They fall back to the regular renderer with a warning if the shader or Direct3D 11 cannot start.

## Export an arcade game

Choose **Open Rom → Arcade** and select a full non-merged ZIP up to 32 MiB using its original MAME set filename. Pick **MAME (Current) - 289** for 0.289 ROM sets, **MAME (2016) - 174** for 0.174 ROM sets, or **MAME 2003-Plus - 0.78+ (b713018)** for sets that match the pinned 2003-Plus core. The 2003-Plus ROM set includes changes beyond stock MAME 0.78. The injector compares the files in the ZIP against the selected revision's database. A failed check keeps the ZIP open and disables **Create EXE** so you can select the other revision and recheck. Games that require a CHD are outside this workflow.

### Portable Flash exports

Under **Open Rom**, choose **Flash** and select a `.swf` file up to 256 MiB. Choose **Windowed** or **Fullscreen**, optionally add an icon, and select **Create EXE**. The EXE bundles the SWF and the official Ruffle 0.8.0 Windows x64 player. It extracts them to a temporary folder at launch and deletes that folder on normal exit. Flash exports have no shader controls.

Ruffle uses the game's Flash input handling. Flash local saves are stored per SWF under `%LOCALAPPDATA%\Project Living Room\Saves\Flash\`. Games that depend on additional files, a website, or a server may require those resources and may not run offline. Ruffle compatibility varies by game.

Ruffle is available under MIT or Apache 2.0. Its notices ship in the injector and each Flash EXE. [Ruffle release and source](https://github.com/ruffle-rs/ruffle/releases/tag/v0.8.0)

### Portable disc exports

Under **Open Rom**, choose your disc system and select the disc image, cue sheet, GDI, or playlist. Keep a CUE or GDI together with its track files before exporting. For a PlayStation or Dreamcast multi-disc game, open an M3U that lists discs by relative filename and use **F1 → Disc Control** to change discs in the exported game.

The game launcher, pinned Libretro core, RetroArch runtime, required system assets, and disc files are stored in one EXE. It copies them to a unique Windows temporary folder when launched and removes that folder when the runtime exits. Large games need temporary free space roughly equal to the EXE size. The complete export is capped at **3 GiB**. Use a compressed format supported by your core if the injector reaches that cap.

The disc runtime keeps saves by game and core under `%LOCALAPPDATA%\Project Living Room\Saves\`. Its startup log is `player.log` in that same game save folder. Portable disc exports use RetroArch for graphics and controller handling. Audio joins the shared Project Living Room Windows mixer session. Select a matching BIOS region and provide your own firmware for SwanStation. PCSX ReARMed and Flycast can use their built-in firmware emulation, and optionally accept verified BIOS files.


## Play an exported game

An SDL3-recognized gamepad can be plugged in before or during play. The first recognized controller is assigned to Player 1. Xbox, PlayStation, and other supported controllers map by button position through Libretro's RetroPad layout.

| Action | Keyboard |
| --- | --- |
| D-pad | Arrow keys |
| A / B | X / Z |
| L / R | Q / W |
| Start / Select | Enter / Backspace |
| Core license and source information in native exports | F1 |
| Close the game | Esc |

For Genesis and 32X, use **A**, **Z**, and **X** on the keyboard for the Sega **A**, **B**, and **C** buttons. With a six-button controller selected, **Q**, **Right Shift**, and **W** map to Sega **X**, **Y**, and **Z**. **Backspace** maps to Mode.

For Stella, use the arrow keys for the joystick, **Z** for Fire, **Enter** for Reset, and **Backspace** for Select. Paddle games can use the D-pad or an analog stick. Atari 2600 .a26 and .bin cartridges can also be opened from ZIP archives.

Battery-backed saves are stored in `%LOCALAPPDATA%\Project Living Room\Saves\` in the subfolder named for the core (such as `mGBA`, `Nestopia`, or `Beetle PCE`). The save filename is based on the ROM contents, so exports built from the same ROM share a save for that Windows user. Arcade games use the MAME revision and ROM-set name under `%LOCALAPPDATA%\Project Living Room\Saves\MAME\`. Cartridge, arcade, and disc exports use the same Project Living Room session in the Windows Audio Mixer, including its volume and mute settings. Re-export older disc games to pick up the shared session.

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

To rebuild the bundled disc frontend itself, run `Source/Rebuild-DiscRuntime.ps1` with Git Bash, Windows GNU Make, and LLVM-MinGW available. The ordinary injector build copies the existing runtime archive. The matching RetroArch release source and Project Living Room patch are in `Resources/Disc/`.

## Help and credits

Use **Help → About** for the injector version and **Help → Credits** for third-party attribution, license information, and links to the matching emulator source. The Help menu also has GitHub and Discord links.

mGBA is developed by Jeffrey Pfau and contributors under the [Mozilla Public License 2.0](https://www.mozilla.org/MPL/2.0/). Nestopia credits Martin Freij, the Nestopia UE contributors, and Rupert Carmichael and is licensed under the [GNU GPL v2 or later](https://github.com/libretro/nestopia/blob/d071ee07c39b5501bb7de5122beae05e11649fc6/README). Distributing a Nestopia-based game EXE or an injector package containing its player template requires GPL-compliant distribution of the linked player, including access to its complete corresponding source. Snes9x permits noncommercial distribution with its license and copyright notices. The linked SNES player also includes the LGPL-licensed snes_ntsc filter, whose distribution terms apply alongside the Snes9x license. Releases and exported games that include Snes9x are subject to these terms. [Snes9x license](https://github.com/libretro/snes9x/blob/af870e0e46e02c64818d02db221040cc06d4aafc/LICENSE)

Stella credits Bradford W. Mott, Stephen Anthony, and the Stella Team and uses the [GNU GPL v2 or later](https://github.com/libretro/stella2023/blob/9bb2ed4063bab39342e4a1e7a8547a63e90b7b25/Copyright.txt). Distributing its linked player requires the complete corresponding source, including the player and its build files.

Beetle PCE and Beetle PCE Fast are Libretro ports from the Mednafen project. The [Beetle PCE license](https://github.com/libretro/libretro-core-info/blob/master/mednafen_pce_libretro.info) is GPLv2 or later, and [Beetle PCE Fast](https://github.com/libretro/beetle-pce-fast-libretro/blob/master/COPYING) uses GPLv2. Distribution of either linked player requires its matching complete corresponding source, including the player and build files.

SDL3 is distributed under the [zlib license](https://www.libsdl.org/license.php). The injector background is [Synthetic Wood](https://polyhaven.com/a/synthetic_wood) by Charlotte Baglioni and Dario Barresi, published by Poly Haven under CC0.

MAME Current and MAME 2016 are GPLv2 or later. Distributing either player requires the applicable license notices and complete matching source, including the Project Living Room player and its build files. [MAME license](https://docs.mamedev.org/license.html)

MAME 2003-Plus uses the classic MAME non-commercial license. Its notice includes the exact core source revision and is included in exported EXEs. External sample packs are outside the arcade export workflow. [MAME 2003-Plus license](https://github.com/libretro/mame2003-plus-libretro/blob/b713018f26dcc26c68bbca8cbe1665fd21a42388/LICENSE.md)

Genesis Plus GX and PicoDrive use non-commercial licenses. Their notices and matching source archives are included in the injector's resources, and exported EXEs include the selected core's notices. The license terms apply when distributing either the injector package or an exported EXE containing these cores. [Genesis Plus GX license](https://github.com/libretro/Genesis-Plus-GX/blob/5d0164bc3f6795c84bc1f0035554743d14604acc/LICENSE.txt), [PicoDrive license](https://github.com/libretro/picodrive/blob/dbdec263599e9aed2a845899ee7e2c32ee74ef0c/COPYING)

Disc exports use RetroArch 1.22.2 with Project Living Room's shared WASAPI session and pinned Libretro builds of Dolphin, Flycast, SwanStation, PCSX ReARMed, and PPSSPP. Credits and exact core source references are included with the injector. Distribution of these runtimes is subject to their corresponding-source and notice requirements. [RetroArch license](https://github.com/libretro/RetroArch/blob/v1.22.2/COPYING)
