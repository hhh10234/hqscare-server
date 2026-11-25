# Pinned SDK: CI floats on the newest .NET 10 SDK and new analyzers once broke the Release build (2026-11-13).
FROM mcr.microsoft.com/dotnet/sdk:10.0.400 AS build
WORKDIR /src
COPY . .
# The image does not need openapi.json; generating it would start the app during publish.
RUN dotnet publish src/Api/HQSCare.Api.csproj -c Release -o /out -p:OpenApiGenerateDocuments=false

# Runtime tag floats on patch versions so rebuilding picks up security fixes.
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /out .
# Serilog writes logs/ under the content root in Production; the non-root user needs write access.
RUN mkdir -p /app/logs && chown "$APP_UID" /app/logs
USER $APP_UID
EXPOSE 8080
ENTRYPOINT ["dotnet", "HQSCare.Api.dll"]
