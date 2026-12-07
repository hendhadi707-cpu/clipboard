using System.Text.RegularExpressions;

namespace ClipboardManager.Services;

public static partial class SensitiveDataFilter
{
    [GeneratedRegex(@"-----BEGIN (?:RSA |EC |OPENSSH |PGP )?PRIVATE KEY-----", RegexOptions.Compiled)]
    private static partial Regex PrivateKeyRegex();

    [GeneratedRegex(@"^(?:ghp|gho|ghu|ghs|ghr)_[A-Za-z0-9]{24,}$", RegexOptions.Compiled)]
    private static partial Regex GitHubTokenRegex();

    [GeneratedRegex(@"^sk_(?:live|test)_[A-Za-z0-9]{16,}$", RegexOptions.Compiled)]
    private static partial Regex StripeKeyRegex();

    [GeneratedRegex(@"^AKIA[0-9A-Z]{16}$", RegexOptions.Compiled)]
    private static partial Regex AwsAccessKeyRegex();

    [GeneratedRegex(@"^eyJ[A-Za-z0-9_-]{10,}\.eyJ[A-Za-z0-9_-]{10,}\.[A-Za-z0-9_-]{10,}$", RegexOptions.Compiled)]
    private static partial Regex JwtRegex();

    public static bool IsLikelySensitive(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var trimmed = text.Trim();

        if (PrivateKeyRegex().IsMatch(trimmed) ||
            GitHubTokenRegex().IsMatch(trimmed) ||
            StripeKeyRegex().IsMatch(trimmed) ||
            AwsAccessKeyRegex().IsMatch(trimmed) ||
            JwtRegex().IsMatch(trimmed))
        {
            return true;
        }

        // Heuristic for single-line high-entropy password strings (no spaces, 10..64 chars, mixed classes)
        if (!trimmed.Contains(' ') && !trimmed.Contains('\n') && trimmed.Length is >= 10 and <= 64)
        {
            if (trimmed.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                trimmed.Contains(":\\"))
            {
                return false;
            }

            bool hasUpper = trimmed.Any(char.IsUpper);
            bool hasLower = trimmed.Any(char.IsLower);
            bool hasDigit = trimmed.Any(char.IsDigit);
            bool hasSymbol = trimmed.Any(c => !char.IsLetterOrDigit(c));

            int classes = (hasUpper ? 1 : 0) + (hasLower ? 1 : 0) + (hasDigit ? 1 : 0) + (hasSymbol ? 1 : 0);
            if (classes == 4 && trimmed.Length >= 12)
                return true;
        }

        return false;
    }
}
