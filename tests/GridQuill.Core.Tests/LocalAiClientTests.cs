using System.Net;
using System.Net.Http;
using System.Text;
using GridQuill.Core;

namespace GridQuill.Core.Tests;

public class LocalAiClientTests
{
    [Theory]
    [InlineData("http://localhost:11434", "http://localhost:11434/v1/chat/completions")]
    [InlineData("http://127.0.0.1:8080/v1", "http://127.0.0.1:8080/v1/chat/completions")]
    [InlineData("http://[::1]:9000/v1/chat/completions", "http://[::1]:9000/v1/chat/completions")]
    public void TryBuildChatCompletionsUri_NormalizesLoopbackPaths(string input, string expected)
    {
        var ok = LocalAiEndpoint.TryBuildChatCompletionsUri(input, out var uri, out var error);

        Assert.True(ok, error);
        Assert.NotNull(uri);
        Assert.Equal(expected, uri!.ToString());
    }

    [Fact]
    public void TryBuildChatCompletionsUri_RejectsNonLoopbackHosts()
    {
        var ok = LocalAiEndpoint.TryBuildChatCompletionsUri("https://example.com/v1", out _, out var error);

        Assert.False(ok);
        Assert.Contains("localhost", error, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ExtractAssistantText_HandlesStringAndArrayContentShapes()
    {
        const string stringShape = """
        {
          "choices": [
            { "message": { "role": "assistant", "content": "hello" } }
          ]
        }
        """;

        const string arrayShape = """
        {
          "choices": [
            {
              "message": {
                "role": "assistant",
                "content": [
                  { "type": "text", "text": "line 1" },
                  { "type": "text", "text": "line 2" }
                ]
              }
            }
          ]
        }
        """;

        Assert.Equal("hello", LocalAiResponseParser.ExtractAssistantText(stringShape));
        Assert.Equal("line 1\nline 2", LocalAiResponseParser.ExtractAssistantText(arrayShape));
    }

    [Fact]
    public void ParseLineList_StripsBulletsAndRequiresExpectedCount()
    {
        const string text = """
        - First
        2. Second
        * Third
        """;

        var parsed = LocalAiResponseParser.ParseLineList(text, 3);

        Assert.Equal(["First", "Second", "Third"], parsed);

        Assert.Throws<FormatException>(() => LocalAiResponseParser.ParseLineList(text, 2));
    }

    [Fact]
    public async Task GenerateTableAsync_ParsesMarkdownTableFromChatResponse()
    {
        var handler = new StubHttpMessageHandler(request =>
        {
            if (request.Method == HttpMethod.Post && request.RequestUri is not null)
            {
                const string response = """
                {
                  "choices": [
                    {
                      "message": {
                        "role": "assistant",
                        "content": "| Name | Score |\n| --- | ---: |\n| Ada | 42 |\n| Lin | 17 |"
                      }
                    }
                  ]
                }
                """;

                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(response, Encoding.UTF8, "application/json")
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        });

        var client = new LocalAiClient(new HttpClient(handler));
        var model = await client.GenerateTableAsync(new LocalAiConfiguration("http://localhost:11434", "tiny-model"), "make a score table");

        Assert.Equal(["Name", "Score"], model.Headers);
        Assert.Equal(2, model.Rows.Count);
        Assert.Equal(["Ada", "42"], model.Rows[0]);
        Assert.Equal(["Lin", "17"], model.Rows[1]);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, Task<HttpResponseMessage>> responder)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return responder(request);
        }
    }
}
