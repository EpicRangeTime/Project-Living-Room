using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;

namespace ProjectLivingRoom;

internal static class DiscPackage
{
    // Cap the complete file at the size previously tested with Windows' executable loader.
    internal const long MaxExecutableSize = 3L * 1024 * 1024 * 1024;

    internal static void Append(string executable, CoreProfile core, RomSource source,
        Dictionary<string, string> settings, string? biosPath, ShaderAsset[] shaderAssets)
    {
        var files = DiscContent.GetFiles(source, core);
        string root = Path.Combine(AppContext.BaseDirectory, "Resources", "Disc");
        using var runtime = ZipFile.OpenRead(Path.Combine(root, "retroarch.zip"));
        using var emulator = ZipFile.OpenRead(Path.Combine(root, core.Id + ".zip"));
        string systemPath = Path.Combine(root, core.Id + "-system.zip");
        using var system = File.Exists(systemPath) ? ZipFile.OpenRead(systemPath) : null;
        if (core.Id is "dolphin" or "ppsspp" && system is null)
            throw new InvalidDataException($"The {core.Name} system assets are missing.");

        var firmware = core.BiosFor(source.Extension, [], settings.GetValueOrDefault("player.psxRegion"));
        if (core.Id == "swanstation" && biosPath is null)
            throw new InvalidDataException("Select a PlayStation BIOS before exporting with SwanStation.");

        if (core.Id == "flycast" && biosPath is null)
            settings["reicast_hle_bios"] = "enabled";

        var embedded = new Dictionary<string, byte[]>(StringComparer.OrdinalIgnoreCase)
        {
            ["runtime/retroarch.cfg"] = Encoding.UTF8.GetBytes(FrontendSettings(core, settings, shaderAssets.Length != 0)),
            ["runtime/core-options.cfg"] = Encoding.UTF8.GetBytes(string.Join('\n', settings
                .Where(option => !option.Key.StartsWith("player.", StringComparison.Ordinal))
                .Select(option => $"{option.Key} = {Quote(option.Value)}"))),
            ["licenses/" + core.Id + ".txt"] = File.ReadAllBytes(core.LicensePath)
        };
        if (biosPath is not null && firmware is not null)
            embedded.Add("system/" + firmware.FileName, firmware.ReadValidated(biosPath));

        long contentLength = files.Sum(file => file.Descriptor?.LongLength ?? new FileInfo(file.Path).Length);
        if (contentLength >= MaxExecutableSize)
            throw new InvalidDataException("The disc content exceeds the 3 GiB EXE limit. Use a supported compressed disc image.");

        using var output = new FileStream(executable, FileMode.Open, FileAccess.Write, FileShare.None);
        using var writer = new BinaryWriter(output, Encoding.UTF8, leaveOpen: true);
        using var gameHash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        output.Position = output.Length;
        long start = output.Position;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var buffer = new byte[1024 * 1024];

        void Add(string name, Stream stream, long length, bool content = false)
        {
            DiscContent.ValidateRelative(name);
            byte[] pathBytes = Encoding.UTF8.GetBytes(name);
            if (pathBytes.Length > 2048 || !used.Add(name))
                throw new InvalidDataException($"Duplicate or overly long package path: {name}");
            if (length < 0 || length > MaxExecutableSize - output.Position - pathBytes.Length - 32)
                throw new InvalidDataException("The complete disc package exceeds 3 GiB. Use a supported compressed disc image or a smaller game.");

            writer.Write(pathBytes.Length);
            writer.Write(length);
            writer.Write(pathBytes);
            if (content)
            {
                gameHash.AppendData(pathBytes);
                gameHash.AppendData(BitConverter.GetBytes(length));
            }

            for (long remaining = length; remaining > 0;)
            {
                int count = stream.Read(buffer, 0, (int)Math.Min(remaining, buffer.Length));
                if (count == 0)
                    throw new IOException($"The file changed during export: {name}");
                output.Write(buffer, 0, count);
                if (content)
                    gameHash.AppendData(buffer, 0, count);
                remaining -= count;
            }
            if (stream.ReadByte() != -1)
                throw new IOException($"The file changed during export: {name}");
        }

        void AddArchive(ZipArchive archive, string prefix)
        {
            foreach (var entry in archive.Entries.Where(entry => entry.Name.Length != 0))
            {
                using var stream = entry.Open();
                Add(prefix + entry.FullName.Replace('\\', '/'), stream, entry.Length);
            }
        }

        AddArchive(runtime, "runtime/");
        AddArchive(emulator, "runtime/");
        if (system is not null)
            AddArchive(system, "system/");
        foreach (var entry in embedded)
        {
            using var stream = new MemoryStream(entry.Value);
            Add(entry.Key, stream, stream.Length);
        }
        foreach (var asset in shaderAssets)
        {
            using var stream = new MemoryStream(asset.Contents);
            Add("runtime/shaders/" + asset.Name, stream, stream.Length);
        }
        foreach (var file in files)
        {
            using Stream stream = file.Descriptor is null ? File.OpenRead(file.Path) : new MemoryStream(file.Descriptor);
            Add("content/" + file.RelativePath, stream, stream.Length, content: true);
        }

        string dll = emulator.Entries.Single(entry => entry.Name.EndsWith("_libretro.dll", StringComparison.Ordinal)).Name;
        string id = Convert.ToHexString(gameHash.GetHashAndReset());
        string title = settings.GetValueOrDefault("player.title", source.Title).Replace('\r', ' ').Replace('\n', ' ');
        var launch = Encoding.UTF8.GetBytes($"{dll}\ncontent/{source.FileName}\n{core.Id}\n{id}\n{title}\n");
        using var launchStream = new MemoryStream(launch);
        Add("launch.txt", launchStream, launchStream.Length);
        writer.Write(start);
        writer.Write(used.Count);
        writer.Write("PLRDISC1"u8);
    }

    private static string FrontendSettings(CoreProfile core, Dictionary<string, string> options, bool shaderEnabled)
    {
        var settings = new Dictionary<string, string>
        {
            ["config_save_on_exit"] = "false",
            ["rgui_config_directory"] = "config",
            ["menu_driver"] = "rgui",
            ["audio_driver"] = "wasapi",
            ["audio_wasapi_exclusive_mode"] = "false",
            // The Windows MIDI synth opens its own per-process mixer session.
            ["midi_driver"] = "null",
            ["video_driver"] = VideoDriver(core, options.GetValueOrDefault("swanstation_GPU_Renderer")),
            ["video_shader_enable"] = shaderEnabled ? "true" : "false",
            ["video_fullscreen"] = options.GetValueOrDefault("player.display") == "Fullscreen" ? "true" : "false",
            ["video_scale"] = options.GetValueOrDefault("player.scale", "3").TrimEnd('×'),
            ["global_core_options"] = "true",
            ["game_specific_options"] = "false",
            ["history_list_enable"] = "false",
            ["quit_press_twice"] = "false",
            ["pause_nonactive"] = "true",
            ["input_exit_emulator"] = "escape",
            ["input_menu_toggle"] = "f1",
            ["input_player1_a"] = "x",
            ["input_player1_b"] = "z",
            ["input_player1_l"] = "q",
            ["input_player1_r"] = "w",
            ["input_player1_start"] = "enter",
            ["input_player1_select"] = "backspace",
            ["input_player1_x"] = "rshift",
            ["input_player1_y"] = "a"
        };
        return string.Join('\n', settings.Select(pair => $"{pair.Key} = {Quote(pair.Value)}")) + '\n';
    }

    internal static bool SupportsShader(CoreProfile core, string? renderer, string path) =>
        !core.Flash && Path.GetExtension(path).Equals(ShaderExtension(core, renderer), StringComparison.OrdinalIgnoreCase);

    internal static string ShaderExtension(CoreProfile core, string? renderer) =>
        core.Disc && VideoDriver(core, renderer) == "gl" ? ".glslp" : ".slangp";

    private static string VideoDriver(CoreProfile core, string? renderer) =>
        core.Id switch
        {
            "dolphin" => "d3d11",
            "swanstation" => renderer switch
            {
                "Vulkan" => "vulkan",
                "D3D11" => "d3d11",
                _ => "gl"
            },
            _ => "gl"
        };

    private static string Quote(string value) => "\"" + value.Replace('"', '\'').Replace('\r', ' ').Replace('\n', ' ') + "\"";
}

