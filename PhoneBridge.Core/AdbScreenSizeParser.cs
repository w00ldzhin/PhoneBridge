using System.Text.RegularExpressions;

namespace PhoneBridge.Core;

public static class AdbScreenSizeParser
{
    public static bool TryParse(string wmSizeOutput, out int width, out int height)
    {
        width = 0;
        height = 0;
        var match = Regex.Match(wmSizeOutput ?? string.Empty, @"(\d{2,5})x(\d{2,5})");
        if (!match.Success)
        {
            return false;
        }

        width = int.Parse(match.Groups[1].Value);
        height = int.Parse(match.Groups[2].Value);
        return true;
    }
}
