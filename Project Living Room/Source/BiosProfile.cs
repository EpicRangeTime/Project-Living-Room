using System.Security.Cryptography;

namespace ProjectLivingRoom;

internal sealed record BiosProfile(string FileName, string Model, int Size, string Md5)
{
    internal const int RomHeaderSize = 0x14c;

    // Standard firmware fingerprints published in the Libretro mGBA core documentation.
    private static readonly BiosProfile GameBoy = new("gb_bios.bin", "Game Boy", 256, "32FBBD84168D3482956EB3C5051637F5");
    private static readonly BiosProfile GameBoyColor = new("gbc_bios.bin", "Game Boy Color", 2304, "DBFCE9DB9DEAA2567F6A84FDE55F9680");
    private static readonly BiosProfile GameBoyAdvance = new("gba_bios.bin", "Game Boy Advance", 16384, "A860E8C0B6D573D191E4EC7DB1B1E4F6");
    private static readonly BiosProfile SuperGameBoy = new("sgb_bios.bin", "Super Game Boy", 256, "D574D4F9C12F305074798F54C091A8B4");

    internal static BiosProfile ForPlayStation(string? region) => region switch
    {
        "Japan" => new("scph5500.bin", "PlayStation Japan (SCPH-5500)", 524288, "8DD7D5296A650FAC7319BCE665A6A53C"),
        "Europe" => new("scph5502.bin", "PlayStation Europe (SCPH-5502)", 524288, "32736F17079D0B2B7024407C39BD3050"),
        _ => new("scph5501.bin", "PlayStation North America (SCPH-5501)", 524288, "490F666E1AFB15B7362B406ED1CEA246")
    };

    internal static BiosProfile ForMgba(string extension, ReadOnlySpan<byte> rom, string? model)
    {
        if (string.Equals(extension, ".gba", StringComparison.OrdinalIgnoreCase))
            return GameBoyAdvance;

        // Match the filenames mGBA requests for its 8-bit hardware modes.
        return model switch
        {
            "Game Boy" => GameBoy,
            "Super Game Boy" => SuperGameBoy,
            "Game Boy Color" or "Super Game Boy Color" or "Game Boy Advance" => GameBoyColor,
            _ when rom.Length >= RomHeaderSize && (rom[0x143] & 0x80) != 0 => GameBoyColor,
            _ when rom.Length >= RomHeaderSize && rom[0x146] == 0x03 && rom[0x14b] == 0x33 => SuperGameBoy,
            _ => GameBoy
        };
    }

    internal byte[] ReadValidated(string path)
    {
        using var stream = File.OpenRead(path);
        if (stream.Length != Size)
            throw new InvalidDataException($"The selected BIOS is {stream.Length:N0} bytes. The {Model} BIOS must be {Size:N0} bytes.");

        var bytes = new byte[Size];
        stream.ReadExactly(bytes);
        string actual = Convert.ToHexString(MD5.HashData(bytes));
        if (!string.Equals(actual, Md5, StringComparison.Ordinal))
            throw new InvalidDataException(
                $"The selected file does not match the known {Model} BIOS.\n\nExpected MD5: {Md5}\nActual MD5: {actual}");

        return bytes;
    }
}
