using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace GridQuill.Core;

public static partial class LocalAiResponseParser
{
    private static readonly Regex ListPrefixRegex = ListPrefix();

    public static string ExtractAssistantText(string chatCompletionJson)
    {
        if (string.IsNullOrWhiteSpace(chatCompletionJson))
        {
            throw new FormatException("Empty local-AI response.");
        }

        using var doc = JsonDocument.Parse(chatCompletionJson);
        if (!doc.RootElement.TryGetProperty("choices", out var choices) || choices.ValueKind != JsonValueKind.Array)
        {
            throw new FormatException("Local-AI response missing 'choices'.");
        }

        foreach (var choice in choices.EnumerateArray())
        {
            if (!choice.TryGetProperty("message", out var message) || message.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            if (!message.TryGetProperty("content", out var content))
            {
                continue;
            }

            if (content.ValueKind == JsonValueKind.String)
            {
                var value = content.GetString();
                if (!string.IsNullOrWhiteSpace(value))
                {
                    return value.Trim();
                }
            }

            if (content.ValueKind == JsonValueKind.Array)
            {
                var builder = new StringBuilder();
                foreach (var part in content.EnumerateArray())
                {
                    if (part.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    if (part.TryGetProperty("text", out var textNode) && textNode.ValueKind == JsonValueKind.String)
                    {
                        var text = textNode.GetString();
                        if (!string.IsNullOrWhiteSpace(text))
                        {
                            if (builder.Length > 0)
                            {
                                builder.AppendLine();
                            }

                            builder.Append(text.Trim());
                        }
                    }
                }

                if (builder.Length > 0)
                {
                    return builder.ToString();
                }
            }
        }

        throw new FormatException("Local-AI response did not include assistant content.");
    }

    public static IReadOnlyList<string> ParseLineList(string text, int expectedCount)
    {
        if (expectedCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(expectedCount));
        }

        if (expectedCount == 0)
        {
            return [];
        }

        var unwrapped = UnwrapFencedCode(text ?? string.Empty);
        var lines = unwrapped
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .Select(static line => NormalizeLine(line))
            .Where(static line => line.Length > 0)
            .ToList();

        if (lines.Count != expectedCount)
        {
            throw new FormatException($"Expected {expectedCount} line(s) from local AI, but got {lines.Count}.");
        }

        return lines;
    }

    public static string UnwrapFencedCode(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return string.Empty;
        }

        var trimmed = text.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal) || !trimmed.EndsWith("```", StringComparison.Ordinal))
        {
            return trimmed;
        }

        var lines = trimmed
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n')
            .ToList();

        if (lines.Count >= 2)
        {
            lines.RemoveAt(0);
            lines.RemoveAt(lines.Count - 1);
        }

        return string.Join('\n', lines).Trim();
    }

    private static string NormalizeLine(string line)
    {
        var trimmed = line.Trim();
        if (trimmed.Length == 0)
        {
            return string.Empty;
        }

        return ListPrefixRegex.Replace(trimmed, string.Empty).Trim();
    }

    [GeneratedRegex("^(?:[-*•]|\\d+[.)])\\s+")]
    private static partial Regex ListPrefix();
}
