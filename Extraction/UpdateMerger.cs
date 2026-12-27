using LibHac.Common.Keys;
using LibHac.Fs.Fsa;
using LibHac.Tools.FsSystem;
using LibHac.Tools.FsSystem.NcaUtils;

namespace NxWrangler.Extraction;

internal sealed class UpdateMerger
{
    private const ulong UpdateFlag = 0x800UL;
    private readonly Dictionary<ulong, string> patches = new();
    private readonly HashSet<ulong> matched = new();

    public UpdateMerger(KeySet set, string updates)
    {
        foreach (string file in Directory.GetFiles(updates, "*.nca"))
        {
            using var stream = File.OpenRead(file);
            using var storage = stream.AsStorage();
            var candidate = new Nca(set, storage);
            if (candidate.Header.ContentType != NcaContentType.Program) continue;
            ulong id = candidate.Header.TitleId;
            if (!IsDelta(candidate) && (id & UpdateFlag) == 0) continue;
            if (!patches.TryAdd(id & ~UpdateFlag, file))
                throw new InvalidDataException($"Ambiguous updates for program {id:X16}.");
        }
        if (patches.Count == 0) throw new InvalidDataException("No update program found in --update package.");
    }

    public string? Match(ulong id)
    {
        if (!patches.TryGetValue(id, out var path)) return null;
        if (!matched.Add(id)) throw new InvalidDataException($"Ambiguous base programs for {id:X16}.");
        return path;
    }

    public void EnsureMatched()
    {
        if (matched.Count == 0)
            throw new InvalidDataException("Update does not match any base program ID. Check the game and input order.");
    }

    public static IFileSystem OpenSection(Nca nca, Nca? patch, NcaSectionType section) =>
        patch == null
            ? nca.OpenFileSystem(section, IntegrityCheckLevel.ErrorOnInvalid)
            : nca.OpenFileSystemWithPatch(patch, section, IntegrityCheckLevel.ErrorOnInvalid);

    public static bool IsDelta(Nca nca) =>
        (nca.SectionExists(1) && nca.GetFsHeader(1).IsPatchSection()) ||
        (nca.SectionExists(0) && nca.GetFsHeader(0).IsPatchSection());
}
