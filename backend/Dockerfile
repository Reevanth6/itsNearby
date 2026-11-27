# Builds either host. Usage:
#   docker build -f backend/Dockerfile --build-arg PROJECT=Host.Api/ItsNearby.Api.csproj -t itsnearby-api .
#   docker build -f backend/Dockerfile --build-arg PROJECT=Host.Worker/ItsNearby.Worker.csproj -t itsnearby-worker .
# Build context = repository root (needs infra/db/migrations for the API image).
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG PROJECT=Host.Api/ItsNearby.Api.csproj
WORKDIR /src
COPY backend/ .
RUN dotnet publish "src/${PROJECT}" -c Release -o /out /p:UseAppHost=false

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime
WORKDIR /app
COPY --from=build /out .
COPY infra/db/migrations ./migrations
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
# ENTRYPOINT is set per service in docker-compose / deploy (ItsNearby.Api.dll or ItsNearby.Worker.dll).
ENTRYPOINT ["dotnet", "ItsNearby.Api.dll"]
