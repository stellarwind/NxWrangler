using LibHac;
using LibHac.Common;
using LibHac.Common.Keys;
using LibHac.Fs.Fsa;
using LibHac.Tools.Es;
using LibHac.Tools.FsSystem;
using LibHac.Tools.FsSystem.NcaUtils;
using LibNxKit.Ncz;
using System.Text;
using System.Text.RegularExpressions;

try
{
    if (args.Length == 0 || args.Contains("--help"))
    {
        Console.WriteLine("""
        nxwrangler input.nsp|input.nsz [--update FILE] [-k prod.txt] [-o folder] [--keep | --unpack | --raw]
          -u, --update FILE   Apply a matching update NSP or NSZ to the base program.
          Default    Extract program RomFS and ExeFS using prod.txt in the working directory.
          --keep     Also keep package files and decompressed NCAs.
          --unpack   Only unpack package files, expanding NCZ to NCA. No keys required.
          --raw      Only unpack package files exactly as stored. No keys required.
          --titles FILE   Optional title.keys text file for filesystem extraction.
        """);
        return args.Length == 0 ? 2 : 0;
    }
    string input = Path.GetFullPath(args[0]), keys = "prod.txt", mode = "";
    string? titles = null, update = null;
    string dest = Path.Combine(Path.GetDirectoryName(input)!, Path.GetFileNameWithoutExtension(input) + "-extracted");
    for (int i = 1; i < args.Length; i++)
    {
        string Next() => ++i < args.Length ? args[i] : throw new ArgumentException("Missing option value.");
        switch (args[i])
        {
            case "-u":
            case "--update":
                if (update != null) throw new ArgumentException("Supply only one update.");
                update = Path.GetFullPath(Next());
                break;
            case "-k": case "--keys": keys = Next(); break;
            case "--titles": titles = Next(); break;
            case "-o": case "--output": dest = Path.GetFullPath(Next()); break;
            case "--keep":
            case "--raw":
            case "--unpack":
                if (mode != "") throw new ArgumentException("Choose only one extraction mode.");
                mode = args[i]; break;
            default: throw new ArgumentException("Unknown option. See --help.");
        }
    }
    if (Path.GetExtension(input).ToLowerInvariant() is not (".nsp" or ".nsz"))
        throw new ArgumentException("Expected an NSP or NSZ file.");
    if (Directory.Exists(dest) || File.Exists(dest)) throw new IOException("Choose a new output directory.");
    if (update != null && (mode is "--raw" or "--unpack" ||
        Path.GetExtension(update).ToLowerInvariant() is not (".nsp" or ".nsz") ||
        string.Equals(input, update, StringComparison.OrdinalIgnoreCase)))
        throw new ArgumentException("Use a separate update NSP or NSZ with default extraction or --keep.");
    KeySet? set = null;
    if (mode is "" or "--keep")
    {
        if (!File.Exists(keys) || (titles != null && !File.Exists(titles)))
            throw new IOException("Key file missing. Supply -k prod.txt and check any --titles path.");
        try { set = ExternalKeyReader.ReadKeyFile(keys, titles, null); }
        catch { throw new InvalidDataException("Unable to load supplied key files."); }
    }
    string stage = dest + ".partial-" + Guid.NewGuid().ToString("N");
    string package = set == null ? stage : Path.Combine(stage, "package");
    Directory.CreateDirectory(package);
    try
    {
        await Unpack(input, package, mode, stage);
        string updates = Path.Combine(stage, "update-package");
        if (update != null) await Unpack(update, updates, mode, stage);
        if (set != null)
        {
            foreach (string path in Directory.GetFiles(stage, "*.tik", System.IO.SearchOption.AllDirectories))
            {
                using var stream = File.OpenRead(path);
                var ticket = new Ticket(stream);
                var id = new LibHac.Fs.RightsId(ticket.RightsId);
                if (!set.ExternalKeySet.Contains(id))
                    set.ExternalKeySet.Add(id, new LibHac.Spl.AccessKey(ticket.GetTitleKey(set))).ThrowIfFailure();
            }
            var patches = new Dictionary<ulong, string>();
            if (update != null)
            {
                foreach (string file in Directory.GetFiles(updates, "*.nca"))
                {
                    using var stream = File.OpenRead(file);
                    using var storage = stream.AsStorage();
                    var candidate = new Nca(set, storage);
                    if (candidate.Header.ContentType != NcaContentType.Program) continue;
                    ulong id = candidate.Header.TitleId;
                    if (!IsDelta(candidate) && (id & 0x800UL) == 0) continue;
                    if (!patches.TryAdd(id & ~0x800UL, file))
                        throw new InvalidDataException($"Ambiguous updates for program {id:X16}.");
                }
                if (patches.Count == 0) throw new InvalidDataException("No update program found in --update package.");
            }
            int count = 0;
            var matched = new HashSet<ulong>();
            foreach (string path in Directory.GetFiles(package, "*.nca"))
            {
                using var stream = File.OpenRead(path);
                using var storage = stream.AsStorage();
                var nca = new Nca(set, storage);
                if (nca.Header.ContentType != NcaContentType.Program || IsDelta(nca)) continue;
                ulong id = nca.Header.TitleId;
                patches.TryGetValue(id, out string? patchPath);
                if (update != null && patchPath == null) continue;
                using var patchStream = patchPath == null ? null : File.OpenRead(patchPath);
                using var patchStorage = patchStream?.AsStorage();
                var patch = patchStorage == null ? null : new Nca(set, patchStorage);
                if (patch != null)
                {
                    if (!matched.Add(id)) throw new InvalidDataException($"Ambiguous base programs for {id:X16}.");
                    Console.WriteLine($"Applying {Path.GetFileName(patchPath)} to program {id:X16}");
                }
                string root = Path.Combine(stage, Path.GetFileNameWithoutExtension(path) + ".program");
                bool applied = false;
                foreach (var section in new[] { NcaSectionType.Code, NcaSectionType.Data })
                {
                    bool usePatch = patch?.SectionExists(section) == true;
                    if (!usePatch && !nca.SectionExists(section)) continue;
                    string name = section == NcaSectionType.Code ? "exefs" : "romfs";
                    Console.WriteLine($"Extracting {name} ({(usePatch ? "patched" : "base")})");
                    using var fs = usePatch
                        ? nca.OpenFileSystemWithPatch(patch!, section, IntegrityCheckLevel.ErrorOnInvalid)
                        : nca.OpenFileSystem(section, IntegrityCheckLevel.ErrorOnInvalid);
                    Export(fs, Path.Combine(root, name));
                    applied |= usePatch;
                    count++;
                }
                if (patch != null && !applied) throw new InvalidDataException("Update contains no usable sections.");
            }
            if (update != null && matched.Count == 0)
                throw new InvalidDataException("Update does not match any base program ID. Check the game and input order.");
            if (count == 0) throw new InvalidDataException("No base program filesystems found. Use --unpack for package contents.");
            if (mode != "--keep")
            {
                Directory.Delete(package, true);
                if (update != null) Directory.Delete(updates, true);
            }
        }
        Directory.Move(stage, dest);
    }
    finally { if (Directory.Exists(stage)) Directory.Delete(stage, true); }
    Console.WriteLine($"Saved to {dest}");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex is IOException or ArgumentException or InvalidDataException
        ? ex.Message : $"Extraction failed ({ex.GetType().Name}). Check keys, package integrity and free space.");
    return 1;
}

static void CheckName(string s)
{
    if (string.IsNullOrWhiteSpace(s) || s.EndsWith('.') || s.EndsWith(' ') ||
        s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || s.Contains('/') || s.Contains((char)92) ||
        Regex.IsMatch(s, @"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]) *(\.|$)", RegexOptions.IgnoreCase))
        throw new InvalidDataException("Unsafe filename in archive.");
}

static List<(string Name, long Offset, long Size)> ReadPackage(Stream input)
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
        CheckName(name);
        list.Add((name, start + offset, size));
    }
    return list;
}

static long ExpandedSize(Stream s)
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

static void CopyExact(Stream input, Stream output, long size)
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

static void Export(IFileSystem fs, string root)
{
    Directory.CreateDirectory(root);
    foreach (var entry in fs.EnumerateEntries("/", "*", SearchOptions.RecurseSubdirectories))
    {
        string path = root;
        foreach (string part in entry.FullPath.TrimStart('/').Split('/'))
        {
            CheckName(part);
            path = Path.Combine(path, part);
        }
        if (entry.Type == LibHac.Fs.DirectoryEntryType.Directory) { Directory.CreateDirectory(path); continue; }
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var handle = new UniqueRef<IFile>();
        fs.OpenFile(ref handle.Ref, new U8Span(entry.FullPath), LibHac.Fs.OpenMode.Read).ThrowIfFailure();
        using var src = handle.Get.AsStream(LibHac.Fs.OpenMode.Read, true);
        using var dst = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
        CopyExact(src, dst, entry.Size);
    }
}



static bool IsDelta(Nca nca) =>
    (nca.SectionExists(1) && nca.GetFsHeader(1).IsPatchSection()) ||
    (nca.SectionExists(0) && nca.GetFsHeader(0).IsPatchSection());

static async Task Unpack(string input, string package, string mode, string stage)
{
    using var source = File.OpenRead(input);
    var entries = ReadPackage(source);
    Directory.CreateDirectory(package);
    foreach (var e in entries)
    {
        Console.WriteLine($"Reading {e.Name}");
        source.Position = e.Offset;
        bool expand = mode != "--raw" && e.Name.EndsWith(".ncz", StringComparison.OrdinalIgnoreCase);
        string output = Path.Combine(package, expand ? Path.ChangeExtension(e.Name, "nca") : e.Name);
        using var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write);
        if (!expand) CopyExact(source, file, e.Size);
        else
        {
            string temp = Path.Combine(stage, Guid.NewGuid() + ".tmp");
            using var compressed = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None, 65536, FileOptions.DeleteOnClose);
            CopyExact(source, compressed, e.Size);
            long size = ExpandedSize(compressed);
            compressed.Position = 0;
            await NczDecompressor.DecompressAsync(compressed, file, size, null, null, default);
            if (file.Length != size) throw new InvalidDataException("Incomplete NCZ.");
        }
    }
}

