using LibHac;
using LibHac.Common;
using LibHac.Common.Keys;
using LibHac.Fs.Fsa;
using LibHac.Tools.FsSystem;
using LibHac.Tools.FsSystem.NcaUtils;
using NxWrangler.Security;

namespace NxWrangler.Extraction;

internal static class NcaExtractor
{
    public static void Extract(KeySet set, string package, string stage, UpdateMerger? merger)
    {
        int count = 0;
        foreach (string path in Directory.GetFiles(package, "*.nca"))
        {
            using var stream = File.OpenRead(path);
            using var storage = stream.AsStorage();
            var nca = new Nca(set, storage);
            if (nca.Header.ContentType != NcaContentType.Program || UpdateMerger.IsDelta(nca)) continue;
            ulong id = nca.Header.TitleId;
            string? patchPath = merger?.Match(id);
            if (merger != null && patchPath == null) continue;
            using var patchStream = patchPath == null ? null : File.OpenRead(patchPath);
            using var patchStorage = patchStream?.AsStorage();
            var patch = patchStorage == null ? null : new Nca(set, patchStorage);
            if (patch != null)
            {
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
                using var fs = UpdateMerger.OpenSection(nca, usePatch ? patch : null, section);
                Export(fs, Path.Combine(root, name));
                applied |= usePatch;
                count++;
            }
            if (patch != null && !applied) throw new InvalidDataException("Update contains no usable sections.");
        }
        merger?.EnsureMatched();
        if (count == 0) throw new InvalidDataException("No base program filesystems found. Use --unpack for package contents.");
    }

    private static void Export(IFileSystem fs, string root)
    {
        Directory.CreateDirectory(root);
        foreach (var entry in fs.EnumerateEntries("/", "*", SearchOptions.RecurseSubdirectories))
        {
            string path = root;
            foreach (string part in entry.FullPath.TrimStart('/').Split('/'))
            {
                PathValidator.CheckName(part);
                path = Path.Combine(path, part);
            }
            if (entry.Type == LibHac.Fs.DirectoryEntryType.Directory) { Directory.CreateDirectory(path); continue; }
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            using var handle = new UniqueRef<IFile>();
            fs.OpenFile(ref handle.Ref, new U8Span(entry.FullPath), LibHac.Fs.OpenMode.Read).ThrowIfFailure();
            using var src = handle.Get.AsStream(LibHac.Fs.OpenMode.Read, true);
            using var dst = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            StreamCopy.CopyExact(src, dst, entry.Size);
        }
    }
}
