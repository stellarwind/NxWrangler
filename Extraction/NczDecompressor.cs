using System.Text;

namespace NxWrangler.Extraction;

internal static class NczDecompressor
{
    public static async Task ExpandAsync(Stream source, Stream file, long compressedSize, string stage)
    {
        string temp = Path.Combine(stage, Guid.NewGuid() + ".tmp");
        using var compressed = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.DeleteOnClose);
        StreamCopy.CopyExact(source, compressed, compressedSize);
        long size = ExpandedSize(compressed);
        compressed.Position = 0;
        await LibNxKit.Ncz.NczDecompressor.DecompressAsync(compressed, file, size, null, null, default);
        if (file.Length != size) throw new InvalidDataException("Incomplete NCZ.");
    }

    private static long ExpandedSize(Stream s)
    {
        using var r = new BinaryReader(s, Encoding.UTF8, true);
        s.Position = 0x4000;
        if (!r.ReadBytes(8).AsSpan().SequenceEqual("NCZSECTN"u8)) throw new InvalidDataException("Invalid NCZ header.");
        long count = r.ReadInt64(), end = 0;
        if (count is < 1 or > 4096) throw new InvalidDataException("Invalid NCZ section count.");
        for (int i = 0; i < count; i++)
        {
            long offset = r.ReadInt64(), length = r.ReadInt64();
            if (offset < end || length <= 0 || (end = checked(offset + length)) > 1L << 40)
                throw new InvalidDataException("Invalid NCZ section.");
            s.Position += 48;
        }
        if (s.Position >= s.Length || end <= 0x4000) throw new InvalidDataException("Truncated NCZ.");
        return end;
    }
}
