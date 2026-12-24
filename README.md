# Project Living Room

Project Living Room is a Windows app that packages game ROMs and their emulator settings into standalone game EXEs. Pick the emulator settings in the builder, export the game, and start it by double-clicking the EXE or a shortcut. You can also add the EXE to Steam as a non-Steam game.

Each exported EXE contains the native player, the ROM, and its settings, plus an optional BIOS and icon. To change those settings after export, create a new EXE. The current player supports cartridge saves and fixed keyboard and controller mappings. Shader presets are being worked on, however save states are not planned.

## Run the builder

- Use a supported 64-bit Windows system with the [Microsoft .NET 10 Desktop Runtime (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0). The .NET SDK also supplies the runtime.
- Extract the complete release folder and open `Project Living Room.exe`. When running from a source build, it is in `build/`. Keep the EXE with its adjacent DLL and JSON files and the `Players` and `Resources` folders.
- If the required runtime is missing, opening the EXE brings up Microsoft's .NET download prompt. Install the **Desktop Runtime** for **x64** and reopen the builder. If you dismiss the prompt or it is unavailable, use the download page above.

Exported games run on 64-bit Windows without the .NET Desktop Runtime, the builder, or a separate emulator install. The player and SDL3 are linked into each exported EXE.

## Export a game

1. Choose **File → Open ROM** and select a cartridge image. The builder selects an emulator based on its extension but will show a warning for unsupported file types.
2. Choose the emulator settings you want baked into this export.
3. Optionally use **Browse BIOS** to provide a BIOS for the hardware model shown. Use **Remove** to clear the bios if the current version is unwanted. The bios is verified against the current emulator's requirements, so refer to the original emulator's documentation for bios hashes and usage.
4. Optionally use **Browse Icon** to pick a PNG, JPG, JPEG, BMP, or GIF for the game EXE's icon.
5. Under **Save executable to**, enter a path or use **Browse**. Choose **Create EXE** and launch the resulting file.

Use cartridge images, BIOS files, and artwork you have permission to use. Check the rights to those assets before sharing a generated EXE.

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

Battery-backed saves are stored in `%LOCALAPPDATA%\Project Living Room\Saves\mGBA\`. The save filename is based on the ROM contents, so exports built from the same ROM share a save for that Windows user. All games exported using Project Living Room share the same ID in the Windows Audio Mixer so that sound adjustments will not reset between games.

## Build from source

Build on 64-bit Windows. Install the [.NET 10 SDK (x64)](https://dotnet.microsoft.com/en-us/download/dotnet/10.0), PowerShell, [CMake](https://cmake.org/download/) 3.22 or later, [Ninja](https://ninja-build.org/), and the x64 Windows [LLVM-MinGW UCRT toolchain](https://github.com/mstorsjo/llvm-mingw/releases). Put the tools on your PATH. The script accepts explicit paths through `-Cmake`, `-Ninja`, `-Clang`, and `-ClangXX` if needed.

Run the full build from the folder containing `Project Living Room.slnx`.

```powershell
& '.\Project Living Room\Source\Build.ps1'
```

The script builds the native player from the bundled mGBA and SDL3 source archives, generates the mGBA options catalog, and builds the WinForms builder into `build/`. Once the native player has been built, use the following command for builder-only changes.

```powershell
dotnet build '.\Project Living Room.slnx' --configuration Release
```

| Location | Contents |
| --- | --- |
| `Project Living Room/Source/` | WinForms builder, native player, and build scripts |
| `Project Living Room/Build Resources/` | Build inputs including the app icon, wood texture, and SDL3 source archive |
| `Project Living Room/Resources/` | Runtime resources copied into the build, including the mGBA source archive and third-party notices |
| `build/` | The completed build of Project Living Room |

## Help and credits

Use **Help → About** for the builder version and **Help → Credits** for third-party attribution, license information, and matching mGBA source. The Help menu also has GitHub and Discord links.

mGBA is developed by Jeffrey Pfau and contributors under the [Mozilla Public License 2.0](https://www.mozilla.org/MPL/2.0/). SDL3 is distributed under the [zlib license](https://www.libsdl.org/license.php). The builder background is [Synthetic Wood](https://polyhaven.com/a/synthetic_wood) by Charlotte Baglioni and Dario Barresi, published by Poly Haven under CC0.
