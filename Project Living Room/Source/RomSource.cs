using System.IO.Compression;

namespace ProjectLivingRoom;

internal sealed class RomSource
{
    internal const int MaxRomSize = 32 * 1024 * 1024;
    private readonly int entryIndex;

    private RomSource(string path, string fileName, int entryIndex, string? entryName)
    {
        ContainerPath = path;
        FileName = fileName;
        this.entryIndex = entryIndex;
        EntryName = entryName;
    }

    internal string ContainerPath { get; }
    internal string FileName { get; }
    internal string? EntryName { get; }
    internal bool IsArcadeSet => EntryName is null && IsZip(ContainerPath);
    internal string Extension => Path.GetExtension(FileName).ToLowerInvariant();
    internal string Title => Path.GetFileNameWithoutExtension(FileName);
    internal string DisplayName => EntryName is null ? FileName : $"{EntryName} ({Path.GetFileName(ContainerPath)})";

    internal string DefaultOutputPath
    {
        get
        {
            if (EntryName is null)
                return Path.ChangeExtension(ContainerPath, ".exe");

            // An archive entry can have characters that Windows cannot use in a filename.
            var invalid = Path.GetInvalidFileNameChars();
            var title = new string(Title.Select(character => invalid.Contains(character) ? '_' : character).ToArray())
                .Trim(' ', '.');
            return Path.Combine(Path.GetDirectoryName(ContainerPath) ?? string.Empty,
                (title.Length == 0 ? Path.GetFileNameWithoutExtension(ContainerPath) : title) + ".exe");
        }
    }

    internal static bool IsZip(string path) =>
        string.Equals(Path.GetExtension(path), ".zip", StringComparison.OrdinalIgnoreCase);

    internal static RomSource FromFile(string path) => new(path, Path.GetFileName(path), -1, null);

    internal static RomSource[] FindInZip(string path, RomSystem system)
    {
        using var archive = ZipFile.OpenRead(path);
        var candidates = new List<RomSource>();
        for (int index = 0; index < archive.Entries.Count; index++)
        {
            var entry = archive.Entries[index];
            var name = entry.FullName.Replace('\\', '/');
            var fileName = Path.GetFileName(name);
            if (fileName.Length == 0 || fileName.StartsWith("._", StringComparison.Ordinal)
                || name.StartsWith("__MACOSX/", StringComparison.OrdinalIgnoreCase)
                || entry.Length is <= 0 or > MaxRomSize
                || !system.Supports(fileName))
                continue;

            candidates.Add(new(path, fileName, index, entry.FullName));
        }

        return candidates.OrderBy(rom => rom.EntryName, StringComparer.OrdinalIgnoreCase).ToArray();
    }

    internal byte[] ReadHeader(int size) => Read((stream, length) =>
    {
        var header = new byte[Math.Min(size, length)];
        stream.ReadExactly(header);
        return header;
    });

    internal byte[] ReadBytes() => Read((stream, length) =>
    {
        var data = new byte[length];
        stream.ReadExactly(data);
        if (stream.ReadByte() != -1)
            throw new InvalidDataException("The ROM is larger than its reported size.");
        return data;
    });

    internal byte[] ReadArcadeBytes(CoreProfile core)
    {
        using var file = File.OpenRead(ContainerPath);
        var problem = ArcadeAudit.Verify(file, this, core, CancellationToken.None);
        if (problem is not null)
            throw new InvalidDataException(problem);
        int length = (int)file.Length;
        file.Position = 0;
        var data = new byte[length];
        file.ReadExactly(data);
        return data;
    }

    private T Read<T>(Func<Stream, int, T> read)
    {
        if (EntryName is null)
        {
            using var file = File.OpenRead(ContainerPath);
            return read(file, ValidateLength(file.Length));
        }

        using var archive = ZipFile.OpenRead(ContainerPath);
        if (entryIndex >= archive.Entries.Count || archive.Entries[entryIndex].FullName != EntryName)
            throw new InvalidDataException("The ZIP archive changed. Open it again to select a ROM.");

        var entry = archive.Entries[entryIndex];
        int length = ValidateLength(entry.Length);
        using var stream = entry.Open();
        return read(stream, length);
    }

    private static int ValidateLength(long length) =>
        length is > 0 and <= MaxRomSize ? (int)length
            : throw new InvalidDataException("Choose a non-empty cartridge ROM up to 32 MiB.");
}
