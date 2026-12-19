using System.Text.RegularExpressions;

namespace PhoneBridge.Core;

public static class AdbFocusParser
{
    private static readonly Regex[] Patterns =
    [
        new(@"topResumedActivity:\s*ActivityRecord\{[^}]*?\b[uU]0\s+(?<focus>[^\s}]+)",
            RegexOptions.Compiled),
        new(@"mResumedActivity:\s*ActivityRecord\{[^}]*?\b[uU]0\s+(?<focus>[^\s}]+)",
            RegexOptions.Compiled),
        new(@"mCurrentFocus=Window\{[^}]*?\b[uU]0\s+(?<focus>[^\s}]+)",
            RegexOptions.Compiled)
    ];

    public static bool TryParse(string output, out string focus)
    {
        focus = string.Empty;
        foreach (var pattern in Patterns)
        {
            var match = pattern.Match(output);
            if (match.Success)
            {
                focus = match.Groups["focus"].Value;
                return true;
            }
        }

        return false;
    }
}