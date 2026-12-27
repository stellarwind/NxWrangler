using LibHac;
using LibHac.Common.Keys;
using LibHac.Tools.Es;

namespace NxWrangler.Security;

internal static class KeyLoader
{
    public static KeySet Load(string keys, string? titles)
    {
        if (!File.Exists(keys) || (titles != null && !File.Exists(titles)))
            throw new IOException("Key file missing. Supply -k prod.txt and check any --titles path.");
        try { return ExternalKeyReader.ReadKeyFile(keys, titles, null); }
        catch { throw new InvalidDataException("Unable to load supplied key files."); }
    }

    public static void LoadTickets(KeySet set, string stage)
    {
        foreach (string path in Directory.GetFiles(stage, "*.tik", System.IO.SearchOption.AllDirectories))
        {
            using var stream = File.OpenRead(path);
            var ticket = new Ticket(stream);
            var id = new LibHac.Fs.RightsId(ticket.RightsId);
            if (!set.ExternalKeySet.Contains(id))
                set.ExternalKeySet.Add(id, new LibHac.Spl.AccessKey(ticket.GetTitleKey(set))).ThrowIfFailure();
        }
    }
}
