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
    /// Internet Archive adapter backed by the advancedsearch and metadata JSON APIs.
    /// </summary>
    public class ArchiveOrgAdapter : IMovieSourceAdapter
    {
        private const string SearchEndpoint = "https://archive.org/advancedsearch.php";
        private const string MetadataEndpoint = "https://archive.org/metadata/";
        private const string DetailsEndpoint = "https://archive.org/details/";
        private const string ThumbnailEndpoint = "https://archive.org/services/img/";
        private const string DownloadEndpoint = "https://archive.org/download/";
        private const string CollectionQuery = "collection:moviesandfilms AND mediatype:movies";

        private readonly ILogger<ArchiveOrgAdapter> _logger;

        public ArchiveOrgAdapter(ILogger<ArchiveOrgAdapter> logger)
        {
            _logger = logger;
        }

        public string SourceId => "archive";

        public Task<List<MovieItem>> GetFeaturedAsync(ContentAdapterContext context, CancellationToken cancellationToken)
        {
            return QueryAsync(context, CollectionQuery, 1, cancellationToken);
        }

        public Task<List<MovieItem>> SearchAsync(string query, int page, ContentAdapterContext context, CancellationToken cancellationToken)
        {
            var safeQuery = (query ?? string.Empty).Replace("\"", " ").Trim();
            var luceneQuery = $"{CollectionQuery} AND (title:(\"{safeQuery}\") OR description:(\"{safeQuery}\"))";
            return QueryAsync(context, luceneQuery, Math.Max(1, page), cancellationToken);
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

            var identifier = movieId.Trim();
            var encodedIdentifier = AdapterHelpers.EncodePath(identifier);

            links.Add(new StreamLink
            {
                Url = DetailsEndpoint + encodedIdentifier,
                Quality = "Details page",
                Format = "html",
                Language = "en",
                Provider = "Internet Archive",
                IsDirectPlay = false
            });

            try
            {
                using var doc = await AdapterHelpers.GetJsonAsync(
                    context.HttpClient,
                    MetadataEndpoint + encodedIdentifier,
                    context.UserAgent,
                    _logger,
                    cancellationToken).ConfigureAwait(false);

                if (doc == null
                    || !doc.RootElement.TryGetProperty("files", out var files)
                    || files.ValueKind != JsonValueKind.Array)
                {
                    return links;
                }

                var candidates = new List<(string Name, string Format)>();
                foreach (var file in files.EnumerateArray())
                {
                    var name = AdapterHelpers.GetString(file, "name");
                    var format = AdapterHelpers.GetString(file, "format");
                    if (string.IsNullOrWhiteSpace(name) || !IsVideoFile(name, format))
                    {
                        continue;
                    }

                    candidates.Add((name, format));
                }

                foreach (var candidate in candidates
                    .OrderBy(c => VideoPreference(c.Name, c.Format))
                    .ThenBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                    .Take(2))
                {
                    var extension = System.IO.Path.GetExtension(candidate.Name).TrimStart('.');
                    links.Add(new StreamLink
                    {
                        Url = DownloadEndpoint + encodedIdentifier + "/" + AdapterHelpers.EncodePath(candidate.Name),
                        Quality = string.IsNullOrWhiteSpace(candidate.Format) ? "Direct" : candidate.Format,
                        Format = string.IsNullOrWhiteSpace(extension) ? "video" : extension.ToLowerInvariant(),
                        Language = "en",
                        Provider = "Internet Archive",
                        IsDirectPlay = true
                    });
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "Failed to load Internet Archive metadata for {Identifier}.", identifier);
            }

            return links;
        }

        private async Task<List<MovieItem>> QueryAsync(
            ContentAdapterContext context,
            string luceneQuery,
            int page,
            CancellationToken cancellationToken)
        {
            var movies = new List<MovieItem>();
            var rows = Math.Clamp(context.MaxResults, 1, 50);
            var url = $"{SearchEndpoint}?q={Uri.EscapeDataString(luceneQuery)}"
                + "&fl[]=identifier&fl[]=title&fl[]=year&fl[]=description"
                + $"&rows={rows}&page={page}&output=json";

            using var doc = await AdapterHelpers.GetJsonAsync(
                context.HttpClient,
                url,
                context.UserAgent,
                _logger,
                cancellationToken).ConfigureAwait(false);

            if (doc == null
                || !doc.RootElement.TryGetProperty("response", out var response)
                || !response.TryGetProperty("docs", out var docs)
                || docs.ValueKind != JsonValueKind.Array)
            {
                return movies;
            }

            foreach (var item in docs.EnumerateArray())
            {
                var identifier = AdapterHelpers.GetFirstString(item, "identifier").Trim();
                var title = AdapterHelpers.CleanText(AdapterHelpers.GetFirstString(item, "title"));
                if (string.IsNullOrWhiteSpace(identifier) || string.IsNullOrWhiteSpace(title))
                {
                    continue;
                }

                var encodedIdentifier = AdapterHelpers.EncodePath(identifier);
                var year = AdapterHelpers.GetFirstString(item, "year").Trim();
                var description = AdapterHelpers.CleanText(AdapterHelpers.GetFirstString(item, "description"));

                movies.Add(new MovieItem
                {
                    Id = identifier,
                    Title = title,
                    Overview = AdapterHelpers.Truncate(description, 500),
                    Year = year,
                    PosterUrl = ThumbnailEndpoint + encodedIdentifier,
                    StreamUrl = DetailsEndpoint + encodedIdentifier,
                    SourceId = SourceId,
                    SourceName = "Internet Archive",
                    Quality = "Original",
                    Category = "classics",
                    Genres = new List<string> { "Public Domain" }
                });
            }

            return movies;
        }

        private static bool IsVideoFile(string name, string format)
        {
            var extension = System.IO.Path.GetExtension(name).ToLowerInvariant();
            if (extension is ".mp4" or ".m4v" or ".webm" or ".ogv" or ".ogm" or ".mpg" or ".mpeg" or ".mkv" or ".mov" or ".avi")
            {
                return true;
            }

            return format.Contains("MPEG4", StringComparison.OrdinalIgnoreCase)
                || format.Contains("h.264", StringComparison.OrdinalIgnoreCase)
                || format.Contains("WebM", StringComparison.OrdinalIgnoreCase)
                || format.Contains("Ogg Video", StringComparison.OrdinalIgnoreCase)
                || format.Contains("Matroska", StringComparison.OrdinalIgnoreCase);
        }

        private static int VideoPreference(string name, string format)
        {
            var extension = System.IO.Path.GetExtension(name).ToLowerInvariant();
            if (extension is ".mp4" or ".m4v")
            {
                return 0;
            }

            if (extension == ".webm")
            {
                return 1;
            }

            if (extension is ".ogv" or ".ogm")
            {
                return 2;
            }

            if (format.Contains("512Kb MPEG4", StringComparison.OrdinalIgnoreCase))
            {
                return 3;
            }

            return 4;
        }
    }
}
