# ContactHawk Server — docker build -f server/Dockerfile -t contacthawk-server .   (from the repository root)
# The build runs on the machine's own platform; the output is portable .NET, so one build serves x64 and ARM64 images.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src
COPY src/ContactHawk.Core/ContactHawk.Core.csproj src/ContactHawk.Core/
COPY server/ContactHawk.Server/ContactHawk.Server.csproj server/ContactHawk.Server/
RUN dotnet restore server/ContactHawk.Server/ContactHawk.Server.csproj
COPY src/ContactHawk.Core/ src/ContactHawk.Core/
COPY server/ server/
COPY src/ContactHawk.Desktop/Assets/contacthawk.ico src/ContactHawk.Desktop/Assets/
RUN dotnet publish server/ContactHawk.Server/ContactHawk.Server.csproj -c Release -o /app --no-restore /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:8.0
LABEL org.opencontainers.image.title="ContactHawk Server" \
      org.opencontainers.image.description="Self-hosted contacts server for ContactHawk: sync between PCs, shared family address books and CardDAV for phones, with a web panel." \
      org.opencontainers.image.vendor="Bytehawk Studio" \
      org.opencontainers.image.source="https://github.com/adamglassner/ContactHawk"
WORKDIR /app
COPY --from=build /app .
ENV CH_DATA=/data CH_PORT=8592
VOLUME /data
EXPOSE 8592
HEALTHCHECK --interval=30s --timeout=5s --start-period=15s CMD ["dotnet", "ContactHawkServer.dll", "--healthcheck"]
ENTRYPOINT ["dotnet", "ContactHawkServer.dll"]
