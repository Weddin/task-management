# Multi-stage build of the task management API.
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

# Project references are restored together so the layer cache survives source-only changes.
COPY src/TaskManagement.Core/TaskManagement.Core.csproj src/TaskManagement.Core/
COPY src/TaskManagement.Infrastructure/TaskManagement.Infrastructure.csproj src/TaskManagement.Infrastructure/
COPY src/TaskManagement.Eventing/TaskManagement.Eventing.csproj src/TaskManagement.Eventing/
COPY src/TaskManagement.Api/TaskManagement.Api.csproj src/TaskManagement.Api/

# The migration project is referenced by the API: the runtime applies migrations through the
# assembly named by Persistence:MigrationsAssembly, so it has to be part of the published output.
COPY tools/TaskManagement.Migrations.Postgres/TaskManagement.Migrations.Postgres.csproj tools/TaskManagement.Migrations.Postgres/
RUN dotnet restore src/TaskManagement.Api/TaskManagement.Api.csproj

COPY src/ src/
COPY tools/ tools/
RUN dotnet publish src/TaskManagement.Api/TaskManagement.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish ./
EXPOSE 8080
ENTRYPOINT ["dotnet", "TaskManagement.Api.dll"]
