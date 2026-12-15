using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PhoneBridge.Core;

public static class UiTreeParser
{
    public static bool TryFindCenter(string uiTreeXml, string match, out int x, out int y)
    {
        x = 0;
        y = 0;
        if (string.IsNullOrWhiteSpace(uiTreeXml) || string.IsNullOrWhiteSpace(match))
        {
            return false;
        }

        XDocument document;
        try
        {
            document = XDocument.Parse(uiTreeXml);
        }
        catch (Exception)
        {
            return false;
        }

        foreach (var node in document.Descendants("node"))
        {
            if (!string.Equals(node.Attribute("text")?.Value, match, StringComparison.Ordinal) &&
                !string.Equals(node.Attribute("content-desc")?.Value, match, StringComparison.Ordinal))
            {
                continue;
            }

            if (TryParseCenter(node.Attribute("bounds")?.Value, out x, out y))
            {
                return true;
            }
        }

        return false;
    }

    private static bool TryParseCenter(string? bounds, out int x, out int y)
    {
        x = 0;
        y = 0;
        var match = Regex.Match(bounds ?? string.Empty, @"^\[(\d+),(\d+)\]\[(\d+),(\d+)\]$");
        if (!match.Success)
        {
            return false;
        }

        x = (int.Parse(match.Groups[1].Value) + int.Parse(match.Groups[3].Value)) / 2;
        y = (int.Parse(match.Groups[2].Value) + int.Parse(match.Groups[4].Value)) / 2;
        return true;
    }
}
