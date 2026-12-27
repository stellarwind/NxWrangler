namespace NxWrangler.Cli;

internal enum ExtractionMode { Default, Keep, Raw, Unpack }

internal sealed record CommandLineOptions(
    string Input, string? Update, string Destination, string Keys, string? Titles, ExtractionMode Mode)
{
    public const string Help = """
        nxwrangler input.nsp|input.nsz [--update FILE] [-k prod.txt] [-o folder] [--keep | --unpack | --raw]
          -u, --update FILE   Apply a matching update NSP or NSZ to the base program.
          Default    Extract program RomFS and ExeFS using prod.txt in the working directory.
          --keep     Also keep package files and decompressed NCAs.
          --unpack   Only unpack package files, expanding NCZ to NCA. No keys required.
          --raw      Only unpack package files exactly as stored. No keys required.
          --titles FILE   Optional title.keys text file for filesystem extraction.
        """;

    public static CommandLineOptions Parse(string[] args)
    {
        string input = Path.GetFullPath(args[0]), keys = "prod.txt";
        var mode = ExtractionMode.Default;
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
                    if (mode != ExtractionMode.Default) throw new ArgumentException("Choose only one extraction mode.");
                    mode = args[i] switch
                    {
                        "--keep" => ExtractionMode.Keep,
                        "--raw" => ExtractionMode.Raw,
                        _ => ExtractionMode.Unpack
                    };
                    break;
                default: throw new ArgumentException("Unknown option. See --help.");
            }
        }
        if (Path.GetExtension(input).ToLowerInvariant() is not (".nsp" or ".nsz"))
            throw new ArgumentException("Expected an NSP or NSZ file.");
        if (Directory.Exists(dest) || File.Exists(dest)) throw new IOException("Choose a new output directory.");
        if (update != null && (mode is ExtractionMode.Raw or ExtractionMode.Unpack ||
            Path.GetExtension(update).ToLowerInvariant() is not (".nsp" or ".nsz") ||
            string.Equals(input, update, StringComparison.OrdinalIgnoreCase)))
            throw new ArgumentException("Use a separate update NSP or NSZ with default extraction or --keep.");
        return new(input, update, dest, keys, titles, mode);
    }
}
