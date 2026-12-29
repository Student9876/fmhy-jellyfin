using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using FmhyPlugin.Configuration;
using FmhyPlugin.Models;
using Microsoft.Extensions.Logging;

namespace FmhyPlugin.Services.Adapters
{
    /// <summary>
    /// CinePro OMSS adapter.
    /// OMSS exposes source resolution by TMDB id, not title search, so title search uses
    /// TMDB's search API when TmdbApiKey is configured (CinePro itself also requires a TMDB key).
    /// </summary>
    public class CineProAdapter : IMovieSourceAdapter
    {
        private const string TmdbApiBase = "https://api.themoviedb.org/3";
        private const string TmdbImageBase = "https://image.tmdb.org/t/p/w342";
        private const int MaxCineProResolutionsPerRequest = 5;
        private const int MaxConcurrentCineProRequests = 4;

        private readonly ILogger<CineProAdapter> _logger;

        public CineProAdapter(ILogger<CineProAdapter> logger)
        {
            _logger = logger;
        }

        public string SourceId => "cinepro";

        public async Task<List<MovieItem>> SearchAsync(
            string query,
            int page,
            ContentAdapterContext context,
            CancellationToken cancellationToken)
        {
            var config = context.Configuration;
            if (config == null || !config.CineProEnabled || string.IsNullOrWhiteSpace(query))
            {
                return new List<MovieItem>();
            }

            var baseUrl = GetBaseUrl(config);
            if (baseUrl == null)
            {
                _logger.LogDebug("CinePro is enabled but CineProBaseUrl is invalid: {BaseUrl}", config.CineProBaseUrl);
                return new List<MovieItem>();
            }

            page = Math.Max(1, page);
            var max = Math.Clamp(context.MaxResults, 1, 20);
            var candidates = await SearchTmdbAsync(query.Trim(), page, max, config, context, cancellationToken).ConfigureAwait(false);
            if (candidates.Count == 0)
            {
                return new List<MovieItem>();
            }

            return await ResolveCandidatesAsync(
                candidates.Take(Math.Min(max, MaxCineProResolutionsPerRequest)).ToList(),
                baseUrl,
                config,
                context,
                cancellationToken).ConfigureAwait(false);
        }

        public async Task<List<MovieItem>> GetFeaturedAsync(ContentAdapterContext context, CancellationToken cancellationToken)
        {
            var config = context.Configuration;
            if (config == null || !config.CineProEnabled)
            {
                return new List<MovieItem>();
            }

            var baseUrl = GetBaseUrl(config);
            if (baseUrl == null)
            {
                return new List<MovieItem>();
            }

            var max = Math.Min(Math.Clamp(context.MaxResults, 1, 10), MaxCineProResolutionsPerRequest);
            List<TmdbCandidate> candidates;

            if (!string.IsNullOrWhiteSpace(config.TmdbApiKey))
            {
                candidates = await FetchTmdbListAsync("trending/movie/week", max, config, context, cancellationToken).ConfigureAwait(false);
                if (candidates.Count == 0)
                {
                    candidates = await FetchTmdbListAsync("movie/popular", max, config, context, cancellationToken).ConfigureAwait(false);
                }
            }
            else
            {
                candidates = await GetCineProMediaCandidatesAsync(baseUrl, max, config, context, cancellationToken).ConfigureAwait(false);
            }

            if (candidates.Count == 0)
            {
                return new List<MovieItem>();
            }

            return await ResolveCandidatesAsync(
                candidates.Take(max).ToList(),
                baseUrl,
                config,
                context,
                cancellationToken).ConfigureAwait(false);
        }

        public async Task<List<StreamLink>> GetStreamLinksAsync(
            string movieId,
            ContentAdapterContext context,
            CancellationToken cancellationToken)
        {
            var config = context.Configuration;
            if (config == null || !config.CineProEnabled || string.IsNullOrWhiteSpace(movieId))
            {
                return new List<StreamLink>();
            }

            var baseUrl = GetBaseUrl(config);
            if (baseUrl == null)
            {
                return new List<StreamLink>();
            }

            var sources = await GetCineProSourcesAsync(baseUrl, movieId.Trim(), config, context, cancellationToken).ConfigureAwait(false);
            var links = new List<StreamLink>();
            var seenUrls = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var source in sources)
            {
                if (string.IsNullOrWhiteSpace(source.Url))
                {
                    continue;
                }

                var absoluteUrl = ToAbsoluteUrl(baseUrl, source.Url);
                if (string.IsNullOrWhiteSpace(absoluteUrl) || !seenUrls.Add(absoluteUrl))
                {
                    continue;
                }

                var providerName = string.IsNullOrWhiteSpace(source.ProviderName)
                    ? (string.IsNullOrWhiteSpace(source.ProviderId) ? "Unknown" : source.ProviderId)
                    : source.ProviderName;
                var format = string.IsNullOrWhiteSpace(source.Type) ? "video" : source.Type;
                var isDirectPlay = string.Equals(format, "mp4", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(format, "http", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(format, "webm", StringComparison.OrdinalIgnoreCase);

                links.Add(new StreamLink
                {
                    Url = absoluteUrl,
                    Quality = string.IsNullOrWhiteSpace(source.Quality) ? "Unknown" : source.Quality,
                    Format = format,
                    Language = string.IsNullOrWhiteSpace(source.Language) ? "en" : source.Language,
                    Provider = $"CinePro: {providerName}",
                    IsDirectPlay = isDirectPlay
                });
            }

            return links;
        }

        private async Task<List<MovieItem>> ResolveCandidatesAsync(
            List<TmdbCandidate> candidates,
            string baseUrl,
            FmhyPluginConfiguration config,
            ContentAdapterContext context,
            CancellationToken cancellationToken)
        {
            using var semaphore = new SemaphoreSlim(MaxConcurrentCineProRequests);
            var tasks = candidates.Select(async candidate =>
            {
                await semaphore.WaitAsync(cancellationToken).ConfigureAwait(false);
                try
                {
                    var sources = await GetCineProSourcesAsync(baseUrl, candidate.TmdbId, config, context, cancellationToken).ConfigureAwait(false);
                    if (sources.Count == 0)
                    {
                        return null;
                    }

                    var providerNames = sources
                        .Select(s => string.IsNullOrWhiteSpace(s.ProviderName) ? s.ProviderId : s.ProviderName)
                        .Where(n => !string.IsNullOrWhiteSpace(n))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .Take(3)
                        .ToList();
                    var providerLabel = providerNames.Count > 0 ? string.Join(", ", providerNames) : "Provider";
                    var qualities = sources
                        .Select(s => s.Quality)
                        .Where(q => !string.IsNullOrWhiteSpace(q))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    return new MovieItem
                    {
                        Id = candidate.TmdbId,
                        Title = candidate.Title,
                        Overview = candidate.Overview,
                        Year = candidate.Year,
                        PosterUrl = candidate.PosterUrl,
                        StreamUrl = baseUrl,
                        SourceId = SourceId,
                        SourceName = $"CinePro: {providerLabel}",
                        Quality = qualities.Count > 0 ? string.Join("/", qualities.Take(2)) : "Unknown",
                        Category = "aggregator",
                        Genres = new List<string>()
                    };
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (Exception ex)
                {
                    _logger.LogDebug(ex, "Failed to resolve CinePro sources for TMDB {TmdbId}.", candidate.TmdbId);
                    return null;
                }
                finally
                {
                    semaphore.Release();
                }
            }).ToList();

            var results = await Task.WhenAll(tasks).ConfigureAwait(false);
            return results.Where(r => r != null).Select(r => r!).ToList();
        }

        private async Task<List<TmdbCandidate>> SearchTmdbAsync(
            string query,
            int page,
            int maxResults,
            FmhyPluginConfiguration config,
            ContentAdapterContext context,
            CancellationToken cancellationToken)
        {
            var tmdbKey = config.TmdbApiKey?.Trim();
            if (string.IsNullOrWhiteSpace(tmdbKey))
            {
                // OMSS has no title-search endpoint. Allow a bare numeric TMDB id as a direct lookup.
                if (query.All(char.IsDigit))
                {
                    return new List<TmdbCandidate>
                    {
                        new TmdbCandidate(query, $"TMDB #{query}", string.Empty, string.Empty, string.Empty)
                    };
                }

                _logger.LogDebug("CinePro title search requires TmdbApiKey (or a numeric TMDB id query).");
                return new List<TmdbCandidate>();
            }

            // Support "title year" queries by passing TMDB's optional year filter.
            var tmdbQuery = query;
            string? year = null;
            var queryParts = query.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (queryParts.Length > 1
                && queryParts[^1].Length == 4
                && int.TryParse(queryParts[^1], out var parsedYear)
                && parsedYear >= 1888
                && parsedYear <= 2100)
            {
                year = queryParts[^1];
                tmdbQuery = string.Join(" ", queryParts.Take(queryParts.Length - 1));
            }

            var url = BuildTmdbUrl(
                $"/search/movie?query={Uri.EscapeDataString(tmdbQuery)}&page={page}&include_adult=false&language=en-US"
                + (year != null ? $"&year={year}" : string.Empty),
                tmdbKey);
            using var doc = await GetJsonAsync(
                context.HttpClient,
                url,
                context.UserAgent,
                IsBearerToken(tmdbKey) ? tmdbKey : null,
                cancellationToken).ConfigureAwait(false);

            if (doc == null
                || !doc.RootElement.TryGetProperty("results", out var results)
                || results.ValueKind != JsonValueKind.Array)
            {
                return new List<TmdbCandidate>();
            }

            return ParseTmdbCandidates(results, maxResults);
        }

        private async Task<List<TmdbCandidate>> FetchTmdbListAsync(
            string tmdbPath,
            int maxResults,
            FmhyPluginConfiguration config,
            ContentAdapterContext context,
            CancellationToken cancellationToken)
        {
            var tmdbKey = config.TmdbApiKey?.Trim();
            if (string.IsNullOrWhiteSpace(tmdbKey))
            {
                return new List<TmdbCandidate>();
            }

            var url = BuildTmdbUrl($"/{tmdbPath}?page=1&language=en-US", tmdbKey);
            using var doc = await GetJsonAsync(
                context.HttpClient,
                url,
                context.UserAgent,
                IsBearerToken(tmdbKey) ? tmdbKey : null,
                cancellationToken).ConfigureAwait(false);

            if (doc == null
                || !doc.RootElement.TryGetProperty("results", out var results)
                || results.ValueKind != JsonValueKind.Array)
            {
                return new List<TmdbCandidate>();
            }

            return ParseTmdbCandidates(results, maxResults);
        }

        private async Task<List<TmdbCandidate>> GetCineProMediaCandidatesAsync(
            string baseUrl,
            int maxResults,
            FmhyPluginConfiguration config,
            ContentAdapterContext context,
            CancellationToken cancellationToken)
        {
            var candidates = new List<TmdbCandidate>();
            using var doc = await GetJsonAsync(
                context.HttpClient,
                baseUrl + "/v1",
                context.UserAgent,
                string.IsNullOrWhiteSpace(config.CineProApiKey) ? null : config.CineProApiKey.Trim(),
                cancellationToken).ConfigureAwait(false);

            if (doc == null
                || !doc.RootElement.TryGetProperty("media", out var media)
                || !media.TryGetProperty("movies", out var movies)
                || movies.ValueKind != JsonValueKind.Array)
            {
                return candidates;
            }

            foreach (var idElement in movies.EnumerateArray().Take(maxResults))
            {
                var id = idElement.ValueKind == JsonValueKind.String
                    ? idElement.GetString() ?? string.Empty
                    : idElement.ValueKind == JsonValueKind.Number ? idElement.GetRawText() : string.Empty;
                if (string.IsNullOrWhiteSpace(id) || !id.All(char.IsDigit))
                {
                    continue;
                }

                candidates.Add(new TmdbCandidate(id, $"TMDB #{id}", string.Empty, string.Empty, string.Empty));
            }

            return candidates;
        }

        private static List<TmdbCandidate> ParseTmdbCandidates(JsonElement results, int maxResults)
        {
            var candidates = new List<TmdbCandidate>();
            foreach (var item in results.EnumerateArray())
            {
                var id = AdapterHelpers.GetString(item, "id").Trim();
                var title = AdapterHelpers.CleanText(AdapterHelpers.GetString(item, "title"));
                if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(title))
                {
                    continue;
                }

                var overview = AdapterHelpers.CleanText(AdapterHelpers.GetString(item, "overview"));
                var releaseDate = AdapterHelpers.GetString(item, "release_date");
                var year = releaseDate.Length >= 4 ? releaseDate.Substring(0, 4) : string.Empty;
                var posterPath = AdapterHelpers.GetString(item, "poster_path").Trim();
                var posterUrl = posterPath.StartsWith("/", StringComparison.Ordinal)
                    ? TmdbImageBase + posterPath
                    : string.Empty;

                candidates.Add(new TmdbCandidate(id, title, AdapterHelpers.Truncate(overview, 500), year, posterUrl));
                if (candidates.Count >= maxResults)
                {
                    break;
                }
            }

            return candidates;
        }

        private async Task<List<CineProSource>> GetCineProSourcesAsync(
            string baseUrl,
            string tmdbId,
            FmhyPluginConfiguration config,
            ContentAdapterContext context,
            CancellationToken cancellationToken)
        {
            var sources = new List<CineProSource>();
            if (string.IsNullOrWhiteSpace(tmdbId) || !tmdbId.All(char.IsDigit))
            {
                return sources;
            }

            var url = $"{baseUrl}/v1/movies/{Uri.EscapeDataString(tmdbId)}?platform=web";
            using var doc = await GetJsonAsync(
                context.HttpClient,
                url,
                context.UserAgent,
                string.IsNullOrWhiteSpace(config.CineProApiKey) ? null : config.CineProApiKey.Trim(),
                cancellationToken).ConfigureAwait(false);

            if (doc == null
                || !doc.RootElement.TryGetProperty("sources", out var sourcesElement)
                || sourcesElement.ValueKind != JsonValueKind.Array)
            {
                return sources;
            }

            foreach (var source in sourcesElement.EnumerateArray())
            {
                var urlValue = AdapterHelpers.GetString(source, "url");
                var type = AdapterHelpers.GetString(source, "type");
                var quality = AdapterHelpers.GetString(source, "quality");
                var providerId = string.Empty;
                var providerName = string.Empty;
                if (source.TryGetProperty("provider", out var provider) && provider.ValueKind == JsonValueKind.Object)
                {
                    providerId = AdapterHelpers.GetString(provider, "id");
                    providerName = AdapterHelpers.GetString(provider, "name");
                }

                var language = string.Empty;
                if (source.TryGetProperty("audioTracks", out var audioTracks) && audioTracks.ValueKind == JsonValueKind.Array)
                {
                    foreach (var track in audioTracks.EnumerateArray())
                    {
                        language = AdapterHelpers.GetString(track, "language");
                        if (!string.IsNullOrWhiteSpace(language))
                        {
                            break;
                        }
                    }
                }

                sources.Add(new CineProSource(urlValue, type, quality, providerId, providerName, language));
            }

            return sources;
        }

        private async Task<JsonDocument?> GetJsonAsync(
            HttpClient httpClient,
            string url,
            string userAgent,
            string? bearerToken,
            CancellationToken cancellationToken)
        {
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Get, url);
                request.Headers.TryAddWithoutValidation("User-Agent", userAgent);
                request.Headers.TryAddWithoutValidation("Accept", "application/json");
                if (!string.IsNullOrWhiteSpace(bearerToken))
                {
                    request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearerToken);
                }

                using var response = await httpClient
                    .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken)
                    .ConfigureAwait(false);
                if (!response.IsSuccessStatusCode)
                {
                    _logger.LogDebug("Request to {Url} returned HTTP {StatusCode}.", SanitizeUrl(url), (int)response.StatusCode);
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
                _logger.LogDebug(ex, "Request to {Url} failed.", SanitizeUrl(url));
                return null;
            }
        }

        private static string BuildTmdbUrl(string pathAndQuery, string key)
        {
            if (IsBearerToken(key))
            {
                return TmdbApiBase + pathAndQuery;
            }

            var separator = pathAndQuery.Contains('?') ? "&" : "?";
            return $"{TmdbApiBase}{pathAndQuery}{separator}api_key={Uri.EscapeDataString(key)}";
        }

        private static bool IsBearerToken(string key)
        {
            return key.StartsWith("eyJ", StringComparison.Ordinal) || key.Contains('.');
        }

        private static string? GetBaseUrl(FmhyPluginConfiguration config)
        {
            var raw = string.IsNullOrWhiteSpace(config.CineProBaseUrl)
                ? "http://127.0.0.1:3000"
                : config.CineProBaseUrl.Trim();
            if (!raw.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                && !raw.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                raw = "http://" + raw;
            }

            if (!Uri.TryCreate(raw, UriKind.Absolute, out var uri)
                || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
            {
                return null;
            }

            return raw.TrimEnd('/');
        }

        private static string ToAbsoluteUrl(string baseUrl, string url)
        {
            if (url.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
                || url.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                return url;
            }

            return url.StartsWith("/", StringComparison.Ordinal)
                ? baseUrl + url
                : baseUrl + "/" + url;
        }

        private static string SanitizeUrl(string url)
        {
            var index = url.IndexOf("api_key=", StringComparison.OrdinalIgnoreCase);
            if (index < 0)
            {
                return url;
            }

            var end = url.IndexOf('&', index);
            return end < 0 ? url.Substring(0, index) + "api_key=***" : url.Substring(0, index) + "api_key=***" + url.Substring(end);
        }

        private sealed record TmdbCandidate(string TmdbId, string Title, string Overview, string Year, string PosterUrl);

        private sealed record CineProSource(
            string Url,
            string Type,
            string Quality,
            string ProviderId,
            string ProviderName,
            string Language);
    }
}
