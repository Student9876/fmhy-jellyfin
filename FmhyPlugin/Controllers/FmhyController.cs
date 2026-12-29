using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Mvc;
using FmhyPlugin.Configuration;
using FmhyPlugin.Models;
using FmhyPlugin.Services;

namespace FmhyPlugin.Controllers
{
    /// <summary>
    /// API controller for FMHY Free Movies plugin.
    /// Endpoints are intentionally anonymous in this pass; see README security TODO.
    /// </summary>
    [ApiController]
    [Route("FmhyPlugin")]
    public class FmhyController : ControllerBase
    {
        private readonly FmhySourceService _sourceService;

        public FmhyController(FmhySourceService sourceService)
        {
            _sourceService = sourceService;
        }

        /// <summary>
        /// Gets all available streaming sources.
        /// </summary>
        [HttpGet("Sources")]
        public ActionResult<List<StreamingSource>> GetSources()
        {
            return Ok(_sourceService.GetAllSources());
        }

        /// <summary>
        /// Gets enabled streaming sources.
        /// </summary>
        [HttpGet("Sources/Enabled")]
        public ActionResult<List<StreamingSource>> GetEnabledSources()
        {
            return Ok(_sourceService.GetEnabledSources());
        }

        /// <summary>
        /// Gets the curated list of default-enabled source ids.
        /// </summary>
        [HttpGet("Sources/Recommended")]
        public ActionResult<IReadOnlyList<string>> GetRecommendedSources()
        {
            return Ok(FmhySourceService.RecommendedSourceIds);
        }

        /// <summary>
        /// Gets directory-only source links (optionally filtered by category).
        /// These open the external site instead of returning movie cards.
        /// </summary>
        [HttpGet("SourceLinks")]
        public ActionResult<List<SourceLinkInfo>> GetSourceLinks(string? category = null)
        {
            return Ok(_sourceService.GetDirectoryLinks(category));
        }

        /// <summary>
        /// Gets the external link details for a single source.
        /// </summary>
        [HttpGet("SourceLinks/{sourceId}")]
        public ActionResult<SourceLinkInfo> GetSourceLink(string sourceId)
        {
            var link = _sourceService.GetSourceLink(sourceId);
            return link == null ? NotFound() : Ok(link);
        }

        /// <summary>
        /// Searches for movies across all enabled sources.
        /// </summary>
        [HttpGet("Search")]
        public async Task<ActionResult<SearchResult>> SearchMovies(
            string query,
            int page = 1,
            int pageSize = 20,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(query))
            {
                return BadRequest("Query parameter is required");
            }

            var result = await _sourceService.SearchMoviesAsync(query, page, pageSize, cancellationToken);
            return Ok(result);
        }

        /// <summary>
        /// Gets featured/trending movies.
        /// </summary>
        [HttpGet("Featured")]
        public async Task<ActionResult<List<MovieItem>>> GetFeaturedMovies(CancellationToken cancellationToken = default)
        {
            var movies = await _sourceService.GetFeaturedMoviesAsync(cancellationToken);
            return Ok(movies);
        }

        /// <summary>
        /// Gets movies by category.
        /// </summary>
        [HttpGet("Category/{category}")]
        public async Task<ActionResult<List<MovieItem>>> GetMoviesByCategory(string category, CancellationToken cancellationToken = default)
        {
            var movies = await _sourceService.GetMoviesByCategoryAsync(category, cancellationToken);
            return Ok(movies);
        }

        /// <summary>
        /// Gets all available categories.
        /// </summary>
        [HttpGet("Categories")]
        public ActionResult<List<CategoryItem>> GetCategories()
        {
            return Ok(_sourceService.GetCategories());
        }

        /// <summary>
        /// Gets stream links for a specific movie.
        /// </summary>
        [HttpGet("StreamLinks/{sourceId}/{movieId}")]
        public async Task<ActionResult<List<StreamLink>>> GetStreamLinks(string sourceId, string movieId)
        {
            var links = await _sourceService.GetStreamLinksAsync(sourceId, movieId);
            return Ok(links);
        }

        /// <summary>
        /// Gets plugin configuration.
        /// </summary>
        [HttpGet("Configuration")]
        public ActionResult<FmhyPluginConfiguration> GetConfiguration()
        {
            return Ok(FmhyPlugin.Instance?.Configuration);
        }

        /// <summary>
        /// Updates plugin configuration.
        /// </summary>
        [HttpPost("Configuration")]
        public ActionResult UpdateConfiguration([FromBody] FmhyPluginConfiguration config)
        {
            if (config == null)
            {
                return BadRequest();
            }

            FmhyPlugin.Instance.UpdateConfiguration(config);
            return Ok(config);
        }
    }
}
