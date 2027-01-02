namespace ProjectLivingRoom;

internal sealed record Setting(string Key, string Label, string Default, string[] Choices);

internal sealed record CoreProfile(string Id, string Name, string[] Extensions, string? MameVersion = null, bool Disc = false)
{
    private static readonly CoreProfile[] Supported =
    [
        new("ruffle", "Ruffle", [".swf"]),
        new("mgba", "mGBA", [".gba", ".gb", ".gbc", ".sgb"]),
        new("nestopia", "Nestopia", [".nes", ".unf", ".unif"]),
        new("snes9x", "Snes9x", [".sfc", ".smc", ".swc", ".fig"]),
        new("stella", "Stella", [".a26", ".bin"]),
        new("beetle-pce", "Beetle PCE", [".pce", ".sgx"]),
        new("beetle-pce-fast", "Beetle PCE Fast", [".pce"]),
        new("genesis-plus-gx", "Genesis Plus GX", [".md", ".gen", ".smd", ".bin", ".68k", ".mdx"]),
        new("picodrive", "PicoDrive", [".md", ".gen", ".smd", ".bin", ".68k", ".32x"]),
        new("dolphin", "Dolphin", [".iso", ".gcm", ".rvz", ".gcz"], Disc: true),
        new("flycast", "Flycast", [".chd", ".gdi", ".cue", ".cdi", ".m3u"], Disc: true),
        new("swanstation", "SwanStation", [".chd", ".cue", ".m3u", ".pbp", ".iso"], Disc: true),
        new("pcsx_rearmed", "PCSX ReARMed", [".chd", ".cue", ".m3u", ".pbp", ".iso"], Disc: true),
        new("ppsspp", "PPSSPP", [".iso", ".cso", ".chd", ".pbp"], Disc: true),
        new("mame-289", "MAME (Current) - 289", [], "0.289"),
        new("mame-174", "MAME (2016) - 174", [], "0.174"),
        new("mame-2003-plus", "MAME 2003-Plus - 0.78+ (b713018)", [], "b713018")
    ];

    internal static IReadOnlyList<CoreProfile> SupportedCores => Supported;

    internal static CoreProfile[] ArcadeCores => Supported.Where(core => core.MameVersion is not null).ToArray();
    internal string PlayerPath => Path.Combine(AppContext.BaseDirectory, "Players",
        Disc ? "disc-player.exe" : MameVersion is null ? Id + "-player.exe" : "mame-player.exe");

    internal bool Flash => Id == "ruffle";

    internal bool Supports(string path) =>
        Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);
    internal string ArcadeDatabasePath => Path.Combine(AppContext.BaseDirectory, "Resources", "Mame", Id + ".zip");
    internal string ArcadeCorePath => Path.Combine(AppContext.BaseDirectory, "Resources", "Mame", Id + ".dll");

    internal string LicensePath => Path.Combine(AppContext.BaseDirectory, "Resources", "Licenses", Id + ".txt");

    internal BiosProfile? BiosFor(string extension, ReadOnlySpan<byte> rom, string? model) =>
        Id switch
        {
            "mgba" => BiosProfile.ForMgba(extension, rom, model),
            "swanstation" or "pcsx_rearmed" => BiosProfile.ForPlayStation(model),
            "flycast" => new("dc/dc_boot.bin", "Dreamcast", 2097152, "E10C53C2F8B90BAB96EAD2D368858623"),
            _ => null
        };

    internal IEnumerable<Setting> ReadSettings()
    {
        if (Flash)
            yield break;

        var path = Disc ? Path.Combine(AppContext.BaseDirectory, "Resources", "Disc", Id + "-options.tsv")
            : Path.Combine(AppContext.BaseDirectory, "Players", Id + "-options.tsv");
        if (Id is "swanstation" or "pcsx_rearmed")
            yield return new("player.psxRegion", "BIOS region", "North America", ["North America", "Europe", "Japan"]);
        if (MameVersion is not null && !File.Exists(path))
            yield break;

        if (Id == "genesis-plus-gx")
            yield return new("player.segaPad", "Controller type", "6 button pad", ["3 button pad", "6 button pad"]);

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
            if (Id == "genesis-plus-gx" && columns[0] is
                ("genesis_plus_gx_system_hw" or "genesis_plus_gx_bios" or "genesis_plus_gx_add_on"
                or "genesis_plus_gx_lock_on" or "genesis_plus_gx_system_bram" or "genesis_plus_gx_cart_bram"
                or "genesis_plus_gx_cart_size" or "genesis_plus_gx_cdda_volume" or "genesis_plus_gx_pcm_volume"
                or "genesis_plus_gx_cd_latency" or "genesis_plus_gx_cd_precache" or "genesis_plus_gx_gg_extra"
                or "genesis_plus_gx_lcd_filter" or "genesis_plus_gx_ym2413" or "genesis_plus_gx_ym2413_core"
                or "genesis_plus_gx_gun_input" or "genesis_plus_gx_gun_cursor" or "genesis_plus_gx_invert_mouse"
                or "genesis_plus_gx_frameskip" or "genesis_plus_gx_frameskip_threshold"
                or "genesis_plus_gx_show_advanced_audio_settings"))
                continue;
            if (Id == "genesis-plus-gx" && columns[0].StartsWith("genesis_plus_gx_sms_fm_", StringComparison.Ordinal))
                continue;
            if (Id == "picodrive" && columns[0] == "picodrive_input1")
                choices = choices.Where(choice => choice is "3 button pad" or "6 button pad").ToArray();
            if (Id == "picodrive" && columns[0] is
                ("picodrive_smstype" or "picodrive_smsmapper" or "picodrive_smstms"
                or "picodrive_ramcart" or "picodrive_ggghost" or "picodrive_smsfm" or "picodrive_input2"
                or "picodrive_drc" or "picodrive_frameskip" or "picodrive_frameskip_threshold"))
                continue;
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
