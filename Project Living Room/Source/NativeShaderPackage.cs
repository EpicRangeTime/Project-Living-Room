using System.Text;

namespace ProjectLivingRoom;

internal static class NativeShaderPackage
{
    internal static string LicensePath => Path.Combine(
        AppContext.BaseDirectory, "Resources", "Licenses", "librashader.txt");

    internal static byte[] Create(ShaderAsset[] assets)
    {
        string runtime = Path.Combine(AppContext.BaseDirectory, "Resources", "Shaders", "librashader.dll");
        if (!File.Exists(runtime))
            throw new FileNotFoundException("The native shader runtime is missing from the injector's Resources folder.");

        using var bytes = new MemoryStream();
        using var writer = new BinaryWriter(bytes, Encoding.UTF8, leaveOpen: true);
        writer.Write("PLRSHDR1"u8);
        writer.Write(assets.Length + 3);
        foreach (var asset in assets)
            Add(asset.Name, asset.Contents);
        Add("librashader.dll", File.ReadAllBytes(runtime));
        Add("notices/librashader.txt", File.ReadAllBytes(LicensePath));
        Add("notices/librashader-dependencies.txt",
            File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(LicensePath)!, "librashader-dependencies.txt")));
        writer.Flush();
        return bytes.ToArray();

        void Add(string name, byte[] contents)
        {
            DiscContent.ValidateRelative(name);
            var encodedName = Encoding.UTF8.GetBytes(name);
            writer.Write(encodedName.Length);
            writer.Write(contents.Length);
            writer.Write(encodedName);
            writer.Write(contents);
        }
    }
}
