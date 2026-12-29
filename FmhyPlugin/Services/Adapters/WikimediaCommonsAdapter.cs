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
    /// Wikimedia Commons video adapter backed by the MediaWiki API.
    /// </summary>
    public class WikimediaCommonsAdapter : IMovieSourceAdapter
    {
        private const string ApiEndpoint = "https://commons.wikimedia.org/w/api.php";
        private const string CommonsFilePrefix = "https://commons.wikimedia.org/wiki/";

        private readonly ILogger<WikimediaCommonsAdapter> _logger;

        public WikimediaCommonsAdapter(ILogger<WikimediaCommonsAdapter> logger)
        {
            _logger = logger;
        }

        public string SourceId => "wikimedia";

        public Task<List<MovieItem>> GetFeaturedAsync(ContentAdapterContext context, CancellationToken cancellationToken)
        {
            return FetchAsync(context, "filetype:video", 1, cancellationToken);
        }

        public Task<List<MovieItem>> SearchAsync(string query, int page, ContentAdapterContext context, CancellationToken cancellationToken)
        {
            var search = "filetype:video " + (query ?? string.Empty).Trim();
            return FetchAsync(context, search, Math.Max(1, page), cancellationToken);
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

            var pageTitle = movieId.StartsWith("File:", StringComparison.OrdinalIgnoreCase) ? movieId : "File:" + movieId;
            var fallbackPageUrl = CommonsFilePrefix + Uri.EscapeDataString(pageTitle.Replace(' ', '_'));
            var addedDirect = false;

            try
            {
                var url = $"{ApiEndpoint}?action=query&titles={Uri.EscapeDataString(pageTitle)}"
                    + "&prop=imageinfo&iiprop=url%7Cmime&format=json&origin=*";
                using var doc = await AdapterHelpers.GetJsonAsync(
                    context.HttpClient,
                    url,
                    context.UserAgent,
                    _logger,
                    cancellationToken).ConfigureAwait(false);

                if (doc != null
                    && doc.RootElement.TryGetProperty("query", out var query)
                    && query.TryGetProperty("pages", out var pages)
                    && pages.ValueKind == JsonValueKind.Object)
                {
                    foreach (var page in pages.EnumerateObject())
                    {
                        var imageInfo = GetFirstImageInfo(page.Value);
                        if (imageInfo == null)
                        {
                            continue;
                        }

                        var info = imageInfo.Value;
                        var fileUrl = AdapterHelpers.GetString(info, "url");
                        var descriptionUrl = AdapterHelpers.GetString(info, "descriptionurl");
                        var mime = AdapterHelpers.GetString(info, "mime");

                        if (!string.IsNullOrWhiteSpace(descriptionUrl))
                        {
                            links.Add(new StreamLink
                            {
                                Url = descriptionUrl,
                                Quality = "File page",
                                Format = "html",
                                Language = "en",
                                Provider = "Wikimedia Commons",
                                IsDirectPlay = false
                            });
                        }

                        if (!string.IsNullOrWhiteSpace(fileUrl))
                        {
                            var format = string.IsNullOrWhiteSpace(mime)
                                ? System.IO.Path.GetExtension(fileUrl).TrimStart('.').ToLowerInvariant()
                                : mime.Split('/').Last();
                            links.Add(new StreamLink
                            {
                                Url = fileUrl,
                                Quality = "Original",
                                Format = string.IsNullOrWhiteSpace(format) ? "video" : format,
                                Language = "en",
                                Provider = "Wikimedia Commons",
                                IsDirectPlay = true
                            });
                            addedDirect = true;
                        }

                        break;
                    }
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to load Wikimedia Commons file info for {Title}.", pageTitle);
            }

            if (!addedDirect && links.Count == 0)
            {
                links.Add(new StreamLink
                {
                    Url = fallbackPageUrl,
                    Quality = "File page",
                    Format = "html",
                    Language = "en",
                    Provider = "Wikimedia Commons",
                    IsDirectPlay = false
                });
            }

            return links;
        }

        private async Task<List<MovieItem>> FetchAsync(
            ContentAdapterContext context,
            string search,
            int page,
            CancellationToken cancellationToken)
        {
            var movies = new List<MovieItem>();
            var limit = Math.Clamp(context.MaxResults, 1, 50);
            var offset = (int)Math.Min((long)Math.Max(0, page - 1) * limit, 10000);
            var url = $"{ApiEndpoint}?action=query&generator=search&gsrsearch={Uri.EscapeDataString(search)}"
                + $"&gsrnamespace=6&gsrlimit={limit}&gsroffset={offset}"
                + "&prop=imageinfo&iiprop=url%7Cmime&iiurlwidth=300&format=json&origin=*";

            using var doc = await AdapterHelpers.GetJsonAsync(
                context.HttpClient,
                url,
                context.UserAgent,
                _logger,
                cancellationToken).ConfigureAwait(false);

            if (doc == null
                || !doc.RootElement.TryGetProperty("query", out var query)
                || !query.TryGetProperty("pages", out var pages)
                || pages.ValueKind != JsonValueKind.Object)
            {
                return movies;
            }

            foreach (var pageEntry in pages.EnumerateObject())
            {
                var pageElement = pageEntry.Value;
                var pageTitle = AdapterHelpers.GetString(pageElement, "title");
                if (string.IsNullOrWhiteSpace(pageTitle))
                {
                    continue;
                }

                var imageInfo = GetFirstImageInfo(pageElement);
                if (imageInfo == null)
                {
                    continue;
                }

                var info = imageInfo.Value;
                var thumbUrl = AdapterHelpers.GetString(info, "thumburl");
                var descriptionUrl = AdapterHelpers.GetString(info, "descriptionurl");

                var displayTitle = pageTitle.StartsWith("File:", StringComparison.OrdinalIgnoreCase)
                    ? pageTitle.Substring(5)
                    : pageTitle;
                displayTitle = RemoveVideoExtension(displayTitle.Replace('_', ' '));
                displayTitle = AdapterHelpers.CleanText(displayTitle);
                if (string.IsNullOrWhiteSpace(displayTitle))
                {
                    continue;
                }

                movies.Add(new MovieItem
                {
                    Id = pageTitle,
                    Title = displayTitle,
                    PosterUrl = thumbUrl,
                    StreamUrl = string.IsNullOrWhiteSpace(descriptionUrl)
                        ? CommonsFilePrefix + Uri.EscapeDataString(pageTitle.Replace(' ', '_'))
                        : descriptionUrl,
                    SourceId = SourceId,
                    SourceName = "Wikimedia Commons",
                    Quality = "Original",
                    Category = "classics",
                    Genres = new List<string> { "Public Domain" }
                });
            }

            return movies;
        }

        private static JsonElement? GetFirstImageInfo(JsonElement pageElement)
        {
            if (pageElement.ValueKind != JsonValueKind.Object
                || !pageElement.TryGetProperty("imageinfo", out var imageInfo)
                || imageInfo.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            foreach (var info in imageInfo.EnumerateArray())
            {
                return info;
            }

            return null;
        }

        private static string RemoveVideoExtension(string title)
        {
            foreach (var extension in new[] { ".ogv", ".webm", ".mp4", ".ogm", ".mpg", ".mpeg", ".mkv", ".mov", ".avi" })
            {
                if (title.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
                {
                    return title.Substring(0, title.Length - extension.Length);
                }
            }

            return title;
        }
    }
}
