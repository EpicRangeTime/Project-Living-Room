using System.IO.Compression;
using System.Net.Http;
using System.Security;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace ProjectLivingRoom;

internal sealed record ShaderLibraryLocation(string Folder, string? RetroArchRoot);

internal sealed partial class ShaderLibrary(string? storagePath = null)
{
    private const string PackBaseUrl = "https://buildbot.libretro.com/assets/frontend/";
    private static readonly HttpClient Http = new();
    private readonly string dataDirectory = storagePath ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Project Living Room", "Shaders");

    internal PresetStore SavedPresets => new(Path.Combine(dataDirectory, "My Presets"));
    private PresetStore Preferences => new(dataDirectory);
    private string DownloadedFolder => Path.Combine(dataDirectory, "Library");

    internal ShaderLibraryLocation? Find()
    {
        if (Preferences.Read("preferences").TryGetValue("library", out var values) &&
            values.TryGetValue("path", out var path) && Directory.Exists(path))
            return new(path, values.GetValueOrDefault("root"));

        if (Directory.Exists(DownloadedFolder) && Directory.EnumerateDirectories(DownloadedFolder).Any())
            return new(DownloadedFolder, null);

        foreach (string retroArch in InstalledRetroArch())
        {
            string config = Path.Combine(retroArch, "retroarch.cfg");
            if (!File.Exists(config))
                config = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "retroarch.cfg");
            string? configured = File.Exists(config) ? File.ReadLines(config).Select(line => ShaderDirectory().Match(line))
                .FirstOrDefault(match => match.Success)?.Groups[1].Value : null;
            var location = LocateFolder(retroArch, configured);
            if (location is not null)
                return location;
        }
        return null;
    }

    internal ShaderLibraryLocation Choose(string folder)
    {
        for (var parent = new DirectoryInfo(folder); parent is not null; parent = parent.Parent)
        {
            if (File.Exists(Path.Combine(parent.FullName, "retroarch.exe")))
                return Remember(new(folder, parent.FullName));
        }
        return Remember(new(folder, null));
    }

    internal async Task<ShaderLibraryLocation> DownloadAsync(bool slang, CancellationToken cancellationToken)
    {
        string packName = slang ? "shaders_slang" : "shaders_glsl";
        string extension = slang ? ".slangp" : ".glslp";
        string destination = Path.Combine(DownloadedFolder, packName);
        if (Directory.Exists(destination))
            return Remember(new(DownloadedFolder, null));

        Directory.CreateDirectory(DownloadedFolder);
        string temporary = Path.Combine(dataDirectory, "download-" + Guid.NewGuid().ToString("N"));
        string archive = Path.Combine(temporary, "shaders.zip");
        string staging = Path.Combine(temporary, "library");
        Directory.CreateDirectory(temporary);
        try
        {
            using var response = await Http.GetAsync(PackBaseUrl + packName + ".zip", HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            response.EnsureSuccessStatusCode();
            await using (var input = await response.Content.ReadAsStreamAsync(cancellationToken))
            await using (var output = File.Create(archive))
                await input.CopyToAsync(output, cancellationToken);

            await Task.Run(() =>
            {
                using var zip = ZipFile.OpenRead(archive);
                if (zip.Entries.Count > 40_000 || zip.Entries.Sum(entry => entry.Length) > 512L * 1024 * 1024)
                    throw new InvalidDataException("The shader download exceeds the library size limit.");
                zip.ExtractToDirectory(staging);
                if (!Directory.EnumerateFiles(staging, "*" + extension, SearchOption.AllDirectories).Any())
                    throw new InvalidDataException("The download does not contain the requested shader library.");
                cancellationToken.ThrowIfCancellationRequested();
                try
                {
                    Directory.Move(staging, destination);
                }
                catch (IOException) when (Directory.Exists(destination))
                {
                    // Another injector completed the download first.
                }
            }, cancellationToken);
            return Remember(new(DownloadedFolder, null));
        }
        finally
        {
            Directory.Delete(temporary, recursive: true);
        }
    }

    internal static string[] ListPresets(string folder) => Directory.EnumerateFiles(folder, "*", new EnumerationOptions
    {
        RecurseSubdirectories = true,
        IgnoreInaccessible = true,
        AttributesToSkip = FileAttributes.ReparsePoint
    }).Where(ShaderPreset.IsPreset).Order(StringComparer.CurrentCultureIgnoreCase).ToArray();

    private ShaderLibraryLocation Remember(ShaderLibraryLocation location)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal) { ["path"] = location.Folder };
        if (location.RetroArchRoot is not null)
            values["root"] = location.RetroArchRoot;
        Preferences.Save("preferences", "library", values);
        return location;
    }

    private static ShaderLibraryLocation? LocateFolder(string retroArch, string? configured)
    {
        if (!string.IsNullOrWhiteSpace(configured) && !configured.Equals("default", StringComparison.OrdinalIgnoreCase))
        {
            try
            {
                string expanded = Environment.ExpandEnvironmentVariables(configured);
                string path = Path.GetFullPath(expanded.StartsWith(":/", StringComparison.Ordinal) ||
                    expanded.StartsWith(":\\", StringComparison.Ordinal) ? expanded[2..] : expanded, retroArch);
                if (Directory.Exists(path))
                    return new(path, retroArch);
            }
            catch (ArgumentException)
            {
                // The configured path is no longer valid.
            }
        }
        string fallback = Path.Combine(retroArch, "shaders");
        return Directory.Exists(fallback) ? new(fallback, retroArch) : null;
    }

    private static IEnumerable<string> InstalledRetroArch()
    {
        var folders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (RegistryHive hive in new[] { RegistryHive.CurrentUser, RegistryHive.LocalMachine })
        foreach (RegistryView view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var key = root.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\App Paths\retroarch.exe");
                if (key?.GetValue(null) is string path && File.Exists(path.Trim('"')))
                    folders.Add(Path.GetDirectoryName(path.Trim('"'))!);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or SecurityException)
            {
                // Manual folder selection remains available.
            }
        }
        return folders;
    }

    [GeneratedRegex("""^\s*video_shader_dir\s*=\s*"([^"]+)"\s*(?:#.*)?$""")]
    private static partial Regex ShaderDirectory();
}
