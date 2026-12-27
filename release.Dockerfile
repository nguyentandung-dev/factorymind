FROM node@sha256:987aaf3d2df4ec9686fff519d7a4f88b30843b1eed8576c14a045db49fcced96 AS frontend
WORKDIR /web
COPY frontend/package*.json ./
RUN npm ci
COPY frontend/ .
RUN npm run build
CMD ["sh", "-ec", "cp -R dist/. /public/"]

FROM mcr.microsoft.com/dotnet/sdk:10.0@sha256:20ea3ff66cb468380b277c332b64cf816a385e44179a11f43fbd9385de4b0f60 AS build
WORKDIR /repo
COPY src/ src/
RUN dotnet publish src/FactoryMind.Api -c Release -o /api && dotnet publish src/FactoryMind.Worker -c Release -o /worker

FROM build AS migrate
COPY dotnet-tools.json .
RUN dotnet tool restore
ENTRYPOINT ["dotnet","ef","database","update","--configuration","Release","--no-build","--project","src/FactoryMind.Infrastructure","--startup-project","src/FactoryMind.Api"]

FROM mcr.microsoft.com/dotnet/aspnet:10.0@sha256:482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb AS runtime
WORKDIR /app
USER $APP_UID

FROM runtime AS worker
COPY --from=build /worker/ .
ENTRYPOINT ["dotnet","FactoryMind.Worker.dll"]

FROM runtime AS api
COPY --from=build /api/ .
ENTRYPOINT ["dotnet","FactoryMind.Api.dll"]
