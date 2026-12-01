# Multi-stage build of the standalone task event listener.
FROM mcr.microsoft.com/dotnet/sdk:8.0 AS build
WORKDIR /src

COPY src/TaskManagement.Core/TaskManagement.Core.csproj src/TaskManagement.Core/
COPY src/TaskManagement.Eventing/TaskManagement.Eventing.csproj src/TaskManagement.Eventing/
COPY src/TaskManagement.EventListener/TaskManagement.EventListener.csproj src/TaskManagement.EventListener/
RUN dotnet restore src/TaskManagement.EventListener/TaskManagement.EventListener.csproj

COPY src/ src/
RUN dotnet publish src/TaskManagement.EventListener/TaskManagement.EventListener.csproj -c Release -o /app/publish --no-restore

# Serilog.AspNetCore (and MassTransit's host integration) require the ASP.NET Core shared
# framework, so this worker runs on the aspnet image rather than the plain runtime image.
FROM mcr.microsoft.com/dotnet/aspnet:8.0 AS runtime
WORKDIR /app
COPY --from=build /app/publish ./
ENTRYPOINT ["dotnet", "TaskManagement.EventListener.dll"]
