using System.Text.RegularExpressions;

namespace PhoneBridge.Core;

public static class AdbPackageManagerParser
{
    private const string PackagePrefix = "package:";

    public static IReadOnlyList<string> MatchPackages(string pmListOutput, string query)
    {
        var matches = new List<string>();
        if (string.IsNullOrWhiteSpace(pmListOutput) || string.IsNullOrWhiteSpace(query))
        {
            return matches;
        }

        foreach (var line in pmListOutput.Split('\n'))
        {
            var trimmed = line.Trim();
            if (!trimmed.StartsWith(PackagePrefix, StringComparison.Ordinal))
            {
                continue;
            }

            var packageId = trimmed[PackagePrefix.Length..];
            if (packageId.Contains(query, StringComparison.OrdinalIgnoreCase))
            {
                matches.Add(packageId);
            }
        }

        return matches;
    }

    public static bool IsPackageName(string value) =>
        Regex.IsMatch(value, "^[A-Za-z0-9_.]+$");
}
