using System.Buffers.Binary;

namespace Pluperfect.Installer;

/// <summary>A Windows .ico and a macOS .icns made from one 256 by 256 PNG, which both formats can hold as it is.</summary>
public static class AppIcons
{
    public const int Size = 256;

    private static readonly byte[] PngSignature = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];

    /// <summary>Throws <see cref="InvalidDataException"/> unless <paramref name="png"/> is a PNG of <see cref="Size"/> by <see cref="Size"/> pixels.</summary>
    public static void Check(ReadOnlySpan<byte> png)
    {
        if (png.Length < 24 || !png[..8].SequenceEqual(PngSignature) || !png[12..16].SequenceEqual("IHDR"u8))
            throw new InvalidDataException("The icon is not a PNG.");

        int width = BinaryPrimitives.ReadInt32BigEndian(png[16..20]);
        int height = BinaryPrimitives.ReadInt32BigEndian(png[20..24]);
        if (width != Size || height != Size)
            throw new InvalidDataException($"The icon is {width} by {height} pixels. It has to be {Size} by {Size}.");
    }

    /// <summary>An .ico with the PNG as its one image. A width and height of 0 in the directory mean 256.</summary>
    public static byte[] Ico(byte[] png)
    {
        Check(png);
        const int header = 6, entry = 16;
        var ico = new byte[header + entry + png.Length];
        var span = ico.AsSpan();
        BinaryPrimitives.WriteUInt16LittleEndian(span[2..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(span[4..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(span[(header + 4)..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(span[(header + 6)..], 32);
        BinaryPrimitives.WriteUInt32LittleEndian(span[(header + 8)..], (uint)png.Length);
        BinaryPrimitives.WriteUInt32LittleEndian(span[(header + 12)..], header + entry);
        png.CopyTo(span[(header + entry)..]);
        return ico;
    }

    /// <summary>An .icns with the PNG as its 256-pixel image, type <c>ic08</c>.</summary>
    public static byte[] Icns(byte[] png)
    {
        Check(png);
        const int header = 8;
        var icns = new byte[header + header + png.Length];
        var span = icns.AsSpan();
        "icns"u8.CopyTo(span);
        BinaryPrimitives.WriteUInt32BigEndian(span[4..], (uint)icns.Length);
        "ic08"u8.CopyTo(span[header..]);
        BinaryPrimitives.WriteUInt32BigEndian(span[(header + 4)..], (uint)(header + png.Length));
        png.CopyTo(span[(header + header)..]);
        return icns;
    }
}
