# syntax=docker/dockerfile:1
# LoadTest service image. Build from the repository root:
#   docker build -f src/Services/LoadTest/LoadTest.Api/Dockerfile -t supadupa/loadtest-api .
# or run its whole stack with: docker compose -f docker/loadtest/docker-compose.yml up --build

# This stage is used when running from VS in fast mode (Default for Debug configuration)
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
# Runs as root, because the Docker socket only accepts root.
WORKDIR /app
# The docker command and its compose plugin.
COPY --from=docker:29-cli /usr/local/bin/docker /usr/local/bin/docker
COPY --from=docker:29-cli /usr/local/libexec/docker/cli-plugins/docker-compose /usr/local/libexec/docker/cli-plugins/docker-compose
# Copied into the load generator each time a load test starts.
COPY tests/LoadTests/load-test.js tests/LoadTests/stress.js scripts/
EXPOSE 8080
EXPOSE 8081


# This stage is used to build the service project
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

# Restore using only the project files, so this layer stays cached until a dependency changes.
COPY ["Directory.Build.props", "./"]
COPY ["src/Shared/Shared.Application/Shared.Application.csproj", "src/Shared/Shared.Application/"]
COPY ["src/Shared/Shared.Web/Shared.Web.csproj", "src/Shared/Shared.Web/"]
COPY ["src/Services/LoadTest/LoadTest.Api/LoadTest.Api.csproj", "src/Services/LoadTest/LoadTest.Api/"]
RUN dotnet restore "src/Services/LoadTest/LoadTest.Api/LoadTest.Api.csproj"

COPY . .
WORKDIR "/src/src/Services/LoadTest/LoadTest.Api"
RUN dotnet build "./LoadTest.Api.csproj" -c $BUILD_CONFIGURATION -o /app/build --no-restore

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./LoadTest.Api.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false --no-restore

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "LoadTest.Api.dll"]
