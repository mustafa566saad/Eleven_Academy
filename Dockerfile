# Build Stage
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /app

# Copy solution and project files for caching layer
COPY Directory.Build.props ./
COPY Eleven.slnx ./
COPY src/Eleven.Domain/*.csproj ./src/Eleven.Domain/
COPY src/Eleven.Application/*.csproj ./src/Eleven.Application/
COPY src/Eleven.Infrastructure/*.csproj ./src/Eleven.Infrastructure/
COPY src/Eleven.Api/*.csproj ./src/Eleven.Api/
COPY tests/Eleven.Domain.Tests/*.csproj ./tests/Eleven.Domain.Tests/
COPY tests/Eleven.Application.Tests/*.csproj ./tests/Eleven.Application.Tests/
COPY tests/Eleven.Api.IntegrationTests/*.csproj ./tests/Eleven.Api.IntegrationTests/

# Restore dependencies
RUN dotnet restore src/Eleven.Api/Eleven.Api.csproj

# Copy all source files
COPY src/ ./src/

# Build and publish API project
WORKDIR /app/src/Eleven.Api
RUN dotnet publish Eleven.Api.csproj -c Release -o /app/publish /p:UseAppHost=false

# Runtime Stage
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app

# Install tzdata so IANA timezones (e.g., Africa/Cairo) resolve reliably in Linux containers
RUN apt-get update \
    && apt-get install -y --no-install-recommends tzdata \
    && rm -rf /var/lib/apt/lists/*

# Run as non-root user 'app' (built into .NET container images)
USER app

EXPOSE 8080
ENV ASPNETCORE_URLS=http://+:8080
ENV ASPNETCORE_ENVIRONMENT=Production

COPY --from=build /app/publish .

ENTRYPOINT ["dotnet", "Eleven.Api.dll"]

