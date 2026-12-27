using NxWrangler.Security;
using System.Text;

namespace NxWrangler.Extraction;

internal static class PackageExtractor
{
    public static async Task UnpackAsync(string input, string package, bool expandNcz, string stage)
    {
        using var source = File.OpenRead(input);
        var entries = ReadPackage(source);
        Directory.CreateDirectory(package);
        foreach (var e in entries)
        {
            Console.WriteLine($"Reading {e.Name}");
            source.Position = e.Offset;
            bool expand = expandNcz && e.Name.EndsWith(".ncz", StringComparison.OrdinalIgnoreCase);
            string output = Path.Combine(package, expand ? Path.ChangeExtension(e.Name, "nca") : e.Name);
            using var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write);
            if (expand)
                await NczDecompressor.ExpandAsync(source, file, e.Size, stage);
            else
                StreamCopy.CopyExact(source, file, e.Size);
        }
    }

    private static List<(string Name, long Offset, long Size)> ReadPackage(Stream input)
    {
        using var r = new BinaryReader(input, Encoding.UTF8, true);
        if (r.ReadUInt32() != 0x30534650) throw new InvalidDataException("Expected PFS0 header.");
        int count = r.ReadInt32(), len = r.ReadInt32();
        r.ReadUInt32();
        long start = 16 + 24L * count + len;
        if (count is < 1 or > 100000 || len is < 1 or > 16777216 || start > input.Length)
            throw new InvalidDataException("Invalid package table.");
        input.Position = start - len;
        byte[] names = r.ReadBytes(len);
        input.Position = 16;
        var list = new List<(string, long, long)>();
        var utf8 = new UTF8Encoding(false, true);
        long total = 0;
        for (int i = 0; i < count; i++)
        {
            long offset = r.ReadInt64(), size = r.ReadInt64();
            int pos = r.ReadInt32();
            r.ReadUInt32();
            if (pos < 0 || pos >= len || offset < 0 || size < 0 || offset > input.Length - start - size ||
                (total = checked(total + size)) > input.Length - start) throw new InvalidDataException("Invalid entry bounds.");
            int end = Array.IndexOf(names, (byte)0, pos);
            if (end < 0 || end - pos > 255) throw new InvalidDataException("Invalid name table.");
            string name = utf8.GetString(names, pos, end - pos);
            PathValidator.CheckName(name);
            list.Add((name, start + offset, size));
        }
        return list;
    }
}
