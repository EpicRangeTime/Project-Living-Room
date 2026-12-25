using System.Text.Json;

namespace ProjectLivingRoom;

internal sealed class PresetStore(string directory)
{
    internal Dictionary<string, Dictionary<string, string>> Read(string coreId)
    {
        var presets = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);
        try
        {
            using var input = new FileStream(Path.Combine(directory, $"{coreId}.json"),
                FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            var stored = JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, string>>>(input)
                ?? throw new JsonException("The preset catalog must contain a JSON object.");
            foreach (var (name, settings) in stored)
            {
                if (settings is null || settings.Values.Any(value => value is null))
                    throw new JsonException($"The preset \"{name}\" contains invalid settings.");
                presets[name] = settings;
            }
        }
        catch (FileNotFoundException)
        {
        }
        catch (DirectoryNotFoundException)
        {
        }
        return presets;
    }

    internal string[] Save(string coreId, string name, Dictionary<string, string> settings) =>
        Update(coreId, name, settings);

    internal string[] Delete(string coreId, string name) => Update(coreId, name, null);

    private string[] Update(string coreId, string name, Dictionary<string, string>? settings)
    {
        using var writeLock = new Mutex(false, $@"Local\ProjectLivingRoom.Presets.{coreId}");
        try
        {
            if (!writeLock.WaitOne(TimeSpan.FromSeconds(2)))
                throw new IOException("Another copy of Project Living Room is updating presets. Try again.");
        }
        catch (AbandonedMutexException)
        {
            // The previous writer exited. The catalog is replaced only after a complete write.
        }

        try
        {
            var presets = Read(coreId);
            bool removed = presets.Remove(name);
            if (settings is not null)
                presets.Add(name, settings);
            else if (!removed)
                return presets.Keys.ToArray();

            Directory.CreateDirectory(directory);
            var temporaryPath = Path.Combine(directory, $"{Guid.NewGuid():N}.tmp");
            try
            {
                using (var output = File.Create(temporaryPath))
                    JsonSerializer.Serialize(output, presets);
                File.Move(temporaryPath, Path.Combine(directory, $"{coreId}.json"), overwrite: true);
            }
            finally
            {
                File.Delete(temporaryPath);
            }
            return presets.Keys.ToArray();
        }
        finally
        {
            writeLock.ReleaseMutex();
        }
    }
}
