FROM mcr.microsoft.com/dotnet/sdk:10.0 AS test
WORKDIR /src

COPY global.json Directory.Build.props TeamFlow.slnx dotnet-tools.json ./
COPY src/TeamFlow.Domain/TeamFlow.Domain.csproj src/TeamFlow.Domain/
COPY src/TeamFlow.Contracts/TeamFlow.Contracts.csproj src/TeamFlow.Contracts/
COPY src/TeamFlow.Application/TeamFlow.Application.csproj src/TeamFlow.Application/
COPY src/TeamFlow.Infrastructure/TeamFlow.Infrastructure.csproj src/TeamFlow.Infrastructure/
COPY src/TeamFlow.Api/TeamFlow.Api.csproj src/TeamFlow.Api/
COPY src/TeamFlow.Web/TeamFlow.Web.csproj src/TeamFlow.Web/
COPY tests/TeamFlow.IntegrationTests/TeamFlow.IntegrationTests.csproj tests/TeamFlow.IntegrationTests/
COPY tests/TeamFlow.UnitTests/TeamFlow.UnitTests.csproj tests/TeamFlow.UnitTests/
COPY tests/TeamFlow.Web.Tests/TeamFlow.Web.Tests.csproj tests/TeamFlow.Web.Tests/
RUN dotnet restore tests/TeamFlow.IntegrationTests/TeamFlow.IntegrationTests.csproj \
    && dotnet restore tests/TeamFlow.UnitTests/TeamFlow.UnitTests.csproj \
    && dotnet restore tests/TeamFlow.Web.Tests/TeamFlow.Web.Tests.csproj

COPY src/ src/
COPY tests/ tests/

ENTRYPOINT ["dotnet", "test"]
CMD ["tests/TeamFlow.IntegrationTests/TeamFlow.IntegrationTests.csproj", "-c", "Release", "--no-restore"]
