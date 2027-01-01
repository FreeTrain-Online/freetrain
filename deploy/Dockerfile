# syntax=docker/dockerfile:1
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.405@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 AS backend
WORKDIR /source
COPY global.json ./
COPY eng/ eng/
COPY src/ src/
COPY content/core/ content/core/
COPY content/demo/ content/demo/
COPY web/src/locales/ web/src/locales/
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
COPY doc/notices/ doc/notices/
COPY src/FreeTrain.Online.Content/reference-spatial.json src/FreeTrain.Online.Content/
COPY --from=backend /release/plugin-cache/ .cache/prepared-content/
RUN deno task --cwd web check:generated \
 && deno task --cwd web check:locales \
 && deno task --cwd web check:browser-tests \
 && deno run -A npm:svelte-check@4.7.7 --tsconfig web/tsconfig.json \
 && deno run -A --config web/deno.json npm:vite@8.3.8 build web \
 && deno task --cwd web manual:build

# An optional plugin set, compiled (scripts/build-pack-image.sh). Not part of the game image: these stages
# run only for `--target pack`, which needs the set as the build context "pack-source".
FROM backend AS pack-compiler
RUN --mount=type=bind,from=pack-source,target=/pack-source \
    dotnet /cli/freetrain-plugins.dll prepare /pack-source --output /prepared --core-dir content/core --readonly-cache /release/plugin-cache \
 && rm -rf /prepared/fto-bundled \
 && mv /prepared/*/*/ /pack && test -f /pack/prepared-pack.json

FROM scratch AS pack
COPY --from=pack-compiler /pack/ /

# Zero Python at build or runtime; plugin cache is pre-warmed read-only under /app/plugin-cache.
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16@sha256:482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb AS release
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
