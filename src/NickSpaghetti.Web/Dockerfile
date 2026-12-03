# syntax=docker/dockerfile:1

# ==============================================================================
# Stage 0: assets
# Build-time frontend asset fetch with Bun 1.4.5 (digest-pinned, --frozen-lockfile,
# --ignore-scripts). Zero Bun/Node or node_modules ever enter the prod image.
# ==============================================================================
FROM oven/bun:1.4.5-alpine@sha256:da816670775f4c2b4e990b6b1847cf5540dcdc721a42033dd331ce7a88ba6a3b AS assets
WORKDIR /assets
COPY assets/package.json assets/bun.lock ./
RUN bun install --frozen-lockfile --ignore-scripts && \
    mkdir -p /out/prism && \
    cp node_modules/prismjs/components/prism-*.min.js /out/prism/ && \
    cp node_modules/prismjs/plugins/autoloader/prism-autoloader.min.js /out/prism/

# ==============================================================================
# Stage 1: dev
# Minimal .NET 11 SDK for containerized local dev (dotnet watch via Aspire).
# No clang/AOT toolchain installed.
# ==============================================================================
FROM mcr.microsoft.com/dotnet/sdk:11.0-resolute@sha256:df45bb838cf806ad4436aac1bf2246187824dd6b87c7c6d08b35238a33a57112 AS dev
WORKDIR /src

ENV DOTNET_USE_POLLING_FILE_WATCHER=1 \
    DOTNET_WATCH_RESTART_ON_RUDE_EDIT=1 \
    ASPNETCORE_ENVIRONMENT=Development \
    ASPNETCORE_URLS=http://+:8080

COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/NickSpaghetti.ServiceDefaults/NickSpaghetti.ServiceDefaults.csproj src/NickSpaghetti.ServiceDefaults/
COPY src/NickSpaghetti.Web/NickSpaghetti.Web.csproj src/NickSpaghetti.Web/
RUN dotnet restore src/NickSpaghetti.Web/NickSpaghetti.Web.csproj

COPY src/NickSpaghetti.ServiceDefaults/ src/NickSpaghetti.ServiceDefaults/
COPY src/NickSpaghetti.Web/ src/NickSpaghetti.Web/
COPY --from=assets /out/prism src/NickSpaghetti.Web/wwwroot/js/prism/

EXPOSE 8080
ENTRYPOINT ["dotnet", "watch", "--non-interactive", "run", "--project", "src/NickSpaghetti.Web/NickSpaghetti.Web.csproj", "--no-launch-profile"]

# ==============================================================================
# Stage 2: build
# .NET 11 SDK + Native AOT toolchain (clang, zlib). Used only to compile &
# publish the self-contained native binary for the target architecture.
# ==============================================================================
FROM mcr.microsoft.com/dotnet/sdk:11.0-resolute-aot@sha256:3ef61181bedfffc5bbf47d015df0c754b58192d4e893fdda311172f596236d14 AS build
ARG TARGETARCH
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/NickSpaghetti.ServiceDefaults/NickSpaghetti.ServiceDefaults.csproj src/NickSpaghetti.ServiceDefaults/
COPY src/NickSpaghetti.Web/NickSpaghetti.Web.csproj src/NickSpaghetti.Web/
RUN RID=$([ "$TARGETARCH" = "arm64" ] && echo "linux-arm64" || echo "linux-x64") && \
    dotnet restore src/NickSpaghetti.Web/NickSpaghetti.Web.csproj -r "$RID"

COPY src/NickSpaghetti.ServiceDefaults/ src/NickSpaghetti.ServiceDefaults/
COPY src/NickSpaghetti.Web/ src/NickSpaghetti.Web/

ARG APP_VERSION=dev
RUN RID=$([ "$TARGETARCH" = "arm64" ] && echo "linux-arm64" || echo "linux-x64") && \
    dotnet publish src/NickSpaghetti.Web/NickSpaghetti.Web.csproj \
    -c Release \
    -r "$RID" \
    --no-restore \
    -p:ContinuousIntegrationBuild=true \
    -p:Deterministic=true \
    -p:DebugType=none \
    -p:DebugSymbols=false \
    -p:InformationalVersion="$APP_VERSION" \
    -p:IncludeSourceRevisionInInformationalVersion=false \
    -o /app/publish

# ==============================================================================
# Stage 3: prod
# Distroless chiseled runtime-deps image: no SDK, no .NET runtime, no shell.
# Runs as non-root `app` user.
# ==============================================================================
FROM mcr.microsoft.com/dotnet/runtime-deps:11.0-resolute-chiseled@sha256:6f6dde9333aee4931d59d4aae8638151764dca2ca919962b05b291ec44e39cce AS prod
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080

COPY --from=build /app/publish ./
COPY --from=assets /out/prism ./wwwroot/js/prism/

USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["./NickSpaghetti.Web"]
