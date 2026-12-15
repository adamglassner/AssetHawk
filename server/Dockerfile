# AssetHawk Server — docker build -f server/Dockerfile -t assethawk-server .   (from the repository root)
# The build runs on the machine's own platform; the output is portable .NET, so one build serves x64 and ARM64 images.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY server/AssetHawk.Server/AssetHawk.Server.csproj server/AssetHawk.Server/
RUN dotnet restore server/AssetHawk.Server/AssetHawk.Server.csproj
COPY src/Shared/ src/Shared/
COPY server/ server/
COPY src/AssetHawk/Assets/assethawk.ico src/AssetHawk/Assets/
RUN dotnet publish server/AssetHawk.Server/AssetHawk.Server.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0
LABEL org.opencontainers.image.title="AssetHawk Server" \
      org.opencontainers.image.description="Self-hosted server for AssetHawk: one shared asset list for every admin, with a web panel. Recovery keys arrive encrypted with your master password." \
      org.opencontainers.image.vendor="Bytehawk Studio" \
      org.opencontainers.image.source="https://github.com/adamglassner/AssetHawk"
WORKDIR /app
COPY --from=build /app .
ENV AH_DATA=/data AH_PORT=8594
VOLUME /data
EXPOSE 8594
HEALTHCHECK --interval=30s --timeout=5s --start-period=15s CMD ["dotnet", "AssetHawkServer.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "AssetHawkServer.dll"]
