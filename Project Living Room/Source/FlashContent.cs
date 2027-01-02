using System.Buffers.Binary;

namespace ProjectLivingRoom;

internal static class FlashContent
{
    private const int MaxMovieSize = 256 * 1024 * 1024;

    internal static string RuntimePath => Path.Combine(AppContext.BaseDirectory, "Resources", "Flash", "ruffle.exe");

    internal static void Validate(RomSource source)
    {
        using var movie = Open(source);
        ValidateHeader(movie);
    }

    internal static byte[] ReadMovie(RomSource source)
    {
        using var movie = Open(source);
        ValidateHeader(movie);
        movie.Position = 0;
        var data = new byte[(int)movie.Length];
        movie.ReadExactly(data);
        return data;
    }

    private static FileStream Open(RomSource source)
    {
        if (source.EntryName is not null || source.Extension != ".swf")
            throw new InvalidDataException("Choose a standalone .swf Flash movie.");
        return File.OpenRead(source.ContainerPath);
    }

    private static void ValidateHeader(FileStream movie)
    {
        if (movie.Length > MaxMovieSize)
            throw new InvalidDataException("Choose a Flash movie no larger than 256 MiB.");

        Span<byte> header = stackalloc byte[8];
        if (movie.Length < 8)
            throw new InvalidDataException("The Flash movie header is incomplete.");
        movie.ReadExactly(header);
        bool uncompressed = header[..3].SequenceEqual("FWS"u8);
        if ((!uncompressed && !header[..3].SequenceEqual("CWS"u8) && !header[..3].SequenceEqual("ZWS"u8))
            || header[3] == 0)
            throw new InvalidDataException("This file does not have a valid Flash movie header.");

        uint expandedLength = BinaryPrimitives.ReadUInt32LittleEndian(header[4..]);
        if (expandedLength < 8 || expandedLength > MaxMovieSize || (uncompressed && expandedLength > movie.Length))
            throw new InvalidDataException("The Flash movie is truncated or expands beyond 256 MiB.");
    }
}

