using System.Text.RegularExpressions;

namespace NxWrangler.Security;

internal static class PathValidator
{
    public static void CheckName(string s)
    {
        if (string.IsNullOrWhiteSpace(s) || s.EndsWith('.') || s.EndsWith(' ') ||
            s.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || s.Contains('/') || s.Contains((char)92) ||
            Regex.IsMatch(s, @"^(CON|PRN|AUX|NUL|COM[1-9¹²³]|LPT[1-9¹²³]) *(\.|$)", RegexOptions.IgnoreCase))
            throw new InvalidDataException("Unsafe filename in archive.");
    }
}
