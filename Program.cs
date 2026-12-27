using NxWrangler.Cli;
using NxWrangler.Extraction;
using NxWrangler.Security;

try
{
    if (args.Length == 0 || args.Contains("--help"))
    {
        Console.WriteLine(CommandLineOptions.Help);
        return args.Length == 0 ? 2 : 0;
    }

    var options = CommandLineOptions.Parse(args);
    var keys = options.Mode is ExtractionMode.Default or ExtractionMode.Keep
        ? KeyLoader.Load(options.Keys, options.Titles)
        : null;

    string stage = options.Destination + ".partial-" + Guid.NewGuid().ToString("N");
    string package = keys == null ? stage : Path.Combine(stage, "package");
    string updates = Path.Combine(stage, "update-package");
    try
    {
        await PackageExtractor.UnpackAsync(options.Input, package, options.Mode != ExtractionMode.Raw, stage);
        if (options.Update != null)
            await PackageExtractor.UnpackAsync(options.Update, updates, true, stage);

        if (keys != null)
        {
            KeyLoader.LoadTickets(keys, stage);
            var merger = options.Update == null ? null : new UpdateMerger(keys, updates);
            NcaExtractor.Extract(keys, package, stage, merger);
            if (options.Mode != ExtractionMode.Keep)
            {
                Directory.Delete(package, true);
                if (options.Update != null) Directory.Delete(updates, true);
            }
        }
        Directory.Move(stage, options.Destination);
    }
    finally
    {
        if (Directory.Exists(stage)) Directory.Delete(stage, true);
    }
    Console.WriteLine($"Saved to {options.Destination}");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine(ex is IOException or ArgumentException or InvalidDataException
        ? ex.Message : $"Extraction failed ({ex.GetType().Name}). Check keys, package integrity and free space.");
    return 1;
}
