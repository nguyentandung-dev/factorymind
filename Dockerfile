FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /repo
COPY src/ src/
RUN dotnet publish src/FactoryMind.Api -c Release -o /app

FROM build AS migrate
COPY dotnet-tools.json .
RUN dotnet tool restore
ENTRYPOINT ["dotnet", "ef", "database", "update", "--no-build", "--configuration", "Release", "--project", "src/FactoryMind.Infrastructure", "--startup-project", "src/FactoryMind.Api"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS api
WORKDIR /app
COPY --from=build /app/ .
USER $APP_UID
ENTRYPOINT ["dotnet", "FactoryMind.Api.dll"]
