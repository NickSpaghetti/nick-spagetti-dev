# syntax=docker/dockerfile:1

# ==============================================================================
# Stage 1: dev
# Minimal .NET 11 SDK for containerized local dev (dotnet watch via Aspire).
# No clang/AOT toolchain installed.
# ==============================================================================
FROM mcr.microsoft.com/dotnet/sdk:11.0-resolute AS dev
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

EXPOSE 8080
ENTRYPOINT ["dotnet", "watch", "--non-interactive", "run", "--project", "src/NickSpaghetti.Web/NickSpaghetti.Web.csproj", "--no-launch-profile"]

# ==============================================================================
# Stage 2: build
# .NET 11 SDK + Native AOT toolchain (clang, zlib). Used only to compile &
# publish the self-contained native binary for the target architecture.
# ==============================================================================
FROM mcr.microsoft.com/dotnet/sdk:11.0-resolute-aot AS build
ARG TARGETARCH
WORKDIR /src

COPY Directory.Build.props Directory.Packages.props .editorconfig ./
COPY src/NickSpaghetti.ServiceDefaults/NickSpaghetti.ServiceDefaults.csproj src/NickSpaghetti.ServiceDefaults/
COPY src/NickSpaghetti.Web/NickSpaghetti.Web.csproj src/NickSpaghetti.Web/
RUN RID=$([ "$TARGETARCH" = "arm64" ] && echo "linux-arm64" || echo "linux-x64") && \
    dotnet restore src/NickSpaghetti.Web/NickSpaghetti.Web.csproj -r "$RID"

COPY src/NickSpaghetti.ServiceDefaults/ src/NickSpaghetti.ServiceDefaults/
COPY src/NickSpaghetti.Web/ src/NickSpaghetti.Web/

RUN RID=$([ "$TARGETARCH" = "arm64" ] && echo "linux-arm64" || echo "linux-x64") && \
    dotnet publish src/NickSpaghetti.Web/NickSpaghetti.Web.csproj \
    -c Release \
    -r "$RID" \
    --no-restore \
    -p:DebugType=none \
    -p:DebugSymbols=false \
    -o /app/publish

# ==============================================================================
# Stage 3: prod
# Distroless chiseled runtime-deps image: no SDK, no .NET runtime, no shell.
# Runs as non-root `app` user.
# ==============================================================================
FROM mcr.microsoft.com/dotnet/runtime-deps:11.0-resolute-chiseled AS prod
WORKDIR /app

ENV ASPNETCORE_URLS=http://+:8080

COPY --from=build /app/publish ./

USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["./NickSpaghetti.Web"]
