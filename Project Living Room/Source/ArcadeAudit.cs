using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Xml;
using System.Xml.Linq;

namespace ProjectLivingRoom;

internal static class ArcadeAudit
{
    internal static string? Verify(RomSource source, CoreProfile core, CancellationToken token)
    {
        using var file = File.OpenRead(source.ContainerPath);
        return Verify(file, source, core, token);
    }

    internal static string? Verify(Stream file, RomSource source, CoreProfile core, CancellationToken token)
    {
        if (file.Length is <= 0 or > RomSource.MaxRomSize)
            return "Choose a non-empty arcade ZIP up to 32 MiB.";

        string setName = source.Title.ToLowerInvariant();
        if (setName.Length is 0 or > 64 || setName.Any(c => !(char.IsAsciiLetterOrDigit(c) || c == '_')))
            return "Use the original MAME ROM-set ZIP filename.";

        using var archive = new ZipArchive(file, ZipArchiveMode.Read, leaveOpen: true);
        var candidates = archive.Entries.Where(entry => entry.Name.Length > 0)
            .ToLookup(entry => (entry.Length, entry.Crc32));
        var (machine, devices) = ReadDatabase(core, setName, token);
        if (machine is null || Flag(machine, "isdevice") || Flag(machine, "isbios")
            || (string?)machine.Attribute("runnable") == "no")
            return $"{setName}.zip is not a runnable set in {core.Name}. Check the set name or select a different revision.";

        var requirements = new List<XElement>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        bool needsDisk = false;
        void Collect(XElement driver, string? inheritedBios = null)
        {
            if (!visited.Add((string)driver.Attribute("name")!))
                return;
            var biosSets = driver.Elements("biosset").ToArray();
            var defaultBios = biosSets.Any(bios => (string?)bios.Attribute("name") == inheritedBios)
                ? inheritedBios : (string?)(biosSets.FirstOrDefault(bios => Flag(bios, "default"))
                ?? biosSets.FirstOrDefault())?.Attribute("name");
            bool Required(XElement item) => !Flag(item, "optional") && (string?)item.Attribute("status") != "nodump"
                && (item.Attribute("bios") is null || (string?)item.Attribute("bios") == defaultBios);
            needsDisk |= driver.Elements("disk").Any(Required);
            requirements.AddRange(driver.Elements("rom").Where(Required));
            // The 2003-Plus DAT names board BIOS archives as non-runnable ROM parents.
            if (core.Id == "mame-2003-plus" && (string?)driver.Attribute("romof") is string parent
                && devices.TryGetValue(parent, out var biosResource))
                Collect(biosResource, defaultBios);

            foreach (var reference in driver.Elements("device_ref"))
            {
                if ((string?)reference.Attribute("name") is string name && devices.TryGetValue(name, out var device))
                    Collect(device);
            }
        }

        Collect(machine);
        if (needsDisk)
            return $"{core.Name} lists a required CHD for {setName}. CHD-based games cannot be exported.";

        var matchedHashes = new Dictionary<ZipArchiveEntry, string>();
        var missing = new List<string>();
        foreach (var rom in requirements.DistinctBy(item => ((string?)item.Attribute("size"),
            (string?)item.Attribute("crc"), (string?)item.Attribute("sha1"))))
        {
            token.ThrowIfCancellationRequested();
            string name = (string?)rom.Attribute("name") ?? "(unnamed ROM)";
            if (!long.TryParse((string?)rom.Attribute("size"), CultureInfo.InvariantCulture, out long length)
                || !uint.TryParse((string?)rom.Attribute("crc"), NumberStyles.HexNumber,
                    CultureInfo.InvariantCulture, out uint crc))
            {
                missing.Add(name);
                continue;
            }

            var expected = (string?)rom.Attribute("sha1");
            if (!candidates[(length, crc)].Any(entry =>
                VerifyEntry(entry, expected, matchedHashes, token)))
                missing.Add(name);
        }

        if (missing.Count == 0)
            return null;

        string examples = string.Join(", ", missing.Distinct().Take(4));
        return $"{core.Name} found {missing.Count} missing or mismatched ROM(s): {examples}. "
            + "Use a complete full non-merged ZIP or select a different revision.";
    }

    private static bool VerifyEntry(ZipArchiveEntry entry, string? expected, Dictionary<ZipArchiveEntry, string> hashes,
        CancellationToken token)
    {
        if (!hashes.TryGetValue(entry, out string? actual))
        {
            using var stream = entry.Open();
            using var sha1 = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
            var buffer = new byte[64 * 1024];
            long remaining = entry.Length;
            uint crc = uint.MaxValue;
            while (remaining > 0)
            {
                token.ThrowIfCancellationRequested();
                int count = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, remaining));
                if (count == 0)
                    return false;
                sha1.AppendData(buffer, 0, count);
                for (int index = 0; index < count; index++)
                    crc = (crc >> 8) ^ CrcTable[(byte)(crc ^ buffer[index])];
                remaining -= count;
            }
            if (stream.ReadByte() != -1 || ~crc != entry.Crc32)
                return false;
            actual = Convert.ToHexString(sha1.GetHashAndReset());
            hashes.Add(entry, actual);
        }
        return expected is null || actual.Equals(expected, StringComparison.OrdinalIgnoreCase);
    }

    private static readonly uint[] CrcTable = Enumerable.Range(0, 256).Select(value =>
    {
        uint crc = (uint)value;
        for (int bit = 0; bit < 8; bit++)
            crc = (crc >> 1) ^ ((crc & 1) != 0 ? 0xedb88320u : 0);
        return crc;
    }).ToArray();

    private static (XElement? Machine, Dictionary<string, XElement> Devices) ReadDatabase(
        CoreProfile core, string setName, CancellationToken token)
    {
        using var zip = ZipFile.OpenRead(core.ArcadeDatabasePath);
        using var contents = zip.Entries.Single().Open();
        using var reader = XmlReader.Create(contents, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore });
        reader.MoveToContent();
        if (reader.Name == "mame")
        {
            string build = reader.GetAttribute("build") ?? string.Empty;
            string version = core.MameVersion!;
            if (build != version && !build.StartsWith(version + " ", StringComparison.Ordinal)
                && !build.StartsWith(version + "(", StringComparison.Ordinal))
                throw new InvalidDataException($"The XML database does not match {core.Name}.");
        }
        else if (reader.Name != "datafile")
            throw new InvalidDataException("Invalid MAME XML database.");

        XElement? machine = null;
        var devices = new Dictionary<string, XElement>(StringComparer.Ordinal);
        reader.Read();
        while (!reader.EOF)
        {
            token.ThrowIfCancellationRequested();
            if (reader.NodeType == XmlNodeType.Element && reader.Depth == 1)
            {
                if (reader.Name == "header")
                {
                    using var header = reader.ReadSubtree();
                    string? description = (string?)XElement.Load(header).Element("description");
                    if (description?.EndsWith(" " + core.MameVersion, StringComparison.Ordinal) != true)
                        throw new InvalidDataException($"The DAT database does not match {core.Name}.");
                }
                else if (reader.Name is "machine" or "game")
                {
                    var name = reader.GetAttribute("name");
                    bool isDevice = reader.GetAttribute("isdevice") == "yes"
                        || (core.Id == "mame-2003-plus" && reader.GetAttribute("runnable") == "no");
                    if (name == setName || isDevice)
                    {
                        using var subtree = reader.ReadSubtree();
                        var record = XElement.Load(subtree);
                        if (name == setName)
                            machine = record;
                        if (isDevice && name is not null)
                            devices[name] = record;
                    }
                    else
                    {
                        reader.Skip();
                        continue;
                    }
                }
            }
            reader.Read();
        }

        return (machine, devices);
    }

    private static bool Flag(XElement item, string name) => (string?)item.Attribute(name) == "yes";
}
