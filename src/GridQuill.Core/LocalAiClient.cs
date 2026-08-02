using System.Net.Http.Json;
using System.Text;

namespace GridQuill.Core;

public sealed record LocalAiConfiguration(string Endpoint, string Model)
{
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Endpoint) && !string.IsNullOrWhiteSpace(Model);
}

public sealed class LocalAiClient
{
    private readonly HttpClient _httpClient;

    public LocalAiClient(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? CreateDefaultHttpClient();
    }

    public async Task<bool> IsAvailableAsync(LocalAiConfiguration configuration, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        if (!configuration.IsConfigured)
        {
            return false;
        }

        if (!LocalAiEndpoint.TryBuildChatCompletionsUri(configuration.Endpoint, out var chatUri, out _))
        {
            return false;
        }

        var modelsUri = new Uri(chatUri!, "../models");

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, modelsUri);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                return true;
            }
        }
        catch
        {
            // Fall back to a lightweight chat completion probe below.
        }

        try
        {
            _ = await SendChatAsync(
                configuration,
                systemPrompt: "You are a local helper. Reply with exactly OK.",
                userPrompt: "OK",
                cancellationToken);

            return true;
        }
        catch
        {
            return false;
        }
    }

    public async Task<TableModel> GenerateTableAsync(
        LocalAiConfiguration configuration,
        string naturalLanguagePrompt,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(naturalLanguagePrompt))
        {
            throw new ArgumentException("Prompt cannot be empty.", nameof(naturalLanguagePrompt));
        }

        var responseText = await SendChatAsync(
            configuration,
            systemPrompt: "You convert user requests into GitHub-Flavored Markdown tables. Return ONLY one markdown pipe table. No prose.",
            userPrompt: naturalLanguagePrompt,
            cancellationToken);

        if (GfmTableParser.TryParse(responseText, out var model))
        {
            model.NormalizeInPlace();
            return model;
        }

        var unwrapped = LocalAiResponseParser.UnwrapFencedCode(responseText);
        if (GfmTableParser.TryParse(unwrapped, out model))
        {
            model.NormalizeInPlace();
            return model;
        }

        if (DelimitedTableInterop.TryParseDelimited(unwrapped, '\t', out model) ||
            DelimitedTableInterop.TryParseDelimited(unwrapped, ',', out model))
        {
            model.NormalizeInPlace();
            return model;
        }

        throw new FormatException("Local AI response did not contain a valid table.");
    }

    public async Task<IReadOnlyList<string>> CleanColumnAsync(
        LocalAiConfiguration configuration,
        string columnName,
        IReadOnlyList<string> values,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(values);

        if (values.Count == 0)
        {
            return [];
        }

        var inputLines = string.Join("\n", values.Select(static v => v ?? string.Empty));
        var prompt = $"""
        Normalize this column's values consistently.

        Column name: {columnName}
        Row count: {values.Count}

        Input values (one per line):
        {inputLines}

        Return exactly {values.Count} lines, one cleaned value per input row in the same order.
        No markdown, no bullets, no numbering.
        """;

        var responseText = await SendChatAsync(
            configuration,
            systemPrompt: "You clean column values. Keep row count and order exactly the same.",
            userPrompt: prompt,
            cancellationToken);

        return LocalAiResponseParser.ParseLineList(responseText, values.Count);
    }

    public async Task<IReadOnlyList<string>> SuggestHeadersAsync(
        LocalAiConfiguration configuration,
        IReadOnlyList<IReadOnlyList<string>> sampleRows,
        int columnCount,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sampleRows);

        if (columnCount <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(columnCount));
        }

        var rowsToSend = sampleRows
            .Take(8)
            .Select(row => string.Join("\t", row.Take(columnCount).Select(static cell => cell ?? string.Empty)))
            .ToList();

        if (rowsToSend.Count == 0)
        {
            rowsToSend.Add(string.Join("\t", Enumerable.Repeat(string.Empty, columnCount)));
        }

        var prompt = $"""
        Suggest concise, descriptive column headers for this header-less tabular data.

        Column count: {columnCount}
        Sample data rows (TSV):
        {string.Join("\n", rowsToSend)}

        Return exactly {columnCount} lines, one header per line.
        No markdown, no bullets, no numbering.
        """;

        var responseText = await SendChatAsync(
            configuration,
            systemPrompt: "You propose clean table headers.",
            userPrompt: prompt,
            cancellationToken);

        var parsed = LocalAiResponseParser.ParseLineList(responseText, columnCount)
            .Select(static value => string.IsNullOrWhiteSpace(value) ? "Column" : value.Trim())
            .ToList();

        return parsed;
    }

    private async Task<string> SendChatAsync(
        LocalAiConfiguration configuration,
        string systemPrompt,
        string userPrompt,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        if (!configuration.IsConfigured)
        {
            throw new InvalidOperationException("Local AI is not configured. Set both endpoint and model.");
        }

        var chatCompletionsUri = LocalAiEndpoint.BuildChatCompletionsUri(configuration.Endpoint);

        var payload = new
        {
            model = configuration.Model,
            temperature = 0.1,
            messages = new object[]
            {
                new { role = "system", content = systemPrompt },
                new { role = "user", content = userPrompt }
            }
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, chatCompletionsUri)
        {
            Content = JsonContent.Create(payload)
        };

        request.Headers.TryAddWithoutValidation("Accept", "application/json");

        using var response = await _httpClient.SendAsync(request, cancellationToken);
        var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var detail = CompactForError(responseBody);
            throw new InvalidOperationException(
                $"Local AI request failed ({(int)response.StatusCode} {response.ReasonPhrase}). {detail}");
        }

        return LocalAiResponseParser.ExtractAssistantText(responseBody);
    }

    private static HttpClient CreateDefaultHttpClient()
    {
        var handler = new HttpClientHandler
        {
            AllowAutoRedirect = false
        };

        return new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(12)
        };
    }

    private static string CompactForError(string responseBody)
    {
        if (string.IsNullOrWhiteSpace(responseBody))
        {
            return "Response body was empty.";
        }

        var unwrapped = LocalAiResponseParser.UnwrapFencedCode(responseBody);
        var singleLine = unwrapped
            .Replace("\r\n", "\n", StringComparison.Ordinal)
            .Replace('\r', '\n')
            .Split('\n', StringSplitOptions.RemoveEmptyEntries)
            .FirstOrDefault() ?? string.Empty;

        singleLine = singleLine.Trim();
        if (singleLine.Length > 240)
        {
            singleLine = singleLine[..240] + "…";
        }

        return singleLine.Length == 0 ? "Response body was empty." : singleLine;
    }
}
