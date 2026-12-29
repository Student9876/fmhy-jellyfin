# Build stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

COPY . .

# Publish the plugin assembly and its managed dependencies.
RUN dotnet publish FmhyPlugin/FmhyPlugin.csproj -c Release -o /app/publish

# Add the Jellyfin manifest and keep server-provided assemblies/symbols out of the plugin folder.
RUN cp FmhyPlugin/meta.json /app/publish/meta.json \
    && find /app/publish -maxdepth 1 -type f \( -name 'Jellyfin.*.dll' -o -name '*.pdb' \) -delete

# Runtime stage: carries the ready-to-copy plugin folder.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /plugins/FmhyPlugin
COPY --from=build /app/publish/ /plugins/FmhyPlugin/

VOLUME ["/plugins"]
CMD ["echo", "Plugin built at /plugins/FmhyPlugin"]
