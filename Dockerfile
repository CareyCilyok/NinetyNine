# ─── Stage 1: build ───────────────────────────────────────────────────────────
# Use the full SDK image (not alpine) for the build stage. Alpine-based SDK images
# can fail with certain NuGet packages that rely on native code (e.g. MongoDB
# driver native libraries, SkiaSharp). The build stage is discarded after
# publish, so its size does not affect the final image.
# SDK pinned to an exact patch, for reproducibility. The floating `10.0` tag
# moved from .302 to .400 mid-session, which is exactly the kind of drift that
# makes "it built yesterday" untrustworthy. Bump deliberately, and re-run
# `node scripts/ux-smoke.mjs 8080` against the container afterwards.
FROM mcr.microsoft.com/dotnet/sdk:10.0.302 AS build
WORKDIR /src

# ── Restore ───────────────────────────────────────────────────────────────────
# The full source is copied BEFORE restore, on purpose.
#
# This used to be a cache-optimised two-step: copy only the .csproj files,
# restore, then copy src/ and publish with --no-restore. That gave a stable
# restore layer across source-only edits, and it silently broke the image.
#
# Restoring against a tree containing only .csproj files — no wwwroot, no
# .razor — computes the static-web-assets graph for an effectively empty web
# project. `publish --no-restore` then reuses that state and emits NO
# `wwwroot/_framework`, so `blazor.web.js` is missing from the image.
#
# On .NET 8 that was invisible, because blazor.web.js was served by an endpoint
# registered by MapRazorComponents rather than from static assets. On .NET 9+
# `MapStaticAssets` serves it out of the endpoints manifest, so the missing
# asset becomes a 404: `window.Blazor` never defines, the SignalR circuit never
# connects, and every interactive page renders correctly while being completely
# inert. /healthz still returns 200. Nothing in the logs complains.
#
# Reproduced by running both orderings against a clean tree in the same SDK
# image: csproj-first restore -> _framework ABSENT; source-first -> present.
#
# The cost is that any source change now busts the restore layer. That is worth
# paying to not ship a dead app. If build time becomes a problem, the right fix
# is a NuGet package cache mount, not reordering this back.
COPY NinetyNine.sln .
COPY src/ src/

# Restore and publish for the one runtime the image runs on. Without a RID,
# publish ships native libraries for every platform any package supports —
# measured at 471 MB of runtimes/ (Windows builds alone ~320 MB), against
# ~13 MB for linux-musl-x64 (libSkiaSharp.so for avatar processing).
# Restore and publish must agree on the RID, or --no-restore fails.
ARG RID=linux-musl-x64
RUN dotnet restore src/NinetyNine.Web/NinetyNine.Web.csproj -r $RID

# ── Publish ───────────────────────────────────────────────────────────────────
# SOURCE_REVISION is the commit being built. The image has no .git (see
# .dockerignore), so the SDK cannot find it by itself; the deploy workflow
# passes it and it lands in the assembly's informational version
# ("0.11.0+<sha>"), which GET /version reports. Declared here, after restore,
# so a new commit does not invalidate the restore layer. Empty for local
# builds: the app then reports no commit.
ARG SOURCE_REVISION=
RUN dotnet publish src/NinetyNine.Web/NinetyNine.Web.csproj \
        -c Release \
        -r $RID \
        --self-contained false \
        -o /app/publish \
        --no-restore \
        -p:SourceRevisionId=$SOURCE_REVISION

# ─── Stage 2: runtime ─────────────────────────────────────────────────────────
# aspnet:10.0-alpine produces an image ~100-130 MB vs ~220 MB for the Debian
# variant. The official Microsoft aspnet images ship with a pre-created non-root
# user whose UID is exposed via the $APP_UID build argument (default 1654).
FROM mcr.microsoft.com/dotnet/aspnet:11.0-alpine AS runtime

# Time zone data. Alpine ships none, and without it .NET finds no zone at all,
# so every date would be shown in UTC (Services/PlayerClock.cs).
RUN apk add --no-cache tzdata

WORKDIR /app

# Copy only the published output — no SDK, no source code.
COPY --from=build /app/publish .

# ── Data Protection key ring directory ───────────────────────────────────────
# ASP.NET Core Data Protection persists its key ring here. Created with ownership
# matching the non-root $APP_UID user so the app can write keys at startup.
# Mount a volume at this path in compose to survive container rebuilds — without
# persistence every rebuild regenerates the key ring and invalidates all existing
# browser cookies (auth + antiforgery). The path is matched by the configuration
# in Program.cs (Directory.CreateDirectory(dataProtectionKeysPath)).
RUN mkdir -p /var/ninetynine/keys \
    && chown -R $APP_UID:$APP_UID /var/ninetynine

# ── Runtime configuration ─────────────────────────────────────────────────────
# Bind to non-privileged port 8080 so the container runs without NET_BIND_SERVICE
# capability. The reverse-proxy / compose port mapping handles 80 -> 8080.
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production

# Disable ASP.NET Core's file-watcher to save CPU in production.
ENV DOTNET_USE_POLLING_FILE_WATCHER=false

EXPOSE 8080

# ── Non-root execution ────────────────────────────────────────────────────────
# The official Microsoft runtime images ship the 'app' user with UID $APP_UID.
# Switching to it here satisfies CIS Docker Benchmark 4.1 (non-root container).
USER $APP_UID

# ── Health check ──────────────────────────────────────────────────────────────
# The /healthz endpoint is wired in Program.cs via MapHealthChecks.
# Uses wget (busybox) which is present on alpine without installing extra packages.
# --spider makes wget exit non-zero on HTTP error responses (4xx/5xx).
HEALTHCHECK --interval=30s --timeout=10s --start-period=30s --retries=3 \
    CMD wget --quiet --tries=1 --spider http://localhost:8080/healthz || exit 1

ENTRYPOINT ["dotnet", "NinetyNine.Web.dll"]
