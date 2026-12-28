# syntax=docker/dockerfile:1
# Agency service image. Build from the repository root:
#   docker build -f src/Services/Agency/Agency.Api/Dockerfile -t supadupa/agency-api .
# or run its whole stack with: docker compose -f docker/agency/docker-compose.yml up --build

# This stage is used when running from VS in fast mode (Default for Debug configuration)
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS base
USER $APP_UID
WORKDIR /app
EXPOSE 8080
EXPOSE 8081


# This stage is used to build the service project
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
ARG BUILD_CONFIGURATION=Release
WORKDIR /src

# Restore using only the project files, so this layer stays cached until a dependency changes.
COPY ["Directory.Build.props", "./"]
COPY ["src/Shared/Shared.Application/Shared.Application.csproj", "src/Shared/Shared.Application/"]
COPY ["src/Shared/Shared.Infrastructure/Shared.Infrastructure.csproj", "src/Shared/Shared.Infrastructure/"]
COPY ["src/Shared/Shared.Web/Shared.Web.csproj", "src/Shared/Shared.Web/"]
COPY ["src/Services/Agency/Agency.Domain/Agency.Domain.csproj", "src/Services/Agency/Agency.Domain/"]
COPY ["src/Services/Agency/Agency.Application/Agency.Application.csproj", "src/Services/Agency/Agency.Application/"]
COPY ["src/Services/Agency/Agency.Infrastructure/Agency.Infrastructure.csproj", "src/Services/Agency/Agency.Infrastructure/"]
COPY ["src/Services/Agency/Agency.Api/Agency.Api.csproj", "src/Services/Agency/Agency.Api/"]
RUN dotnet restore "src/Services/Agency/Agency.Api/Agency.Api.csproj"

COPY . .
WORKDIR "/src/src/Services/Agency/Agency.Api"
RUN dotnet build "./Agency.Api.csproj" -c $BUILD_CONFIGURATION -o /app/build --no-restore

# This stage is used to publish the service project to be copied to the final stage
FROM build AS publish
ARG BUILD_CONFIGURATION=Release
RUN dotnet publish "./Agency.Api.csproj" -c $BUILD_CONFIGURATION -o /app/publish /p:UseAppHost=false --no-restore

# This stage is used in production or when running from VS in regular mode (Default when not using the Debug configuration)
FROM base AS final
WORKDIR /app
COPY --from=publish /app/publish .
ENTRYPOINT ["dotnet", "Agency.Api.dll"]
