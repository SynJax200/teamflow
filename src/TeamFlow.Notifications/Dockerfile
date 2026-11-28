FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
WORKDIR /src
COPY global.json Directory.Build.props TeamFlow.slnx dotnet-tools.json ./
COPY src/TeamFlow.Domain/TeamFlow.Domain.csproj src/TeamFlow.Domain/
COPY src/TeamFlow.Contracts/TeamFlow.Contracts.csproj src/TeamFlow.Contracts/
COPY src/TeamFlow.Notifications/TeamFlow.Notifications.csproj src/TeamFlow.Notifications/
RUN dotnet restore src/TeamFlow.Notifications/TeamFlow.Notifications.csproj
COPY src/TeamFlow.Domain/ src/TeamFlow.Domain/
COPY src/TeamFlow.Contracts/ src/TeamFlow.Contracts/
COPY src/TeamFlow.Notifications/ src/TeamFlow.Notifications/
RUN dotnet restore src/TeamFlow.Notifications/TeamFlow.Notifications.csproj && dotnet publish src/TeamFlow.Notifications/TeamFlow.Notifications.csproj -c Release -o /app/publish --no-restore

FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
WORKDIR /app
COPY --from=build /app/publish .
ENV ASPNETCORE_URLS=http://+:8080
EXPOSE 8080
USER $APP_UID
ENTRYPOINT ["dotnet", "TeamFlow.Notifications.dll"]
