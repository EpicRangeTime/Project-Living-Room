using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace ProjectLivingRoom;

internal sealed record ShaderSelection(string Name, string Path, string? RetroArchRoot,
    IReadOnlyDictionary<string, decimal> Overrides)
{
    internal Dictionary<string, string> SaveValues()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal) { ["path"] = Path };
        if (RetroArchRoot is not null)
            values["root"] = RetroArchRoot;
        foreach (var (key, value) in Overrides)
            values.Add("parameter." + key, value.ToString(CultureInfo.InvariantCulture));
        return values;
    }

    internal static ShaderSelection? Restore(string name, IReadOnlyDictionary<string, string> values)
    {
        if (!values.TryGetValue("path", out var path) || !ShaderPreset.IsPreset(path))
            return null;

        var overrides = new Dictionary<string, decimal>(StringComparer.Ordinal);
        foreach (var (key, value) in values)
        {
            if (key.StartsWith("parameter.", StringComparison.Ordinal) &&
                decimal.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal number))
                overrides[key[10..]] = number;
        }
        return new(name, path, values.GetValueOrDefault("root"), overrides);
    }
}

internal sealed record ShaderParameter(string Id, string Label, decimal Default, decimal Minimum, decimal Maximum, decimal Step);
internal sealed record ShaderPass(string Name, ShaderParameter[] Parameters);
internal sealed record ShaderAsset(string Name, byte[] Contents);

internal sealed partial class ShaderPreset
{
    private const int MaxFiles = 512;
    private const int MaxTextSize = 4 * 1024 * 1024;
    private const long MaxAssetBytes = 128L * 1024 * 1024;

    private readonly string extension;
    private readonly string? retroArchRoot;
    private readonly Dictionary<string, PresetValue> settings = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ShaderParameter> parameters = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SourceFile> sources = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> textures = new(StringComparer.Ordinal);
    private readonly HashSet<string> presetFiles = new(StringComparer.OrdinalIgnoreCase);
    private readonly List<ShaderPass> passes = [];

    private sealed record PresetValue(string Path, string Value);
    private sealed record SourceFile(string PackagePath, string Text, ShaderParameter[] Parameters);

    private ShaderPreset(string extension, string? retroArchRoot)
    {
        this.extension = extension;
        this.retroArchRoot = retroArchRoot;
    }

    internal IReadOnlyList<ShaderPass> Passes => passes;
    internal string PresetPath => "active" + extension;
    internal static bool IsPreset(string path) => Path.GetExtension(path).ToLowerInvariant() is ".slangp" or ".glslp";

    internal static ShaderPreset Load(ShaderSelection selection)
    {
        string path = Path.GetFullPath(selection.Path);
        if (!IsPreset(path))
            throw new InvalidDataException("Choose a RetroArch Slang or GLSL shader preset.");
        var result = new ShaderPreset(Path.GetExtension(path).ToLowerInvariant(), selection.RetroArchRoot);
        if (!result.ReadPreset(path, parametersOnly: false, new(StringComparer.OrdinalIgnoreCase)))
            throw new InvalidDataException("The preset does not reference a full shader preset.");
        result.ReadPasses();
        result.ReadTextures();
        return result;
    }

    internal decimal GetValue(ShaderParameter parameter) =>
        Math.Clamp(settings.TryGetValue(parameter.Id, out var entry) ? Number(entry.Value) : parameter.Default,
            parameter.Minimum, parameter.Maximum);

    internal ShaderAsset[] Package(ShaderSelection selection)
    {
        var assets = new List<ShaderAsset>();
        var rewritten = settings.ToDictionary(p => p.Key, p => p.Value.Value, StringComparer.Ordinal);
        var activeKeys = Enumerable.Range(0, passes.Count).Select(i => "shader" + i).ToHashSet(StringComparer.Ordinal);
        foreach (var key in rewritten.Keys.Where(key => PassPath().IsMatch(key) && !activeKeys.Contains(key)).ToArray())
            rewritten.Remove(key);
        for (int i = 0; i < passes.Count; ++i)
        {
            var pass = settings["shader" + i];
            rewritten["shader" + i] = sources[Resolve(pass.Path, pass.Value)].PackagePath;
        }

        long total = 0;
        var texturePaths = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (key, path) in textures)
        {
            if (!texturePaths.TryGetValue(path, out var packagePath))
            {
                packagePath = $"textures/texture-{texturePaths.Count}{Path.GetExtension(path).ToLowerInvariant()}";
                texturePaths.Add(path, packagePath);
                Add(packagePath, ReadBounded(path, MaxAssetBytes - total));
            }
            rewritten[key] = packagePath;
        }
        foreach (var (key, value) in selection.Overrides)
        {
            if (parameters.TryGetValue(key, out var parameter))
                rewritten[key] = Math.Clamp(value, parameter.Minimum, parameter.Maximum).ToString(CultureInfo.InvariantCulture);
        }

        foreach (var source in sources.Values)
            Add(source.PackagePath, Encoding.UTF8.GetBytes(source.Text));
        Add(PresetPath, Encoding.UTF8.GetBytes(string.Join('\n', rewritten.Select(p =>
            $"{p.Key} = \"{p.Value}\"")) + "\n"));

        int noticeIndex = 0;
        foreach (string notice in FindNotices())
            Add($"notices/{++noticeIndex}-{Path.GetFileName(notice)}", ReadBounded(notice, Math.Min(MaxTextSize, MaxAssetBytes - total)));
        return assets.ToArray();

        void Add(string name, byte[] contents)
        {
            total += contents.LongLength;
            if (total > MaxAssetBytes)
                throw new InvalidDataException("The selected shader preset exceeds the 128 MiB shader package limit.");
            assets.Add(new(name, contents));
        }
    }

    private bool ReadPreset(string path, bool parametersOnly, HashSet<string> visiting)
    {
        if (visiting.Count >= 32 || !visiting.Add(path))
            throw new InvalidDataException($"Shader preset references are cyclic or too deeply nested: {Path.GetFileName(path)}.");
        if (presetFiles.Add(path) && presetFiles.Count > MaxFiles)
            throw new InvalidDataException("The selected shader preset references too many files.");

        var entries = new Dictionary<string, PresetValue>(StringComparer.Ordinal);
        var references = new List<string>();
        foreach (string line in ReadLines(path))
        {
            var reference = Reference().Match(line);
            if (reference.Success)
                references.Add(Resolve(path, reference.Groups[1].Value));
            else
            {
                var entry = Assignment().Match(line);
                if (entry.Success)
                    entries[entry.Groups[1].Value] = new(path,
                        entry.Groups[2].Success ? entry.Groups[2].Value : entry.Groups[3].Value);
                else if (line.TrimStart().StartsWith("#reference", StringComparison.Ordinal) ||
                    line.TrimStart().StartsWith("#include", StringComparison.Ordinal))
                    throw new InvalidDataException($"Unsupported shader preset directive in {Path.GetFileName(path)}.");
            }
        }

        var bases = references.Where(reference => !Path.GetExtension(reference).Equals(".params", StringComparison.OrdinalIgnoreCase)).ToArray();
        bool full = entries.ContainsKey("shaders");
        if (bases.Length > 1 || (bases.Length != 0 && (parametersOnly || full)))
            throw new InvalidDataException($"The preset must reference one shader chain: {Path.GetFileName(path)}.");
        if (bases.Length == 1)
        {
            if (!Path.GetExtension(bases[0]).Equals(extension, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("A referenced preset must use the same shader format.");
            full = ReadPreset(bases[0], false, visiting);
        }
        foreach (string reference in references.Where(reference =>
            Path.GetExtension(reference).Equals(".params", StringComparison.OrdinalIgnoreCase)))
            ReadPreset(reference, true, visiting);

        foreach (var (key, entry) in entries)
        {
            if (parametersOnly && (key == "shaders" || PassPath().IsMatch(key)))
                throw new InvalidDataException("A .params file cannot define a shader chain.");
            settings[key] = entry;
        }
        visiting.Remove(path);
        return full;
    }

    private void ReadPasses()
    {
        if (!settings.TryGetValue("shaders", out var count) ||
            !int.TryParse(count.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int passCount) ||
            passCount is < 1 or > 64)
            throw new InvalidDataException("A preset must have 1 to 64 shader passes.");

        for (int i = 0; i < passCount; ++i)
        {
            if (!settings.TryGetValue("shader" + i, out var entry))
                throw new InvalidDataException($"Shader pass {i + 1} is missing.");
            string path = Resolve(entry.Path, entry.Value);
            if (!Path.GetExtension(path).Equals(extension[..^1], StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"Shader pass {i + 1} uses a different format.");
            var source = ReadSource(path, new(StringComparer.OrdinalIgnoreCase));
            passes.Add(new(Path.GetFileNameWithoutExtension(path), source.Parameters));
        }
    }

    private SourceFile ReadSource(string path, HashSet<string> visiting)
    {
        if (sources.TryGetValue(path, out var existing))
            return existing;
        if (visiting.Count >= 32 || !visiting.Add(path))
            throw new InvalidDataException($"Shader includes are cyclic or too deeply nested: {Path.GetFileName(path)}.");
        if (sources.Count + visiting.Count > MaxFiles)
            throw new InvalidDataException("The selected shader preset references too many shader sources.");

        string suffix = Path.GetExtension(path).ToLowerInvariant();
        if (suffix is not (".slang" or ".glsl" or ".inc" or ".h" or ".cginc" or ".glslinc"))
            throw new InvalidDataException($"Unsupported shader source extension: {suffix}.");

        var text = new StringBuilder();
        var sourceParameters = new Dictionary<string, ShaderParameter>(StringComparer.Ordinal);
        foreach (string line in ReadLines(path))
        {
            string trimmed = line.TrimStart();
            var include = Include().Match(trimmed);
            if (include.Success)
            {
                string childPath = Resolve(path, include.Groups[2].Value);
                if (include.Groups[1].Value != "include" && !File.Exists(childPath))
                    continue;
                var child = ReadSource(childPath, visiting);
                foreach (var parameter in child.Parameters)
                    sourceParameters.TryAdd(parameter.Id, parameter);
                text.Append("#").Append(include.Groups[1].Value).Append(" \"")
                    .Append(Path.GetFileName(child.PackagePath)).AppendLine("\"");
                continue;
            }
            if (trimmed.StartsWith("#include", StringComparison.Ordinal) || trimmed.StartsWith("#pragma include_optional", StringComparison.Ordinal))
                throw new InvalidDataException($"Unsupported include in {Path.GetFileName(path)}.");

            var match = Parameter().Match(trimmed);
            if (match.Success)
            {
                var parameter = new ShaderParameter(match.Groups[1].Value, match.Groups[2].Value,
                    Number(match.Groups[3].Value), Number(match.Groups[4].Value), Number(match.Groups[5].Value),
                    match.Groups[6].Success ? Number(match.Groups[6].Value) : 0.01m);
                if (parameter.Minimum > parameter.Maximum || parameter.Default < parameter.Minimum ||
                    parameter.Default > parameter.Maximum || parameter.Step <= 0)
                    throw new InvalidDataException($"Invalid range for shader parameter {parameter.Id}.");
                if (parameters.TryGetValue(parameter.Id, out var previous) && previous != parameter)
                    throw new InvalidDataException($"Conflicting definitions for shader parameter {parameter.Id}.");
                parameters[parameter.Id] = parameter;
                sourceParameters.TryAdd(parameter.Id, parameter);
            }
            text.AppendLine(line);
        }
        visiting.Remove(path);
        var result = new SourceFile($"passes/source-{sources.Count}{suffix}", text.ToString(), sourceParameters.Values.ToArray());
        sources.Add(path, result);
        return result;
    }

    private void ReadTextures()
    {
        if (!settings.TryGetValue("textures", out var list))
            return;
        foreach (string key in list.Value.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!settings.TryGetValue(key, out var entry))
                throw new InvalidDataException($"Shader texture {key} is missing.");
            string path = Resolve(entry.Path, entry.Value);
            if (Path.GetExtension(path).ToLowerInvariant() is not (".png" or ".jpg" or ".jpeg" or ".tga" or ".bmp"))
                throw new InvalidDataException($"Unsupported shader texture format: {Path.GetFileName(path)}.");
            if (!File.Exists(path))
                throw new FileNotFoundException($"Shader texture is missing: {Path.GetFileName(path)}.");
            textures.TryAdd(key, path);
        }
        if (textures.Count > 64)
            throw new InvalidDataException("The selected shader preset references too many textures.");
    }

    private IEnumerable<string> FindNotices()
    {
        // Check the files' own source directories and their enclosing license directories.
        var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var notices = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string path in presetFiles.Concat(sources.Keys).Concat(textures.Values))
        {
            string folder = Path.GetDirectoryName(path)!;
            string root = NoticeRoot(folder);
            for (string? current = folder; current is not null; current = Path.GetDirectoryName(current))
            {
                if (visited.Add(current))
                {
                    foreach (string file in Directory.EnumerateFiles(current))
                    {
                        if (NoticeName().IsMatch(Path.GetFileName(file)) && notices.Add(file))
                            yield return file;
                    }
                }
                if (current.Equals(root, StringComparison.OrdinalIgnoreCase))
                    break;
            }
        }
    }

    private string NoticeRoot(string folder)
    {
        for (string? current = folder; current is not null; current = Path.GetDirectoryName(current))
        {
            if (current.Equals(retroArchRoot, StringComparison.OrdinalIgnoreCase) ||
                Path.GetFileName(current).ToLowerInvariant() is "shaders_slang" or "shaders_glsl")
                return current;
        }
        return folder;
    }

    private string Resolve(string referringFile, string value)
    {
        if (value.Length == 0 || Wildcard().IsMatch(value))
            throw new InvalidDataException($"The shader uses a dynamic file path: {value}.");
        if (value.StartsWith(":/", StringComparison.Ordinal) || value.StartsWith(":\\", StringComparison.Ordinal))
        {
            if (retroArchRoot is null)
                throw new InvalidDataException("This preset needs the RetroArch install folder to resolve its paths.");
            return Path.GetFullPath(value[2..], retroArchRoot);
        }
        return Path.GetFullPath(value, Path.GetDirectoryName(referringFile)!);
    }

    private static string[] ReadLines(string path) =>
        Encoding.UTF8.GetString(ReadBounded(path, MaxTextSize)).TrimStart('\uFEFF')
            .Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');

    private static byte[] ReadBounded(string path, long limit)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length > limit)
            throw new InvalidDataException($"Shader file exceeds its size limit: {Path.GetFileName(path)}.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static decimal Number(string text) =>
        decimal.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out decimal number) ? number
            : throw new InvalidDataException($"Invalid shader number: {text}.");

    [GeneratedRegex("""^\s*#reference\s+"([^"]+)"\s*(?://.*)?$""")]
    private static partial Regex Reference();

    [GeneratedRegex("""^\s*([A-Za-z0-9_.-]+)\s*=\s*(?:"([^"]*)"|([^\s#]+))\s*(?:(?:#|//).*)?$""")]
    private static partial Regex Assignment();

    [GeneratedRegex("""^#(include|pragma\s+include_optional)\s+"([^"]+)"\s*(?://.*)?$""")]
    private static partial Regex Include();

    [GeneratedRegex("""^#pragma\s+parameter\s+(\w+)\s+"([^"]+)"\s+(\S+)\s+(\S+)\s+(\S+)(?:\s+((?!//)\S+))?\s*(?://.*)?$""")]
    private static partial Regex Parameter();

    [GeneratedRegex(@"^shader\d+$")]
    private static partial Regex PassPath();

    [GeneratedRegex(@"\$[A-Z][A-Z0-9_-]*\$")]
    private static partial Regex Wildcard();

    [GeneratedRegex(@"^(?:licen[cs]e|copying|copyright|notices?|unlicense)(?:[.-][a-z0-9.-]+)?$", RegexOptions.IgnoreCase)]
    private static partial Regex NoticeName();
}
