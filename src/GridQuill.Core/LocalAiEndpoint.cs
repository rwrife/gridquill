using System.Net;

namespace GridQuill.Core;

public static class LocalAiEndpoint
{
    public static bool TryBuildChatCompletionsUri(string endpoint, out Uri? uri, out string? error)
    {
        uri = null;
        error = null;

        if (string.IsNullOrWhiteSpace(endpoint))
        {
            error = "Endpoint is empty.";
            return false;
        }

        if (!Uri.TryCreate(endpoint.Trim(), UriKind.Absolute, out var parsed))
        {
            error = "Endpoint must be an absolute URL, such as http://localhost:11434.";
            return false;
        }

        if (!string.Equals(parsed.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(parsed.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
        {
            error = "Endpoint must use http or https.";
            return false;
        }

        if (!IsLoopbackHost(parsed.Host))
        {
            error = "Endpoint host must be localhost/loopback only.";
            return false;
        }

        var builder = new UriBuilder(parsed)
        {
            Query = string.Empty,
            Fragment = string.Empty
        };

        var path = builder.Path.TrimEnd('/');
        if (string.IsNullOrEmpty(path))
        {
            builder.Path = "/v1/chat/completions";
        }
        else if (path.EndsWith("/v1/chat/completions", StringComparison.OrdinalIgnoreCase))
        {
            builder.Path = path;
        }
        else if (path.EndsWith("/v1", StringComparison.OrdinalIgnoreCase))
        {
            builder.Path = $"{path}/chat/completions";
        }
        else
        {
            builder.Path = $"{path}/v1/chat/completions";
        }

        uri = builder.Uri;
        return true;
    }

    public static Uri BuildChatCompletionsUri(string endpoint)
    {
        if (TryBuildChatCompletionsUri(endpoint, out var uri, out var error) && uri is not null)
        {
            return uri;
        }

        throw new InvalidOperationException(error ?? "Invalid local AI endpoint.");
    }

    public static bool IsLoopbackHost(string host)
    {
        if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (IPAddress.TryParse(host, out var ipAddress))
        {
            return IPAddress.IsLoopback(ipAddress);
        }

        return false;
    }
}
