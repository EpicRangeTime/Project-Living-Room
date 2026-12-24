using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace ProjectLivingRoom;

internal sealed record GameIcon(byte[] Group, byte[][] Images)
{
    private static readonly int[] Sizes = [16, 24, 32, 48, 64, 128, 256];

    internal static GameIcon FromFile(string path)
    {
        using var stream = File.OpenRead(path);
        try
        {
            using var image = Image.FromStream(stream, useEmbeddedColorManagement: true, validateImageData: true);
            byte[][] frames = Sizes.Select(size => RenderFrame(image, size)).ToArray();
            using var group = new MemoryStream();
            using var writer = new BinaryWriter(group);
            writer.Write((ushort)0); // Reserved
            writer.Write((ushort)1); // Icon group
            writer.Write((ushort)frames.Length);
            for (int i = 0; i < frames.Length; i++)
            {
                byte dimension = Sizes[i] == 256 ? (byte)0 : (byte)Sizes[i];
                writer.Write(dimension);
                writer.Write(dimension);
                writer.Write((byte)0); // No palette
                writer.Write((byte)0); // Reserved
                writer.Write((ushort)1); // Color planes
                writer.Write((ushort)32); // Bits per pixel
                writer.Write((uint)frames[i].Length);
                writer.Write((ushort)(i + 1)); // RT_ICON resource ID
            }
            return new(group.ToArray(), frames);
        }
        catch (Exception error) when (error is ArgumentException or ExternalException or OutOfMemoryException)
        {
            throw new InvalidDataException("The icon image could not be read. Choose a valid PNG, JPEG, BMP, or GIF image.", error);
        }
    }

    private static byte[] RenderFrame(Image image, int size)
    {
        using var frame = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (var graphics = Graphics.FromImage(frame))
        using (var attributes = new ImageAttributes())
        {
            graphics.Clear(Color.Transparent);
            graphics.CompositingMode = CompositingMode.SourceCopy;
            graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
            attributes.SetWrapMode(WrapMode.TileFlipXY);
            double scale = (double)size / Math.Max(image.Width, image.Height);
            int width = Math.Max(1, (int)Math.Round(image.Width * scale));
            int height = Math.Max(1, (int)Math.Round(image.Height * scale));
            var target = new Rectangle((size - width) / 2, (size - height) / 2, width, height);
            graphics.DrawImage(image, target, 0, 0, image.Width, image.Height, GraphicsUnit.Pixel, attributes);
        }
        using var png = new MemoryStream();
        frame.Save(png, ImageFormat.Png);
        return png.ToArray();
    }
}
