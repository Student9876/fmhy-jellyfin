using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using HtmlAgilityPack;
using Microsoft.Extensions.Logging;

namespace FmhyPlugin.Services.Adapters
{
    internal static class AdapterHelpers
    {
        public static HttpRequestMessage CreateGet(string url, string userAgent)
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
            request.Headers.TryAddWithoutValidation("Accept", "application/json");
            return request;
        }

        public static async Task<JsonDocument?> GetJsonAsync(
            HttpClient httpClient,
            string url,
            string userAgent,
            ILogger logger,
            CancellationToken cancellationToken)
        {
            try
            {
                using var request = CreateGet(url, userAgent);
                using var response = await httpClient
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);

                if (!response.IsSuccessStatusCode)
                {
                    logger.LogDebug("API request to {Url} returned HTTP {StatusCode}.", url, (int)response.StatusCode);
                    return null;
                }

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
                return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogDebug(ex, "API request to {Url} failed.", url);
                return null;
            }
        }

        public static string GetString(JsonElement element, string propertyName)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(propertyName, out var value))
            {
                return string.Empty;
            }

            return ElementToString(value);
        }

        public static string GetFirstString(JsonElement element, string propertyName)
        {
            if (element.ValueKind != JsonValueKind.Object || !element.TryGetProperty(propertyName, out var value))
            {
                return string.Empty;
            }

            return ElementToString(value);
        }

        public static string CleanText(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            try
            {
                var doc = new HtmlDocument();
                doc.LoadHtml(value);
                value = HtmlEntity.DeEntitize(doc.DocumentNode.InnerText);
            }
            catch
            {
                // Fall back to the raw string when HTML cleaning fails.
            }

            return string.Join(" ", (value ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Trim();
        }

        public static string Truncate(string value, int maxLength)
        {
            if (string.IsNullOrEmpty(value) || value.Length <= maxLength)
            {
                return value;
            }

            return value.Substring(0, maxLength).TrimEnd() + "...";
        }

        public static string EncodePath(string path)
        {
            return string.Join("/", path.Split('/').Select(Uri.EscapeDataString));
        }

        private static string ElementToString(JsonElement value)
        {
            return value.ValueKind switch
            {
                JsonValueKind.String => value.GetString() ?? string.Empty,
                JsonValueKind.Number => value.GetRawText(),
                JsonValueKind.Array => value.EnumerateArray().Select(ElementToString).FirstOrDefault(s => !string.IsNullOrWhiteSpace(s)) ?? string.Empty,
                _ => string.Empty
            };
        }
    }
}
