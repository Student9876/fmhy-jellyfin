using FmhyPlugin.Services;
using FmhyPlugin.Services.Adapters;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace FmhyPlugin
{
    public class PluginServiceRegistrator : IPluginServiceRegistrator
    {
        public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
        {
            serviceCollection.AddSingleton<IMovieSourceAdapter, ArchiveOrgAdapter>();
            serviceCollection.AddSingleton<IMovieSourceAdapter, WikimediaCommonsAdapter>();
            serviceCollection.AddSingleton<IMovieSourceAdapter, NasaAdapter>();
            serviceCollection.AddSingleton<IMovieSourceAdapter, CineProAdapter>();
            serviceCollection.AddSingleton<FmhySourceService>();
        }
    }
}
