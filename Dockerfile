FROM node:24-bookworm-slim AS node
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
COPY --from=node /usr/local/bin/node /usr/local/bin/node
COPY --from=node /usr/local/lib/node_modules/npm /usr/local/lib/node_modules/npm
RUN ln -s ../lib/node_modules/npm/bin/npm-cli.js /usr/local/bin/npm
WORKDIR /src
COPY . .
RUN npm ci --prefix quickapp.client \
    && dotnet publish QuickApp.Server -c Release -o /out -p:ShouldRunNpmInstall=false \
    && test -s /out/wwwroot/index.html

FROM mcr.microsoft.com/dotnet/aspnet:10.0
WORKDIR /app
COPY --from=build --chown=app:app /out .
USER app
EXPOSE 8080
ENTRYPOINT ["dotnet", "QuickApp.Server.dll"]
