using System;
using System.Net.Http;
using System.Text;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace GBXAssistant.Agent
{
    public sealed class ApiException : Exception
    {
        public int Status { get; }
        public ApiException(int status, string message) : base(message) { Status = status; }
    }

    /// <summary>Minimal Messages API client.</summary>
    public sealed class AnthropicClient
    {
        private const string FallbackVersion = "2023-06-01";
        private static readonly HttpClient Http = new HttpClient
        {
            BaseAddress = new Uri("https://api.anthropic.com/"),
            Timeout = TimeSpan.FromSeconds(120)
        };

        private readonly string _apiKey;
        private string _version;

        public AnthropicClient(string apiKey, string apiVersion)
        {
            _apiKey = apiKey;
            _version = string.IsNullOrWhiteSpace(apiVersion) ? FallbackVersion : apiVersion;
        }

        /// <summary>Optional anthropic-beta header value.</summary>
        public string? Beta { get; set; }

        public async Task<JsonObject> CreateMessageAsync(JsonObject body, CancellationToken ct)
        {
            try
            {
                return await SendAsync(body, ct);
            }
            catch (ApiException ex) when (ex.Status == 400 && _version != FallbackVersion &&
                                          ex.Message.Contains("anthropic-version", StringComparison.OrdinalIgnoreCase))
            {
                _version = FallbackVersion;
                return await SendAsync(body, ct);
            }
        }

        private async Task<JsonObject> SendAsync(JsonObject body, CancellationToken ct)
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, "v1/messages");
            req.Headers.Add("x-api-key", _apiKey);
            req.Headers.Add("anthropic-version", _version);
            if (!string.IsNullOrEmpty(Beta)) req.Headers.Add("anthropic-beta", Beta);
            req.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");

            using var resp = await Http.SendAsync(req, ct);
            string text = await resp.Content.ReadAsStringAsync(ct);

            if (!resp.IsSuccessStatusCode)
            {
                string message = text;
                try
                {
                    var err = JsonNode.Parse(text);
                    message = err?["error"]?["message"]?.GetValue<string>() ?? text;
                }
                catch { }
                throw new ApiException((int)resp.StatusCode, message);
            }

            return JsonNode.Parse(text)?.AsObject() ?? throw new ApiException(0, "Empty response");
        }

        /// <summary>Small request used by Settings to check the key and model.</summary>
        public async Task TestAsync(string model, CancellationToken ct)
        {
            var body = new JsonObject
            {
                ["model"] = model,
                ["max_tokens"] = 8,
                ["messages"] = new JsonArray
                {
                    new JsonObject { ["role"] = "user", ["content"] = "Reply with OK." }
                }
            };
            await CreateMessageAsync(body, ct);
        }
    }
}
