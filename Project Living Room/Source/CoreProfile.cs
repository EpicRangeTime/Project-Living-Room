namespace ProjectLivingRoom;

internal sealed record Setting(string Key, string Label, string Default, string[] Choices);

internal sealed record CoreProfile(string Id, string Name, string[] Extensions)
{
    private static readonly CoreProfile[] Supported =
    [
        new("mgba", "mGBA", [".gba", ".gb", ".gbc", ".sgb"])
    ];

    internal static IReadOnlyList<CoreProfile> SupportedCores => Supported;

    internal static CoreProfile? ForPath(string path) => Supported.FirstOrDefault(core =>
        core.Extensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase));

    internal static string RomFilter
    {
        get
        {
            var patterns = string.Join(';', Supported.SelectMany(core => core.Extensions).Distinct()
                .Select(extension => "*" + extension));
            return $"ROM files ({patterns})|{patterns}|All files (*.*)|*.*";
        }
    }

    internal string PlayerPath => Path.Combine(AppContext.BaseDirectory, "Players", Id + "-player.exe");
    internal string LicensePath => Path.Combine(AppContext.BaseDirectory, "Resources", "Licenses", Id + ".txt");

    internal BiosProfile? BiosFor(string extension, ReadOnlySpan<byte> rom, string? model) =>
        Id == "mgba" ? BiosProfile.ForMgba(extension, rom, model) : null;

    internal IEnumerable<Setting> ReadSettings()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Players", Id + "-options.tsv");
        foreach (var line in File.ReadLines(path))
        {
            var columns = line.Split('\t');
            if (columns.Length < 3 || string.IsNullOrEmpty(columns[0]))
                throw new InvalidDataException($"Invalid {Name} settings catalog.");
            if (Id == "mgba" && columns[0] == "mgba_use_bios")
                continue;
            yield return new(columns[0], columns[1], columns[2], columns[3..]);
        }
    }
}
