# Pinned SDK: CI floats on the newest .NET 10 SDK and new analyzers once broke the Release build (2026-11-13).
FROM mcr.microsoft.com/dotnet/sdk:10.0.400 AS build
WORKDIR /src
COPY . .
# The image does not need openapi.json; generating it would start the app during publish.
RUN dotnet publish src/Api/HQSCare.Api.csproj -c Release -o /out -p:OpenApiGenerateDocuments=false

# Runtime tag floats on patch versions so rebuilding picks up security fixes.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
RUN apt-get update \
    && apt-get install -y --no-install-recommends ca-certificates curl apt-transport-https lsb-release gnupg \
    && mkdir -p /etc/apt/keyrings \
    && curl -sLS https://packages.microsoft.com/keys/microsoft.asc | gpg --dearmor -o /etc/apt/keyrings/microsoft.gpg \
    && chmod go+r /etc/apt/keyrings/microsoft.gpg \
    && AZ_DIST=$(lsb_release -cs) \
    && printf "Types: deb\nURIs: https://packages.microsoft.com/repos/azure-cli/\nSuites: %s\nComponents: main\nArchitectures: %s\nSigned-by: /etc/apt/keyrings/microsoft.gpg\n" "$AZ_DIST" "$(dpkg --print-architecture)" > /etc/apt/sources.list.d/azure-cli.sources \
    && apt-get update \
    && apt-get install -y --no-install-recommends azure-cli \
    && rm -rf /var/lib/apt/lists/*
WORKDIR /app
ENV AZURE_CONFIG_DIR=/home/app/.azure
COPY --from=build /out .
# Serilog writes logs/ under the content root in Production; Azure CLI stores tokens in /home/app/.azure.
RUN mkdir -p /app/logs /home/app/.azure && chown -R "$APP_UID":"$APP_UID" /app/logs /home/app/.azure
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "HQSCare.Api.dll"]