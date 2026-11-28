FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props TeamFlow.slnx dotnet-tools.json ./
COPY src/TeamFlow.Domain/TeamFlow.Domain.csproj src/TeamFlow.Domain/
COPY src/TeamFlow.Contracts/TeamFlow.Contracts.csproj src/TeamFlow.Contracts/
COPY src/TeamFlow.Web/TeamFlow.Web.csproj src/TeamFlow.Web/
RUN dotnet restore src/TeamFlow.Web/TeamFlow.Web.csproj
COPY src/TeamFlow.Domain/ src/TeamFlow.Domain/
COPY src/TeamFlow.Contracts/ src/TeamFlow.Contracts/
COPY src/TeamFlow.Web/ src/TeamFlow.Web/
ARG API_BASE_URL=/api
ARG HUB_URL=/hubs/board
RUN dotnet restore src/TeamFlow.Web/TeamFlow.Web.csproj && dotnet publish src/TeamFlow.Web/TeamFlow.Web.csproj -c Release -o /app/publish --no-restore -p:ApiBaseUrl=$API_BASE_URL -p:HubUrl=$HUB_URL
RUN set -eu; for file in /app/publish/wwwroot/_framework/dotnet.*.js; do case "$file" in */dotnet.native.*|*/dotnet.runtime.*) ;; *) cp "$file" /app/publish/wwwroot/_framework/dotnet.js ;; esac; done

FROM nginx:1.27-alpine AS final
COPY src/TeamFlow.Web/nginx.conf /etc/nginx/templates/default.conf.template
COPY --from=build /app/publish/wwwroot /usr/share/nginx/html
COPY src/TeamFlow.Web/wwwroot/runtime-config.docker.js /usr/share/nginx/html/runtime-config.js
ENV API_UPSTREAM=http://api:8080
EXPOSE 80
