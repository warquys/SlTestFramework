using System.Text.RegularExpressions;

namespace SlTest;

internal static class RichText
{
    private static readonly Regex Tag = new("<[^>]*>");

    public static string RemoveTags(string text) => Tag.Replace(text, "");
}
