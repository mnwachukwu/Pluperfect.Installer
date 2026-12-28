using System.Buffers.Binary;

namespace Pluperfect.Installer.Tests;

[TestFixture]
public class WindowsIconTests
{
    private const int Room = 4096;

    /// <summary>Where the made-up program's image starts, its size is written, and its icon group's line is.</summary>
    private const int Image = 0x300, SizeField = 0x284, GroupEntry = 0x2a6;

    /// <summary>
    /// The smallest 64-bit Windows program with a resource section holding one icon, of <paramref name="room"/> bytes, and an
    /// icon group naming it: what the setup program's build makes, without the code.
    /// </summary>
    internal static byte[] Program(int room = Room)
    {
        const int raw = 0x200, rva = 0x1000;
        byte[] pe = new byte[raw + 0x100 + room];
        var span = pe.AsSpan();
        "MZ"u8.CopyTo(span);
        BinaryPrimitives.WriteInt32LittleEndian(span[0x3c..], 0x40);
        "PE\0\0"u8.CopyTo(span[0x40..]);

        const int coff = 0x44, optional = coff + 20, optionalSize = 240;
        BinaryPrimitives.WriteUInt16LittleEndian(span[(coff + 2)..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(span[(coff + 16)..], optionalSize);
        BinaryPrimitives.WriteUInt16LittleEndian(span[optional..], 0x20b);
        BinaryPrimitives.WriteUInt32LittleEndian(span[(optional + 112 + 2 * 8)..], rva);

        int section = optional + optionalSize;
        ".rsrc"u8.CopyTo(span[section..]);
        BinaryPrimitives.WriteUInt32LittleEndian(span[(section + 8)..], (uint)(0x100 + room));
        BinaryPrimitives.WriteUInt32LittleEndian(span[(section + 12)..], rva);
        BinaryPrimitives.WriteUInt32LittleEndian(span[(section + 16)..], (uint)(0x100 + room));
        BinaryPrimitives.WriteUInt32LittleEndian(span[(section + 20)..], raw);

        var tree = span[raw..];
        Directory(tree, 0x00, (3, 0x20, true), (14, 0x50, true));
        Directory(tree, 0x20, (1, 0x38, true));
        Directory(tree, 0x38, (0x409, 0x80, false));
        Directory(tree, 0x50, (1, 0x68, true));
        Directory(tree, 0x68, (0x409, 0x90, false));
        Data(tree, 0x80, rva + 0x100, room);
        Data(tree, 0x90, rva + 0xa0, 20);

        BinaryPrimitives.WriteUInt16LittleEndian(tree[0xa2..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(tree[0xa4..], 1);
        tree[0xa6] = 32;
        tree[0xa7] = 32;
        BinaryPrimitives.WriteUInt16LittleEndian(tree[0xaa..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(tree[0xac..], 32);
        BinaryPrimitives.WriteUInt32LittleEndian(tree[0xae..], (uint)room);
        BinaryPrimitives.WriteUInt16LittleEndian(tree[0xb2..], 1);
        tree.Slice(0x100, room).Fill(0xee);
        return pe;

        static void Directory(Span<byte> tree, int at, params (uint Id, int To, bool IsDirectory)[] entries)
        {
            BinaryPrimitives.WriteUInt16LittleEndian(tree[(at + 14)..], (ushort)entries.Length);
            for (int i = 0; i < entries.Length; i++)
            {
                BinaryPrimitives.WriteUInt32LittleEndian(tree[(at + 16 + i * 8)..], entries[i].Id);
                BinaryPrimitives.WriteUInt32LittleEndian(tree[(at + 20 + i * 8)..], (uint)entries[i].To | (entries[i].IsDirectory ? 0x8000_0000 : 0));
            }
        }

        static void Data(Span<byte> tree, int at, int to, int size)
        {
            BinaryPrimitives.WriteUInt32LittleEndian(tree[at..], (uint)to);
            BinaryPrimitives.WriteUInt32LittleEndian(tree[(at + 4)..], (uint)size);
        }
    }

    [Test]
    public void TheRoom_IsTheIconImagesSize() =>
        Assert.That(WindowsIcon.Room(Program()), Is.EqualTo(Room));

    [Test]
    public void APng_TakesTheImagesPlace_AndTheRestOfItsRoomIsCleared()
    {
        byte[] program = Program();
        byte[] png = [.. AppIconsTests.Png(256, 256), 1, 2, 3];

        WindowsIcon.Replace(program, png);

        Assert.Multiple(() =>
        {
            Assert.That(program.AsSpan(Image, png.Length).ToArray(), Is.EqualTo(png));
            Assert.That(program.AsSpan(Image + png.Length, Room - png.Length).ContainsAnyExcept((byte)0), Is.False);
            Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(program.AsSpan(SizeField)), Is.EqualTo((uint)png.Length));
            Assert.That(program.AsSpan(GroupEntry, 4).ToArray(), Is.EqualTo(new byte[4]), "a width and height of 0, which mean 256");
            Assert.That(BinaryPrimitives.ReadUInt32LittleEndian(program.AsSpan(GroupEntry + 8)), Is.EqualTo((uint)png.Length));
        });
    }

    [Test]
    public void APngLargerThanTheRoom_IsRefused_AndChangesNothing()
    {
        byte[] program = Program();
        byte[] before = [.. program];

        Assert.Throws<InvalidDataException>(() => WindowsIcon.Replace(program, [.. AppIconsTests.Png(256, 256), .. new byte[Room]]));

        Assert.That(program, Is.EqualTo(before));
    }

    [Test]
    public void AnIconOfAnotherSize_IsRefused() =>
        Assert.Throws<InvalidDataException>(() => WindowsIcon.Replace(Program(), AppIconsTests.Png(32, 32)));

    [TestCase("MZ but nothing after it")]
    [TestCase("not a program at all, though long enough to have the headers one would")]
    public void WhatIsNotAWindowsProgram_IsRefused(string text) =>
        Assert.Throws<InvalidDataException>(() => WindowsIcon.Room(System.Text.Encoding.ASCII.GetBytes(text)));
}
