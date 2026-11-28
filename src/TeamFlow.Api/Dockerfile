FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props TeamFlow.slnx dotnet-tools.json ./
COPY src/TeamFlow.Domain/TeamFlow.Domain.csproj src/TeamFlow.Domain/
COPY src/TeamFlow.Contracts/TeamFlow.Contracts.csproj src/TeamFlow.Contracts/
COPY src/TeamFlow.Application/TeamFlow.Application.csproj src/TeamFlow.Application/
COPY src/TeamFlow.Infrastructure/TeamFlow.Infrastructure.csproj src/TeamFlow.Infrastructure/
COPY src/TeamFlow.Api/TeamFlow.Api.csproj src/TeamFlow.Api/
RUN dotnet restore src/TeamFlow.Api/TeamFlow.Api.csproj
COPY src/ src/
RUN dotnet restore src/TeamFlow.Api/TeamFlow.Api.csproj && dotnet publish src/TeamFlow.Api/TeamFlow.Api.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
RUN mkdir -p /app/storage/uploads /app/storage/dp-keys && chown -R $APP_UID:$APP_UID /app/storage
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "TeamFlow.Api.dll"]
