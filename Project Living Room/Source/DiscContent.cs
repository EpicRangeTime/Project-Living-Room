using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ProjectLivingRoom;

internal sealed record DiscFile(string RelativePath, string Path, byte[]? Descriptor = null);

internal static partial class DiscContent
{
    internal static DiscFile[] GetFiles(RomSource source, CoreProfile core)
    {
        string root = Path.GetDirectoryName(source.ContainerPath)!;
        var files = new Dictionary<string, DiscFile>(StringComparer.OrdinalIgnoreCase);
        void Add(string relative, bool entryPoint)
        {
            relative = relative.Replace('\\', '/');
            ValidateRelative(relative);
            if (files.TryGetValue(relative, out var existing))
            {
                if (entryPoint && existing.Descriptor is null && !core.Supports(relative))
                    throw new InvalidDataException($"Unsupported disc format: {relative}");
                return;
            }

            string extension = Path.GetExtension(relative).ToLowerInvariant();
            if (entryPoint && !core.Supports(relative))
                throw new InvalidDataException($"Unsupported disc format: {relative}");
            string path = Path.Combine(root, relative);
            var info = new FileInfo(path);
            if (!info.Exists || info.Length == 0)
                throw new InvalidDataException($"Missing or empty disc file: {relative}");
            bool textDescriptor = entryPoint && extension is ".m3u" or ".cue" or ".gdi";
            if (!textDescriptor)
            {
                files.Add(relative, new(relative, path));
                return;
            }

            if (info.Length > 1024 * 1024)
                throw new InvalidDataException($"Disc descriptor is too large: {relative}");
            using var reader = new StreamReader(path, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
            var text = reader.ReadToEnd();
            files.Add(relative, new(relative, path, Encoding.UTF8.GetBytes(text)));
            var lines = text.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).ToArray();
            string parent = Path.GetDirectoryName(relative) ?? "";
            if (extension == ".m3u")
            {
                var entries = lines.Where(line => !line.StartsWith('#')).ToArray();
                if (entries.Length == 0 || entries.Any(entry => Path.GetExtension(entry).Equals(".m3u", StringComparison.OrdinalIgnoreCase)))
                    throw new InvalidDataException($"Choose a playlist with one or more disc images: {relative}");
                foreach (var name in entries)
                    AddReference(parent, name, entryPoint: true);
            }
            else if (extension == ".cue")
            {
                var tracks = lines.Where(line => line.StartsWith("FILE ", StringComparison.OrdinalIgnoreCase)
                    || line.StartsWith("FILE\t", StringComparison.OrdinalIgnoreCase)).ToArray();
                if (tracks.Length == 0)
                    throw new InvalidDataException($"The cue sheet has no tracks: {relative}");
                foreach (string line in tracks)
                    AddReference(parent, MatchFilename(CueFile().Match(line), relative), entryPoint: false);
            }
            else
            {
                if (lines.Length < 2 || !int.TryParse(lines[0], NumberStyles.None, CultureInfo.InvariantCulture, out int tracks)
                    || tracks != lines.Length - 1)
                    throw new InvalidDataException($"Invalid GDI track list: {relative}");
                foreach (var line in lines.Skip(1))
                    AddReference(parent, MatchFilename(GdiFile().Match(line), relative), entryPoint: false);
            }
        }

        void AddReference(string parent, string name, bool entryPoint)
        {
            ValidateRelative(name);
            Add(parent.Length == 0 ? name : $"{parent}/{name}", entryPoint);
        }

        Add(source.FileName, entryPoint: true);
        return files.Values.ToArray();
    }

    internal static void ValidateRelative(string name)
    {
        if (name.Length == 0 || name.Split('/', '\\').Any(part => part is "" or "." or ".."
            || part.EndsWith('.') || part.EndsWith(' ') || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0))
            throw new InvalidDataException($"Use a relative file path inside the package: {name}");
    }

    private static string MatchFilename(Match match, string descriptor)
    {
        if (!match.Success)
            throw new InvalidDataException($"Invalid track filename in {descriptor}.");
        return match.Groups[1].Success ? match.Groups[1].Value : match.Groups[2].Value.Trim();
    }

    [GeneratedRegex("^FILE\\s+(?:\"([^\"]+)\"|(.+?))\\s+\\S+$", RegexOptions.IgnoreCase)]
    private static partial Regex CueFile();

    [GeneratedRegex("^\\d+\\s+\\d+\\s+\\d+\\s+\\d+\\s+(?:\"([^\"]+)\"|(.+?))\\s+\\d+$")]
    private static partial Regex GdiFile();
}

