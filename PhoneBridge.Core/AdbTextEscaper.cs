using System.Text;

namespace PhoneBridge.Core;

public static class AdbTextEscaper
{
    public static string Escape(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var normalized = text
            .Replace("\r\n", " ", StringComparison.Ordinal)
            .Replace('\r', ' ')
            .Replace('\n', ' ');

        var builder = new StringBuilder(normalized.Length + 8);
        foreach (var ch in normalized)
        {
            switch (ch)
            {
                case ' ':
                    builder.Append("%s");
                    break;
                case '\\':
                case '\'':
                case '"':
                case '`':
                case '$':
                case '&':
                case '|':
                case ';':
                case '<':
                case '>':
                case '(':
                case ')':
                case '*':
                case '?':
                case '~':
                case '#':
                case '!':
                    builder.Append('\\').Append(ch);
                    break;
                default:
                    builder.Append(ch);
                    break;
            }
        }

        return builder.ToString();
    }
}
