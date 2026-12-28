using System.Buffers.Binary;

namespace Pluperfect.Installer.Tests;

[TestFixture]
public class AppIconsTests
{
    /// <summary>The start of a PNG of this size: its signature and its header chunk, which is all the icons read.</summary>
    internal static byte[] Png(int width, int height)
    {
        byte[] png = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R', 0, 0, 0, 0, 0, 0, 0, 0, 8, 6, 0, 0, 0];
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16), width);
        BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20), height);
        return png;
    }

    [Test]
    public void TheIco_HoldsThePngAsItsOneImage()
    {
        byte[] png = Png(256, 256);

        byte[] ico = AppIcons.Ico(png);

        Assert.Multiple(() =>
        {
            Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(2)), Is.EqualTo(1), "an icon");
            Assert.That(BinaryPrimitives.ReadUInt16LittleEndian(ico.AsSpan(4)), Is.EqualTo(1), "one image");
            Assert.That((ico[6], ico[7]), Is.EqualTo(((byte)0, (byte)0)), "256 by 256");
            Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(ico.AsSpan(14)), Is.EqualTo((uint)png.Length));
            Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(ico.AsSpan(18)), Is.EqualTo(22u));
            Assert.That(ico[22..], Is.EqualTo(png));
        });
    }

    [Test]
    public void TheIcns_HoldsThePngAsItsLargeImage()
    {
        byte[] png = Png(256, 256);

        byte[] icns = AppIcons.Icns(png);

        Assert.Multiple(() =>
        {
            Assert.That(icns[..4], Is.EqualTo("icns"u8.ToArray()));
            Assert.That(BinaryPrimitives.ReadUInt32BigEndian(icns.AsSpan(4)), Is.EqualTo((uint)icns.Length));
            Assert.That(icns[8..12], Is.EqualTo("ic08"u8.ToArray()));
            Assert.That(BinaryPrimitives.ReadUInt32BigEndian(icns.AsSpan(12)), Is.EqualTo((uint)(8 + png.Length)));
            Assert.That(icns[16..], Is.EqualTo(png));
        });
    }

    [Test]
    public void APictureOfAnotherSize_IsRefused_SayingWhatSizeItIs()
    {
        var refused = Assert.Throws<InvalidDataException>(() => AppIcons.Ico(Png(512, 512)));

        Assert.That(refused!.Message, Does.Contain("512 by 512"));
    }

    [Test]
    public void AFileThatIsNotAPng_IsRefused() =>
        Assert.Throws<InvalidDataException>(() => AppIcons.Icns("GIF89a, and then some more bytes"u8.ToArray()));
}
