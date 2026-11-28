using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using TeamFlow.Application.Abstractions;

namespace TeamFlow.Infrastructure.Persistence;

public sealed class DesignTimeDbContextFactory : IDesignTimeDbContextFactory<TeamFlowDbContext>
{
    public TeamFlowDbContext CreateDbContext(string[] args)
    {
        var connectionString = Environment.GetEnvironmentVariable("ConnectionStrings__Postgres")
            ?? "Host=localhost;Port=5432;Database=teamflow;Username=teamflow;Password=LocalDevOnly!123";
        var options = new DbContextOptionsBuilder<TeamFlowDbContext>()
            .UseNpgsql(connectionString)
            .Options;
        return new TeamFlowDbContext(options, new TenantContext());
    }
}
