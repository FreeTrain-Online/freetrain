# syntax=docker/dockerfile:1
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.402@sha256:0d99ebf1ccad15037b5c98c9fe8979d6b8dbac23812feae2277a0b277b5c5ffa AS backend
WORKDIR /source
COPY global.json ./
COPY eng/ eng/
COPY src/ src/
COPY content/core/ content/core/
COPY plugins/ plugins/
COPY doc/notices/StbImageSharp/ doc/notices/StbImageSharp/
RUN dotnet restore src/FreeTrain.Online.Server/FreeTrain.Online.Server.csproj --locked-mode \
 && dotnet publish src/FreeTrain.Online.Server/FreeTrain.Online.Server.csproj -c Release --no-restore -p:UseAppHost=false -o /release \
 && dotnet publish src/FreeTrain.Online.Plugins.Cli/FreeTrain.Online.Plugins.Cli.csproj -c Release -p:UseAppHost=false -o /cli \
 && dotnet /cli/freetrain-plugins.dll prepare plugins --output /release/plugin-cache --core-dir content/core

FROM --platform=$BUILDPLATFORM denoland/deno:2.9.8@sha256:a0d88a7fcbd44f062cba2748e19df67d30290ad12aa203c7c1e0b12462c483f0 AS frontend
WORKDIR /source
COPY web/deno.json web/deno.lock web/
RUN deno install --config web/deno.json --frozen
COPY web/ web/
COPY protocol/ protocol/
COPY COPYING.txt ./
# web/public/bgm/*.opus are symlinks into the stock music plugin.
COPY plugins/org.kohsuke.freetrain.music/*.opus plugins/org.kohsuke.freetrain.music/
COPY content/localization/ content/localization/
COPY doc/notices/ doc/notices/
COPY src/FreeTrain.Online.Content/reference-spatial.json src/FreeTrain.Online.Content/
COPY --from=backend /release/plugin-cache/ .cache/prepared-content/
RUN deno task --cwd web check:generated \
 && deno task --cwd web check:locales \
 && deno task --cwd web check:browser-tests \
 && deno run -A npm:svelte-check@4.7.7 --tsconfig web/tsconfig.json \
 && deno run -A --config web/deno.json npm:vite@8.3.4 build web \
 && deno task --cwd web manual:build

# Zero Python at build or runtime; plugin cache is pre-warmed read-only under /app/plugin-cache.
FROM mcr.microsoft.com/dotnet/aspnet:10.0.13@sha256:d5633778c754e89a386882eddf8dbee6942447a8a4b8267c19cf1e1158d0b0ac AS release
WORKDIR /app
COPY --from=backend /release/ ./
COPY --from=frontend /source/web/dist/ wwwroot/
RUN mkdir -p /data/saves && chown -R app:app /data
ENV ASPNETCORE_URLS=http://0.0.0.0:8080 \
    FreeTrainOnline__Saves__Directory=/data/saves \
    DOTNET_EnableDiagnostics=0
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "FreeTrain.Online.Server.dll"]
