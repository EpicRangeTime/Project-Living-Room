using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Text;

namespace ProjectLivingRoom;

internal static class GameExporter
{
    private const int IconResource = 3;
    private const int RawDataResource = 10;
    private const int IconGroupResource = 14;

    internal static void Export(CoreProfile core, RomSource source, string output, Dictionary<string, string> settings,
        string? biosPath, GameIcon? icon = null, ShaderSelection? shader = null)
    {
        if (!File.Exists(core.PlayerPath))
            throw new FileNotFoundException($"The {core.Name} player is missing. Build it with Source\\Build.ps1.");
        if (string.Equals(output, core.PlayerPath, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(output, Environment.ProcessPath, StringComparison.OrdinalIgnoreCase) ||
            string.Equals(output, source.ContainerPath, StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("Choose a destination other than the injector, player template, or input file.");

        if (core.Flash)
        {
            if (shader is not null || biosPath is not null)
                throw new InvalidDataException("Flash exports do not support shaders or a BIOS.");

            var movie = FlashContent.ReadMovie(source);
            var frontend = File.ReadAllBytes(FlashContent.RuntimePath);
            var license = File.ReadAllBytes(core.LicensePath);
            var gameId = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(movie));
            var display = settings.GetValueOrDefault("player.display") == "Fullscreen" ? "Fullscreen"u8.ToArray() : "Windowed"u8.ToArray();
            WriteGame(core, output, icon, update =>
            {
                WriteResource(update, RawDataResource, 100, movie);
                WriteResource(update, RawDataResource, 101, display);
                WriteResource(update, RawDataResource, 102, license);
                WriteResource(update, RawDataResource, 104, frontend);
                WriteResource(update, RawDataResource, 106, Encoding.ASCII.GetBytes(gameId));
            });
            return;
        }

        if (shader is not null && !DiscPackage.SupportsShader(core, settings.GetValueOrDefault("swanstation_GPU_Renderer"), shader.Path))
            throw new InvalidDataException($"The active shader preset is incompatible with {core.Name} and its current renderer.");

        ShaderAsset[] shaderAssets = [];
        if (shader is not null)
        {
            try
            {
                shaderAssets = ShaderPreset.Load(shader).Package(shader);
            }
            catch (InvalidDataException error)
            {
                throw new ArgumentException($"Could not package the active shader preset. {error.Message}", error);
            }
        }
        if (core.Disc)
        {
            if (!core.Supports(source.FileName) || source.EntryName is not null)
                throw new InvalidDataException($"{core.Name} does not support this disc format.");
            WriteGame(core, output, icon, _ => { },
                path => DiscPackage.Append(path, core, source, settings, biosPath, shaderAssets));
            return;
        }

        string extension = source.Extension;
        bool arcade = core.MameVersion is not null;
        if (arcade ? !source.IsArcadeSet : !core.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase))
            throw new InvalidDataException($"{core.Name} does not support this file type.");

        byte[] rom = arcade ? source.ReadArcadeBytes(core) : source.ReadBytes();
        if (arcade)
        {
            settings["player.mameVersion"] = core.MameVersion!;
            settings["player.arcadeSet"] = source.Title.ToLowerInvariant();
        }

        byte[]? bios = null;
        if (biosPath is not null)
        {
            var profile = core.BiosFor(extension, rom, settings.GetValueOrDefault("mgba_gb_model"))
                ?? throw new InvalidDataException($"{core.Name} does not support embedding a BIOS for this game.");
            bios = profile.ReadValidated(biosPath);
            settings["player.bios"] = profile.FileName;
        }

        settings["player.gameId"] = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(rom));
        settings["player.extension"] = extension;
        var configuration = string.Join('\n', settings.Select(pair =>
            $"{pair.Key}\t{pair.Value.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ')}"));
        byte[]? shaderPackage = shaderAssets.Length == 0 ? null : NativeShaderPackage.Create(shaderAssets);
        WriteGame(core, output, icon, update =>
        {
            WriteResource(update, RawDataResource, 100, rom);
            WriteResource(update, RawDataResource, 101, Encoding.UTF8.GetBytes(configuration));
            WriteResource(update, RawDataResource, 102, File.ReadAllBytes(core.LicensePath));
            if (bios is not null)
                WriteResource(update, RawDataResource, 103, bios);
            if (arcade)
                WriteResource(update, RawDataResource, 104, File.ReadAllBytes(core.ArcadeCorePath));
            if (shaderPackage is not null)
                WriteResource(update, RawDataResource, 105, shaderPackage);
        });
    }

    private static void WriteGame(CoreProfile core, string output, GameIcon? icon, Action<IntPtr> resources,
        Action<string>? append = null)
    {
        var directory = Path.GetDirectoryName(output)!;
        var temporary = Path.Combine(directory, $".plr-{Guid.NewGuid():N}.exe");
        try
        {
            File.Copy(core.PlayerPath, temporary);
            var update = BeginUpdateResource(temporary, false);
            if (update == IntPtr.Zero)
                throw new Win32Exception();

            bool committed = false;
            try
            {
                resources(update);
                if (icon is not null)
                {
                    for (int i = 0; i < icon.Images.Length; i++)
                        WriteResource(update, IconResource, i + 1, icon.Images[i]);
                    WriteResource(update, IconGroupResource, 1, icon.Group);
                }
                bool succeeded = EndUpdateResource(update, false);
                committed = true;
                if (!succeeded)
                    throw new Win32Exception();
            }
            finally
            {
                if (!committed)
                    EndUpdateResource(update, true);
            }
            append?.Invoke(temporary);
            File.Move(temporary, output, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporary))
                File.Delete(temporary);
        }
    }

    private static void WriteResource(IntPtr handle, int type, int identifier, byte[] data)
    {
        if (!UpdateResource(handle, (IntPtr)type, (IntPtr)identifier, 0, data, (uint)data.Length))
            throw new Win32Exception();
    }

    [DllImport("kernel32.dll", EntryPoint = "BeginUpdateResourceW", SetLastError = true, CharSet = CharSet.Unicode)]
    private static extern IntPtr BeginUpdateResource(string path, [MarshalAs(UnmanagedType.Bool)] bool deleteExisting);

    [DllImport("kernel32.dll", EntryPoint = "UpdateResourceW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UpdateResource(IntPtr handle, IntPtr type, IntPtr name, ushort language, byte[] data, uint size);

    [DllImport("kernel32.dll", EntryPoint = "EndUpdateResourceW", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EndUpdateResource(IntPtr handle, [MarshalAs(UnmanagedType.Bool)] bool discard);
}
