# syntax=docker/dockerfile:1.29.0@sha256:572cebbc2b15e6f84c077742952674889cb63cd5e9b80abdffcbe587b6f19183

# Every host's image, from the repository root: docker build --build-arg PROJECT=src/Presentation/<host folder> -t <image> .
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.404-noble@sha256:8c6edfb26c85153f236d26efebd9ad349aec403583f343f201ee67838b23658d AS build

ARG PROJECT
ARG TARGETARCH
ARG BUILD_CONFIGURATION=Release

ENV DOTNET_CLI_TELEMETRY_OPTOUT=1 \
    DOTNET_NOLOGO=1 \
    DOTNET_SKIP_FIRST_TIME_EXPERIENCE=1

WORKDIR /src

# Restore inputs first, so this layer stays cached until a project file or a version pin changes.
COPY --parents global.json **/Directory.Build.props **/Directory.Build.targets **/Directory.Packages.props **/*.csproj ./

RUN dotnet restore "${PROJECT:?pass --build-arg PROJECT=<the host project folder>}" --os linux-musl --arch "$TARGETARCH"

COPY . .

# The executable under one name, so that one ENTRYPOINT starts every host.
RUN dotnet publish "$PROJECT" --os linux-musl --arch "$TARGETARCH" --configuration "$BUILD_CONFIGURATION" --no-restore --output /app \
    && mv "/app/$(dotnet msbuild "$PROJECT" -getProperty:AssemblyName)" /app/host

#if (localAuth)
# ASP.NET Core's runtime for every host, one without HTTP too: SignInManager, its token providers and the passkey handler exist only there.
#endif
FROM mcr.microsoft.com/dotnet/aspnet:10.0.15-alpine3.24@sha256:21c3f9798416cba4c0576a947c286231cb71ea2884896cb968253f5c9668f930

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
WORKDIR /app
#if (sqlServer)

# SqlClient needs ICU, which the alpine image leaves out and turns off.
RUN apk add --no-cache icu-libs
ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false
#endif
#if (sqlite)

# The SQLite file's folder, which the db-data volume mounts, owned by the user the host runs as.
RUN mkdir App_Data && chown "$APP_UID" App_Data
#endif
#if (!localAuth)

# The data-protection key ring's folder, which a host keeping its keys on disk mounts a volume on.
RUN mkdir /data-protection-keys && chown "$APP_UID" /data-protection-keys
#endif

# The alpine image defines this user without switching to it.
USER $APP_UID

ENTRYPOINT ["./host"]
