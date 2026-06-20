# Build context atteso: root della soluzione (vedi docker-compose.yml)
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src

# Restore (layer cache): copia solo il csproj
COPY api_test_auth_certificate/api_test_auth_certificate.csproj api_test_auth_certificate/
RUN dotnet restore api_test_auth_certificate/api_test_auth_certificate.csproj

# Copia il resto e pubblica
COPY api_test_auth_certificate/ api_test_auth_certificate/
RUN dotnet publish api_test_auth_certificate/api_test_auth_certificate.csproj -c Release -o /app/publish /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
EXPOSE 8443
COPY --from=build /app/publish .
ENTRYPOINT ["dotnet", "api_test_auth_certificate.dll"]
