using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace PhoneBridge.Core;

public static class UiTreeParser
{
    public static IReadOnlyList<string> Compact(string uiTreeXml, string contains)
    {
        var lines = new List<string>();
        if (string.IsNullOrWhiteSpace(uiTreeXml) || string.IsNullOrWhiteSpace(contains))
        {
            return lines;
        }

        XDocument document;
        try
        {
            document = XDocument.Parse(uiTreeXml);
        }
        catch (Exception)
        {
            return lines;
        }

        foreach (var node in document.Descendants("node"))
        {
            var text = node.Attribute("text")?.Value;
            var description = node.Attribute("content-desc")?.Value;
            if (!TextContains(text, contains) && !TextContains(description, contains))
            {
                continue;
            }

            var parts = new List<string>();
            if (!string.IsNullOrWhiteSpace(text))
            {
                parts.Add(text);
            }

            if (!string.IsNullOrWhiteSpace(description) && description != text)
            {
                parts.Add(description);
            }

            var bounds = node.Attribute("bounds")?.Value;
            if (!string.IsNullOrWhiteSpace(bounds))
            {
                parts.Add(bounds);
            }

            lines.Add(string.Join(" | ", parts));
        }

        return lines;
    }

    private static bool TextContains(string? value, string contains) =>
        value is not null && value.Contains(contains, StringComparison.OrdinalIgnoreCase);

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

    public static IReadOnlyList<UiElement> ParseElements(string uiTreeXml)
    {
        XDocument document;
        try
        {
            document = XDocument.Parse(uiTreeXml);
        }
        catch (Exception)
        {
            throw new PhoneBridgeException("UI tree is not valid XML.");
        }

        var nodes = document.Descendants("node").ToArray();
        if (nodes.Length == 0)
        {
            return [];
        }

        var hasScreen = TryParseRect(
            nodes[0].Attribute("bounds")?.Value,
            out _,
            out _,
            out var screenRight,
            out var screenBottom);

        var elements = new List<UiElement>();
        foreach (var node in nodes)
        {
            if (!TryParseRect(node.Attribute("bounds")?.Value, out var x1, out var y1, out var x2, out var y2))
            {
                continue;
            }

            if (x2 <= x1 || y2 <= y1)
            {
                continue;
            }

            if (hasScreen && (x1 >= screenRight || y1 >= screenBottom || x2 <= 0 || y2 <= 0))
            {
                continue;
            }

            var text = Attribute(node, "text");
            var description = Attribute(node, "content-desc");
            var clickable = Flag(node, "clickable");
            var longClickable = Flag(node, "long-clickable");
            var scrollable = Flag(node, "scrollable");
            var checkable = Flag(node, "checkable");
            var isChecked = Flag(node, "checked");
            var selected = Flag(node, "selected");
            var enabled = node.Attribute("enabled") is null || Flag(node, "enabled");

            var interactive = clickable || longClickable || scrollable ||
                              checkable || isChecked || selected || !enabled;
            if (text.Length == 0 && description.Length == 0 && !interactive)
            {
                continue;
            }

            var flags = new List<string>();
            if (clickable)
            {
                flags.Add("clickable");
            }

            if (longClickable)
            {
                flags.Add("long-clickable");
            }

            if (scrollable)
            {
                flags.Add("scrollable");
            }

            if (checkable)
            {
                flags.Add("checkable");
            }

            if (checkable || isChecked)
            {
                flags.Add("checked=" + (isChecked ? "true" : "false"));
            }

            if (selected)
            {
                flags.Add("selected");
            }

            if (!enabled)
            {
                flags.Add("disabled");
            }

            var label = text.Length > 0
                ? text
                : description.Length > 0
                    ? description
                    : ShortId(Attribute(node, "resource-id"));

            elements.Add(new UiElement(
                elements.Count,
                (x1 + x2) / 2,
                (y1 + y2) / 2,
                ShortClass(Attribute(node, "class")),
                Sanitize(label),
                node.Attribute("bounds")!.Value,
                string.Join(" ", flags),
                Attribute(node, "package")));
        }

        return elements;
    }

    public static string RenderScreen(IReadOnlyList<UiElement> elements, int maxNodes = 150)
    {
        var package = elements
            .GroupBy(element => element.Package)
            .OrderByDescending(group => group.Count())
            .FirstOrDefault()?.Key;

        var lines = new List<string>
        {
            $"Screen: {PackageOrUnknown(package)} ({elements.Count} elements)"
        };

        foreach (var element in elements.Take(maxNodes))
        {
            var parts = new List<string> { $"#{element.Index}" };
            if (element.ShortClass.Length > 0)
            {
                parts.Add($"[{element.ShortClass}]");
            }

            if (element.Label.Length > 0)
            {
                parts.Add($"\"{element.Label}\"");
            }

            parts.Add(element.Bounds);
            if (element.Flags.Length > 0)
            {
                parts.Add(element.Flags);
            }

            lines.Add(string.Join(" ", parts));
        }

        if (elements.Count > maxNodes)
        {
            lines.Add($"... {elements.Count - maxNodes} more nodes omitted");
        }

        return string.Join("\n", lines);
    }

    private static string PackageOrUnknown(string? package) =>
        string.IsNullOrEmpty(package) ? "unknown" : package;

    private static string ShortId(string resourceId)
    {
        var slash = resourceId.LastIndexOf('/');
        return slash >= 0 ? resourceId[(slash + 1)..] : resourceId;
    }

    private static string ShortClass(string className)
    {
        var dot = className.LastIndexOf('.');
        return dot >= 0 ? className[(dot + 1)..] : className;
    }

    private static string Sanitize(string value)
    {
        var cleaned = value
            .Replace('\n', ' ')
            .Replace('\r', ' ')
            .Replace('\t', ' ')
            .Replace('"', '\'')
            .Trim();

        return cleaned.Length <= 100 ? cleaned : cleaned[..100] + "...";
    }

    private static string Attribute(XElement node, string name) =>
        node.Attribute(name)?.Value ?? string.Empty;

    private static bool Flag(XElement node, string name) =>
        string.Equals(node.Attribute(name)?.Value, "true", StringComparison.OrdinalIgnoreCase);

    private static bool TryParseRect(string? bounds, out int x1, out int y1, out int x2, out int y2)
    {
        x1 = 0;
        y1 = 0;
        x2 = 0;
        y2 = 0;
        var match = Regex.Match(bounds ?? string.Empty, @"^\[(\d+),(\d+)\]\[(\d+),(\d+)\]$");
        if (!match.Success)
        {
            return false;
        }

        x1 = int.Parse(match.Groups[1].Value);
        y1 = int.Parse(match.Groups[2].Value);
        x2 = int.Parse(match.Groups[3].Value);
        y2 = int.Parse(match.Groups[4].Value);
        return true;
    }
}
