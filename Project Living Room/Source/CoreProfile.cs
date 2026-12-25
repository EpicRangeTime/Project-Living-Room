namespace ProjectLivingRoom;

internal sealed record Setting(string Key, string Label, string Default, string[] Choices);

internal sealed record CoreProfile(string Id, string Name, string[] Extensions, string? MameVersion = null)
{
    private static readonly CoreProfile[] Supported =
    [
        new("mgba", "mGBA", [".gba", ".gb", ".gbc", ".sgb"]),
        new("nestopia", "Nestopia", [".nes", ".unf", ".unif"]),
        new("snes9x", "Snes9x", [".sfc", ".smc", ".swc", ".fig"]),
        new("stella", "Stella", [".a26", ".bin"]),
        new("beetle-pce", "Beetle PCE", [".pce", ".sgx"]),
        new("beetle-pce-fast", "Beetle PCE Fast", [".pce"]),
        new("mame-289", "MAME (Current) - 289", [], "0.289"),
        new("mame-174", "MAME (2016) - 174", [], "0.174"),
        new("mame-2003-plus", "MAME 2003-Plus - 0.78+ (b713018)", [], "b713018")
    ];

    internal static IReadOnlyList<CoreProfile> SupportedCores => Supported;

    internal static CoreProfile[] ForPath(string path)
    {
        string extension = Path.GetExtension(path);
        return Supported.Where(core => core.Extensions.Contains(extension, StringComparer.OrdinalIgnoreCase)).ToArray();
    }

    internal static string RomFilter
    {
        get
        {
            var patterns = string.Join(';', Supported.SelectMany(core => core.Extensions).Distinct()
                .Append(".zip").Select(extension => "*" + extension));
            return $"ROM files and ZIP archives|{patterns}|All files (*.*)|*.*";
        }
    }

    internal static CoreProfile[] ArcadeCores => Supported.Where(core => core.MameVersion is not null).ToArray();
    internal string PlayerPath => Path.Combine(AppContext.BaseDirectory, "Players",
        MameVersion is null ? Id + "-player.exe" : "mame-player.exe");
    internal string ArcadeDatabasePath => Path.Combine(AppContext.BaseDirectory, "Resources", "Mame", Id + ".zip");
    internal string ArcadeCorePath => Path.Combine(AppContext.BaseDirectory, "Resources", "Mame", Id + ".dll");

    internal string LicensePath => Path.Combine(AppContext.BaseDirectory, "Resources", "Licenses", Id + ".txt");

    internal BiosProfile? BiosFor(string extension, ReadOnlySpan<byte> rom, string? model) =>
        Id == "mgba" ? BiosProfile.ForMgba(extension, rom, model) : null;

    internal IEnumerable<Setting> ReadSettings()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Players", Id + "-options.tsv");
        if (MameVersion is not null && !File.Exists(path))
            yield break;

        foreach (var line in File.ReadLines(path))
        {
            var columns = line.Split('\t');
            if (columns.Length < 3 || string.IsNullOrEmpty(columns[0]))
                throw new InvalidDataException($"Invalid {Name} settings catalog.");
            if (Id == "mgba" && columns[0] == "mgba_use_bios")
                continue;
            var choices = columns[3..];
            if (Id == "nestopia")
            {
                if (columns[0] is "nestopia_fds_auto_insert" or "nestopia_fds_savefile_format"
                    or "nestopia_audio_vol_fds" or "nestopia_select_adapter"
                    or "nestopia_arkanoid_device" or "nestopia_arkanoid_paddle_range"
                    or "nestopia_zapper_device" or "nestopia_show_crosshair"
                    or "nestopia_show_advanced_av_settings")
                    continue;
                if (columns[0] == "nestopia_palette")
                    choices = choices.Where(choice => choice != "custom").ToArray();
            }
            if (Id == "snes9x" && (columns[0] is "snes9x_show_lightgun_settings" or "snes9x_lightgun_mode"
                    or "snes9x_msu1_enhanced_audio" or "snes9x_show_advanced_av_settings"
                || columns[0].StartsWith("snes9x_superscope_", StringComparison.Ordinal)
                || columns[0].StartsWith("snes9x_justifier", StringComparison.Ordinal)
                || columns[0].StartsWith("snes9x_rifle_", StringComparison.Ordinal)))
                continue;
            if (Id == "stella")
            {
                if (columns[0] is "stella_paddle_mouse_sensitivity" or "stella_lightgun_crosshair")
                    continue;
                if (columns[0] == "stella_palette")
                    choices = choices.Where(choice => choice != "user").ToArray();
            }
            if (Id is "beetle-pce" or "beetle-pce-fast")
            {
                string prefix = Id == "beetle-pce" ? "pce_" : "pce_fast_";
                string key = columns[0].StartsWith(prefix, StringComparison.Ordinal)
                    ? columns[0][prefix.Length..] : columns[0];
                if (key.StartsWith("cd", StringComparison.Ordinal)
                    || key.StartsWith("adpcm", StringComparison.Ordinal)
                    || key is "arcadecard" or "mouse_sensitivity" or "multitap"
                    or "default_joypad_type_p2" or "default_joypad_type_p3"
                    or "default_joypad_type_p4" or "default_joypad_type_p5"
                    or "show_advanced_input_settings")
                    continue;
            }
            if (MameVersion is not null)
            {
                string key = columns[0][(columns[0].IndexOf('_') + 1)..];
                if (key.StartsWith("softlist", StringComparison.Ordinal)
                    || key.StartsWith("boot_", StringComparison.Ordinal)
                    || key is "media_type" or "mame_paths_enable" or "saves" or "auto_save"
                    or "read_config" or "write_config" or "cheats_enable" or "mouse_enable"
                    or "lightgun_mode" or "lightgun_offscreen_mode" or "alternate_renderer" or "altres")
                    continue;
            }
            yield return new(columns[0], columns[1], columns[2], choices);
        }
    }
}
