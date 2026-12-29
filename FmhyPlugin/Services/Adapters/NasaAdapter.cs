using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FmhyPlugin.Models;
using Microsoft.Extensions.Logging;

namespace FmhyPlugin.Services.Adapters
{
    /// <summary>
    /// NASA Image and Video Library adapter (public API, no key required).
    /// </summary>
    public class NasaAdapter : IMovieSourceAdapter
    {
        private const string ApiEndpoint = "https://images-api.nasa.gov";
        private const string DetailsEndpoint = "https://images.nasa.gov/details/";

        private readonly ILogger<NasaAdapter> _logger;

        public NasaAdapter(ILogger<NasaAdapter> logger)
        {
            _logger = logger;
        }

        public string SourceId => "nasa";

        public Task<List<MovieItem>> GetFeaturedAsync(ContentAdapterContext context, CancellationToken cancellationToken)
        {
            return QueryAsync(context, null, 1, cancellationToken);
        }

        public Task<List<MovieItem>> SearchAsync(string query, int page, ContentAdapterContext context, CancellationToken cancellationToken)
        {
            return QueryAsync(context, query, Math.Max(1, page), cancellationToken);
        }

        public async Task<List<StreamLink>> GetStreamLinksAsync(
            string movieId,
            ContentAdapterContext context,
            CancellationToken cancellationToken)
        {
            var links = new List<StreamLink>();
            if (string.IsNullOrWhiteSpace(movieId))
            {
                return links;
            }

            var nasaId = movieId.Trim();
            var encodedId = Uri.EscapeDataString(nasaId);

            links.Add(new StreamLink
            {
                Url = DetailsEndpoint + encodedId,
                Quality = "Details page",
                Format = "html",
                Language = "en",
                Provider = "NASA",
                IsDirectPlay = false
            });

            try
            {
                var url = $"{ApiEndpoint}/asset/{encodedId}";
                using var doc = await AdapterHelpers.GetJsonAsync(
                    context.HttpClient,
                    url,
                    context.UserAgent,
                    _logger,
                    cancellationToken).ConfigureAwait(false);

                if (doc == null
                    || !doc.RootElement.TryGetProperty("collection", out var collection)
                    || !collection.TryGetProperty("items", out var items)
                    || items.ValueKind != JsonValueKind.Array)
                {
                    return links;
                }

                var videoUrls = new List<string>();
                foreach (var item in items.EnumerateArray())
                {
                    var href = AdapterHelpers.GetString(item, "href");
                    if (string.IsNullOrWhiteSpace(href) || !IsVideoUrl(href))
                    {
                        continue;
                    }

                    var normalizedHref = href.Replace("http://", "https://", StringComparison.OrdinalIgnoreCase);
                    videoUrls.Add(Uri.TryCreate(normalizedHref, UriKind.Absolute, out var videoUri)
                        ? videoUri.AbsoluteUri
                        : normalizedHref.Replace(" ", "%20", StringComparison.Ordinal));
                }

                foreach (var urlCandidate in videoUrls
                    .OrderBy(VideoPreference)
                    .Take(2))
                {
                    var extension = System.IO.Path.GetExtension(urlCandidate).TrimStart('.');
                    links.Add(new StreamLink
                    {
                        Url = urlCandidate,
                        Quality = QualityFromName(urlCandidate),
                        Format = string.IsNullOrWhiteSpace(extension) ? "mp4" : extension.ToLowerInvariant(),
                        Language = "en",
                        Provider = "NASA",
                        IsDirectPlay = true
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to load NASA asset info for {NasaId}.", nasaId);
            }

            return links;
        }

        private async Task<List<MovieItem>> QueryAsync(
            ContentAdapterContext context,
            string? query,
            int page,
            CancellationToken cancellationToken)
        {
            var movies = new List<MovieItem>();
            var pageSize = Math.Clamp(context.MaxResults, 1, 50);
            var url = $"{ApiEndpoint}/search?media_type=video&page={page}&page_size={pageSize}";
            if (!string.IsNullOrWhiteSpace(query))
            {
                url += $"&q={Uri.EscapeDataString(query.Trim())}";
            }

            using var doc = await AdapterHelpers.GetJsonAsync(
                context.HttpClient,
                url,
                context.UserAgent,
                _logger,
                cancellationToken).ConfigureAwait(false);

            if (doc == null
                || !doc.RootElement.TryGetProperty("collection", out var collection)
                || !collection.TryGetProperty("items", out var items)
                || items.ValueKind != JsonValueKind.Array)
            {
                return movies;
            }

            foreach (var item in items.EnumerateArray())
            {
                JsonElement dataElement = default;
                var hasData = item.TryGetProperty("data", out var data)
                    && data.ValueKind == JsonValueKind.Array
                    && data.GetArrayLength() > 0;
                if (hasData)
                {
                    dataElement = data[0];
                }

                var nasaId = hasData ? AdapterHelpers.GetString(dataElement, "nasa_id").Trim() : string.Empty;
                var title = hasData ? AdapterHelpers.CleanText(AdapterHelpers.GetString(dataElement, "title")) : string.Empty;
                if (string.IsNullOrWhiteSpace(nasaId) || string.IsNullOrWhiteSpace(title))
                {
                    continue;
                }

                var description = hasData
                    ? AdapterHelpers.CleanText(AdapterHelpers.GetString(dataElement, "description"))
                    : string.Empty;
                var dateCreated = hasData ? AdapterHelpers.GetString(dataElement, "date_created") : string.Empty;
                var year = dateCreated.Length >= 4 ? dateCreated.Substring(0, 4) : string.Empty;
                var thumbnail = GetThumbnail(item);

                movies.Add(new MovieItem
                {
                    Id = nasaId,
                    Title = title,
                    Overview = AdapterHelpers.Truncate(description, 500),
                    Year = year,
                    PosterUrl = thumbnail,
                    StreamUrl = DetailsEndpoint + Uri.EscapeDataString(nasaId),
                    SourceId = SourceId,
                    SourceName = "NASA",
                    Quality = "Original",
                    Category = "classics",
                    Genres = new List<string> { "Science", "Space" }
                });
            }

            return movies;
        }

        private static string GetThumbnail(JsonElement item)
        {
            if (!item.TryGetProperty("links", out var links) || links.ValueKind != JsonValueKind.Array)
            {
                return string.Empty;
            }

            string fallback = string.Empty;
            foreach (var link in links.EnumerateArray())
            {
                var href = AdapterHelpers.GetString(link, "href");
                if (string.IsNullOrWhiteSpace(href))
                {
                    continue;
                }

                if (fallback.Length == 0)
                {
                    fallback = href;
                }

                if (href.Contains("~medium.", StringComparison.OrdinalIgnoreCase)
                    || href.Contains("~small.", StringComparison.OrdinalIgnoreCase))
                {
                    return NormalizeUrl(href);
                }
            }

            return NormalizeUrl(fallback);
        }

        private static string NormalizeUrl(string url)
        {
            var normalized = url.Replace("http://", "https://", StringComparison.OrdinalIgnoreCase);
            return Uri.TryCreate(normalized, UriKind.Absolute, out var uri)
                ? uri.AbsoluteUri
                : normalized.Replace(" ", "%20", StringComparison.Ordinal);
        }

        private static bool IsVideoUrl(string href)
        {
            var extension = System.IO.Path.GetExtension(href).ToLowerInvariant();
            return extension is ".mp4" or ".mov" or ".m4v" or ".webm";
        }

        private static int VideoPreference(string url)
        {
            if (url.Contains("~orig.", StringComparison.OrdinalIgnoreCase))
            {
                return 0;
            }

            if (url.Contains("~large.", StringComparison.OrdinalIgnoreCase))
            {
                return 1;
            }

            if (url.Contains("~medium.", StringComparison.OrdinalIgnoreCase))
            {
                return 2;
            }

            return 3;
        }

        private static string QualityFromName(string url)
        {
            if (url.Contains("~orig.", StringComparison.OrdinalIgnoreCase))
            {
                return "Original";
            }

            if (url.Contains("~large.", StringComparison.OrdinalIgnoreCase))
            {
                return "Large";
            }

            if (url.Contains("~medium.", StringComparison.OrdinalIgnoreCase))
            {
                return "Medium";
            }

            return "Direct";
        }
    }
}
