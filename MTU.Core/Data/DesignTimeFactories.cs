using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MTU.Core.Data;

// Used by the EF tooling (dotnet ef migrations ... --context <name>) only. The tooling builds the
// model and never opens a file, so no real path is needed.

public class ChartedSpaceDbContextFactory : IDesignTimeDbContextFactory<ChartedSpaceDbContext>
{
    public ChartedSpaceDbContext CreateDbContext(string[] args) =>
        new(
            new DbContextOptionsBuilder<ChartedSpaceDbContext>()
                .UseSqlite("Data Source=:memory:")
                .Options
        );
}

public class CoreDataDbContextFactory : IDesignTimeDbContextFactory<CoreDataDbContext>
{
    public CoreDataDbContext CreateDbContext(string[] args) =>
        new(
            new DbContextOptionsBuilder<CoreDataDbContext>()
                .UseSqlite("Data Source=:memory:")
                .Options
        );
}

public class CampaignDbContextFactory : IDesignTimeDbContextFactory<CampaignDbContext>
{
    public CampaignDbContext CreateDbContext(string[] args) =>
        new(
            new DbContextOptionsBuilder<CampaignDbContext>()
                .UseSqlite("Data Source=:memory:")
                .Options
        );
}
