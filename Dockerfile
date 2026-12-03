# syntax=docker/dockerfile:1.29.0@sha256:572cebbc2b15e6f84c077742952674889cb63cd5e9b80abdffcbe587b6f19183

# Every host's image, from the repository root: docker build --build-arg PROJECT=src/Presentation/<host folder> -t <image> .
#if (!api)
# A persistence context's migrations, which no host of this project applies: add --target migrate and the context's project folder as PROJECT.
#endif
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.404-noble@sha256:8c6edfb26c85153f236d26efebd9ad349aec403583f343f201ee67838b23658d AS restore

ARG PROJECT
ARG TARGETARCH

ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1

WORKDIR /src

# Restore inputs first, so this layer stays cached until a project file or a version pin changes.
COPY --parents global.json **/Directory.Build.props **/Directory.Build.targets **/Directory.Packages.props **/*.csproj ./

RUN dotnet restore "${PROJECT:?pass --build-arg PROJECT=<the project folder>}" --arch "$TARGETARCH"
#if (sqlite)
RUN mkdir -p /writable/App_Data
#endif

#if (!api)
FROM restore AS bundle

ARG PROJECT
ARG TARGETARCH
ARG BUILD_CONFIGURATION=Release

COPY .config/dotnet-tools.json .config/

# dotnet-ef alone, at the version the tool manifest pins: the manifest's other tools serve a developer, and one may come from a feed this build cannot reach.
RUN version=$(dotnet tool list dotnet-ef --local | awk '$1 == "dotnet-ef" { print $2 }') \
    && dotnet tool install dotnet-ef --version "${version:?the tool manifest pins no dotnet-ef}" --tool-path /tools

COPY . .

# Framework-dependent, for the runtime the migrate stage shares with the hosts; dotnet ef takes a runtime identifier, where amd64 is x64.
RUN case "$TARGETARCH" in amd64) arch=x64 ;; *) arch="$TARGETARCH" ;; esac \
    && /tools/dotnet-ef migrations bundle --project "$PROJECT" --startup-project "$PROJECT" --configuration "$BUILD_CONFIGURATION" \
        --target-runtime "linux-$arch" --output /bundle/efbundle

#endif
FROM restore AS build

ARG PROJECT
ARG TARGETARCH
ARG BUILD_CONFIGURATION=Release

COPY . .

# The executable under one name, which the final stage starts without a shell.
RUN dotnet publish "$PROJECT" --arch "$TARGETARCH" --configuration "$BUILD_CONFIGURATION" --no-restore --output /app \
    && mv "/app/$(dotnet msbuild "$PROJECT" -getProperty:AssemblyName)" /app/host
#if (!localAuth)
RUN mkdir -p /writable/data-protection-keys
#endif

#if (localAuth && sqlServer)
# ASP.NET Core's runtime for every host, one without HTTP too, since SignInManager exists only there; -extra carries the ICU SqlClient needs.
#elseif (localAuth)
# ASP.NET Core's runtime for every host, one without HTTP too: SignInManager, its token providers and the passkey handler exist only there.
#elseif (sqlServer)
# The -extra variant carries ICU, which SqlClient needs.
#endif
#if (sqlServer)
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-noble-chiseled-extra@sha256:34effe1dcde0312696c4d45bcb8782f8b3f8dbc7b05510e4c80b3d7ba23252b6 AS runtime
#else
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-noble-chiseled@sha256:9ff147edbb811d8943cef69d05ede5b54f1420e90e3485e2a09150b7ebc0a832 AS runtime
#endif

WORKDIR /app
#if (sqlite)

# The SQLite file's folder, which the db-data volume mounts, owned by the user the host runs as.
COPY --from=restore --chown=$APP_UID /writable/App_Data App_Data
#endif

#if (!api)

# Runs once, before the hosts: the bundle reads ConnectionStrings__Default, as the hosts do.
FROM runtime AS migrate

COPY --from=bundle /bundle/efbundle efbundle

USER $APP_UID

ENTRYPOINT ["./efbundle"]
#endif

FROM runtime

ARG PROJECT
ARG TARGETARCH
ARG TARGETPLATFORM

LABEL org.opencontainers.image.title="${PROJECT##*/}" \
      io.apptemplate.target-platform="${TARGETPLATFORM}" \
      io.apptemplate.target-arch="${TARGETARCH}"

# HTTP only, TLS terminating upstream; ASPNETCORE_URLS stays unset, as it would override a port set from outside.
ENV ASPNETCORE_HTTP_PORTS=8080
EXPOSE 8080

COPY --from=build /app /app
#if (!localAuth)

# The data-protection key ring's folder, which a host keeping its keys on disk mounts a volume on.
COPY --from=build --chown=$APP_UID /writable/data-protection-keys /data-protection-keys
#endif

USER $APP_UID

ENTRYPOINT ["./host"]
