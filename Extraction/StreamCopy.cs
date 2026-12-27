namespace NxWrangler.Extraction;

internal static class StreamCopy
{
    public static void CopyExact(Stream input, Stream output, long size)
    {
        byte[] buffer = new byte[1024 * 1024];
        while (size > 0)
        {
            int n = input.Read(buffer, 0, (int)Math.Min(size, buffer.Length));
            if (n == 0) throw new EndOfStreamException();
            output.Write(buffer, 0, n);
            size -= n;
        }
    }
}
