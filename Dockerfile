FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props TeamFlow.slnx dotnet-tools.json ./
COPY src/TeamFlow.Domain/TeamFlow.Domain.csproj src/TeamFlow.Domain/
COPY src/TeamFlow.Contracts/TeamFlow.Contracts.csproj src/TeamFlow.Contracts/
COPY src/TeamFlow.Application/TeamFlow.Application.csproj src/TeamFlow.Application/
COPY src/TeamFlow.Infrastructure/TeamFlow.Infrastructure.csproj src/TeamFlow.Infrastructure/
COPY src/TeamFlow.Api/TeamFlow.Api.csproj src/TeamFlow.Api/
COPY src/TeamFlow.Notifications/TeamFlow.Notifications.csproj src/TeamFlow.Notifications/
COPY src/TeamFlow.Web/TeamFlow.Web.csproj src/TeamFlow.Web/
RUN dotnet restore src/TeamFlow.Api/TeamFlow.Api.csproj && \
    dotnet restore src/TeamFlow.Notifications/TeamFlow.Notifications.csproj && \
    dotnet restore src/TeamFlow.Web/TeamFlow.Web.csproj
COPY src/ src/
ARG API_BASE_URL=/api
ARG HUB_URL=/hubs/board
RUN dotnet publish src/TeamFlow.Api/TeamFlow.Api.csproj -c Release -o /app/publish/api --no-restore && \
    dotnet publish src/TeamFlow.Notifications/TeamFlow.Notifications.csproj -c Release -o /app/publish/notifications --no-restore && \
    dotnet publish src/TeamFlow.Web/TeamFlow.Web.csproj -c Release -o /app/publish/web --no-restore -p:ApiBaseUrl=$API_BASE_URL -p:HubUrl=$HUB_URL
RUN set -eu; for file in /app/publish/web/wwwroot/_framework/dotnet.*.js; do case "$file" in */dotnet.native.*|*/dotnet.runtime.*) ;; *) cp "$file" /app/publish/web/wwwroot/_framework/dotnet.js ;; esac; done

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
RUN apt-get update && \
    DEBIAN_FRONTEND=noninteractive apt-get install -y --no-install-recommends nginx gettext-base libgssapi-krb5-2 && \
    rm -rf /var/lib/apt/lists/*
COPY --from=build /app/publish/api ./api
COPY --from=build /app/publish/notifications ./notifications
COPY --from=build /app/publish/web/wwwroot ./web/wwwroot
COPY src/TeamFlow.Web/wwwroot/runtime-config.docker.js ./web/wwwroot/runtime-config.js
COPY deploy/render/nginx.conf.template /app/nginx.conf.template
COPY deploy/render/start-render.sh /app/start-render.sh
RUN chmod +x /app/start-render.sh && \
    mkdir -p /app/storage/uploads /app/storage/dp-keys && \
    chown -R $APP_UID:$APP_UID /app/storage
ENV ASPNETCORE_ENVIRONMENT=Production \
    ASPNETCORE_URLS=http://+:8080 \
    PORT=10000 \
    API_UPSTREAM=http://127.0.0.1:8080
EXPOSE 10000
USER $APP_UID
ENTRYPOINT ["/app/start-render.sh"]
