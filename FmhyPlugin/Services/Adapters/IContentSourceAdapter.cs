using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FmhyPlugin.Configuration;
using FmhyPlugin.Models;

namespace FmhyPlugin.Services.Adapters
{
    /// <summary>
    /// Shared HTTP/config context passed to content adapters.
    /// </summary>
    public sealed record ContentAdapterContext(
        HttpClient HttpClient,
        string UserAgent,
        int MaxResults,
        FmhyPluginConfiguration? Configuration);

    /// <summary>
    /// A real movie source adapter. Everything else is directory-only and never scraped.
    /// </summary>
    public interface IMovieSourceAdapter
    {
        string SourceId { get; }

        Task<List<MovieItem>> SearchAsync(
            string query,
            int page,
            ContentAdapterContext context,
            CancellationToken cancellationToken);

        Task<List<MovieItem>> GetFeaturedAsync(
            ContentAdapterContext context,
            CancellationToken cancellationToken);

        Task<List<StreamLink>> GetStreamLinksAsync(
            string movieId,
            ContentAdapterContext context,
            CancellationToken cancellationToken);
    }
}
