using System.Buffers.Binary;

namespace Pluperfect.Installer;

/// <summary>
/// The icon of a Windows program, replaced in place on any platform. The setup program is built with one icon image padded to
/// <see cref="Room"/> bytes, so a 256 by 256 PNG of up to that size takes its place without moving anything in the file.
/// </summary>
public static class WindowsIcon
{
    private const int IconType = 3;
    private const int GroupIconType = 14;
    private const int GroupEntrySize = 14;

    /// <summary>Where the image is, how many bytes it may take, where its size is written, and its line in the icon group.</summary>
    private readonly record struct Slot(int Image, int Room, int SizeField, int GroupEntry);

    /// <summary>The most bytes a PNG may have to fit in <paramref name="program"/>.</summary>
    public static int Room(ReadOnlySpan<byte> program) => Find(program).Room;

    /// <summary>Puts <paramref name="png"/> where <paramref name="program"/>'s icon is.</summary>
    public static void Replace(Span<byte> program, ReadOnlySpan<byte> png)
    {
        AppIcons.Check(png);
        var slot = Find(program);
        if (png.Length > slot.Room)
            throw new InvalidDataException($"The icon is {png.Length / 1024:N0} KB. A Windows installer holds an icon of at most {slot.Room / 1024:N0} KB.");

        program.Slice(slot.Image, slot.Room).Clear();
        png.CopyTo(program[slot.Image..]);
        BinaryPrimitives.WriteUInt32LittleEndian(program[slot.SizeField..], (uint)png.Length);

        // A width and height of 0 mean 256.
        var entry = program.Slice(slot.GroupEntry, GroupEntrySize);
        entry[..4].Clear();
        BinaryPrimitives.WriteUInt16LittleEndian(entry[4..], 1);
        BinaryPrimitives.WriteUInt16LittleEndian(entry[6..], 32);
        BinaryPrimitives.WriteUInt32LittleEndian(entry[8..], (uint)png.Length);
    }

    private static Slot Find(ReadOnlySpan<byte> pe)
    {
        try
        {
            if (pe.Length < 64 || pe[0] != 'M' || pe[1] != 'Z') throw NotAProgram();
            int headers = I32(pe, 0x3c);
            if (!pe.Slice(headers, 4).SequenceEqual("PE\0\0"u8)) throw NotAProgram();

            int coff = headers + 4;
            int sections = U16(pe, coff + 2);
            int optionalSize = U16(pe, coff + 16);
            int optional = coff + 20;
            int directories = optional + (U16(pe, optional) == 0x20b ? 112 : 96);
            uint resourcesRva = U32(pe, directories + 2 * 8);
            if (resourcesRva == 0) throw NoSlot();

            int table = optional + optionalSize;
            int root = OffsetOf(pe, table, sections, resourcesRva);

            // Three levels: the type, then the resource's id, then its language, which leads to the data.
            int groups = Entry(pe, root, root, GroupIconType);
            int groupData = Entry(pe, root, Entry(pe, root, groups, null), null);
            int group = OffsetOf(pe, table, sections, U32(pe, groupData));
            if (U16(pe, group + 4) != 1) throw NoSlot();
            int groupEntry = group + 6;
            int id = U16(pe, groupEntry + 12);

            int icons = Entry(pe, root, root, IconType);
            int iconData = Entry(pe, root, Entry(pe, root, icons, id), null);
            return new Slot(OffsetOf(pe, table, sections, U32(pe, iconData)), (int)U32(pe, iconData + 4), iconData + 4, groupEntry);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw NotAProgram();
        }
    }

    /// <summary>The subdirectory or data entry under <paramref name="directory"/> with this id, or its first one when <paramref name="id"/> is null.</summary>
    private static int Entry(ReadOnlySpan<byte> pe, int root, int directory, int? id)
    {
        int count = U16(pe, directory + 12) + U16(pe, directory + 14);
        for (int i = 0; i < count; i++)
        {
            int entry = directory + 16 + i * 8;
            uint name = U32(pe, entry);
            if (id is { } wanted && ((name & 0x8000_0000) != 0 || name != wanted)) continue;
            return root + (int)(U32(pe, entry + 4) & 0x7fff_ffff);
        }

        throw NoSlot();
    }

    private static int OffsetOf(ReadOnlySpan<byte> pe, int table, int sections, uint rva)
    {
        for (int i = 0; i < sections; i++)
        {
            int section = table + i * 40;
            uint start = U32(pe, section + 12);
            uint size = Math.Max(U32(pe, section + 8), U32(pe, section + 16));
            if (rva >= start && rva < start + size) return (int)(U32(pe, section + 20) + (rva - start));
        }

        throw NotAProgram();
    }

    private static ushort U16(ReadOnlySpan<byte> pe, int at) => BinaryPrimitives.ReadUInt16LittleEndian(pe[at..]);

    private static uint U32(ReadOnlySpan<byte> pe, int at) => BinaryPrimitives.ReadUInt32LittleEndian(pe[at..]);

    private static int I32(ReadOnlySpan<byte> pe, int at) => BinaryPrimitives.ReadInt32LittleEndian(pe[at..]);

    private static InvalidDataException NotAProgram() => new("The setup program is not a Windows program.");

    private static InvalidDataException NoSlot() => new("The setup program has no single icon image to replace.");
}
