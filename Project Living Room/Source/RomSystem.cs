namespace ProjectLivingRoom;

internal sealed record RomSystem(string Name, string[] Extensions, CoreProfile[] Cores)
{
    internal static IReadOnlyList<RomSystem> Available { get; } = new[]
    {
        new RomSystem("Arcade", [], CoreProfile.ArcadeCores),
        Cartridge("Atari 2600", [".a26", ".bin"], "stella"),
        Cartridge("Flash", [".swf"], "ruffle"),
        Cartridge("Game Boy", [".gb"], "mgba"),
        Cartridge("Game Boy Advance", [".gba"], "mgba"),
        Cartridge("Game Boy Color", [".gb", ".gbc"], "mgba"),
        Cartridge("Nintendo Entertainment System / Famicom", [".nes", ".unf", ".unif"], "nestopia"),
        Cartridge("Nintendo GameCube", [".iso", ".gcm", ".rvz", ".gcz"], "dolphin"),
        Cartridge("Sega Dreamcast", [".chd", ".gdi", ".cue", ".cdi", ".m3u"], "flycast"),
        Cartridge("Sony PlayStation", [".chd", ".cue", ".m3u", ".pbp", ".iso"], "swanstation", "pcsx_rearmed"),
        Cartridge("Sony PlayStation Portable", [".iso", ".cso", ".chd", ".pbp"], "ppsspp"),
        Cartridge("Sega 32X", [".32x", ".bin"], "picodrive"),
        Cartridge("Sega Genesis / Mega Drive", [".md", ".gen", ".smd", ".bin", ".68k", ".mdx"], "genesis-plus-gx", "picodrive"),
        Cartridge("Super Game Boy", [".sgb"], "mgba"),
        Cartridge("Super Nintendo Entertainment System / Super Famicom", [".sfc", ".smc", ".swc", ".fig"], "snes9x"),
        Cartridge("SuperGrafx", [".sgx"], "beetle-pce"),
        Cartridge("TurboGrafx-16 / PC Engine", [".pce"], "beetle-pce", "beetle-pce-fast"),
    }.OrderBy(system => system.Name, StringComparer.OrdinalIgnoreCase).ToArray();

    internal bool IsArcade => Cores[0].MameVersion is not null;

    internal bool IsDisc => Cores[0].Disc;
    internal bool IsFlash => Cores[0].Flash;

    internal string Filter => IsArcade ? "MAME ROM-set ZIP (*.zip)|*.zip"
        : IsFlash ? "Flash games (*.swf)|*.swf"
        : $"{(IsDisc ? "Disc images and playlists" : "Cartridge ROMs and ZIP archives")}|"
            + string.Join(';', (IsDisc ? Extensions.AsEnumerable() : Extensions.Append(".zip")).Select(extension => "*" + extension));

    internal bool Supports(string fileName) =>
        Extensions.Contains(Path.GetExtension(fileName), StringComparer.OrdinalIgnoreCase);

    private static RomSystem Cartridge(string name, string[] extensions, params string[] coreIds) =>
        new(name, extensions, coreIds.Select(id => CoreProfile.SupportedCores.Single(core => core.Id == id)).ToArray());
}

