using System.Collections.Generic;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using FmhyPlugin.Models;

namespace FmhyPlugin.Services.Adapters
{
    /// <summary>
    /// Shared HTTP context passed to content adapters.
    /// </summary>
    public sealed record ContentAdapterContext(HttpClient HttpClient, string UserAgent, int MaxResults);

    /// <summary>
    /// A real content adapter for a source that exposes a usable API.
    /// Everything else is directory-only and never scraped.
    /// </summary>
    public interface IContentSourceAdapter
    {
        string SourceId { get; }

        Task<List<MovieItem>> GetFeaturedAsync(ContentAdapterContext context, CancellationToken cancellationToken);

        Task<List<MovieItem>> SearchAsync(ContentAdapterContext context, string query, CancellationToken cancellationToken);

        Task<List<StreamLink>> GetStreamLinksAsync(ContentAdapterContext context, string movieId, CancellationToken cancellationToken);
    }
}
