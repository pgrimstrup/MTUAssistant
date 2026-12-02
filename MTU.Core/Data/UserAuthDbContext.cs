using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace MTU.Core.Data;

/// <summary>A person who can sign in. The email address is the user name.</summary>
public class MtuUser : IdentityUser { }

/// <summary>user-auth.dat: ASP.NET Core Identity's users, roles, external logins, claims and
/// tokens. Unlike the other data files it opens read-write: signing in writes to it (failed-attempt
/// counts, lockouts and security stamps), and it is never shared or kept in version control.</summary>
public class UserAuthDbContext(DbContextOptions<UserAuthDbContext> options)
    : IdentityDbContext<MtuUser>(options)
{
    public static DbContextOptions<UserAuthDbContext> Options(string path) =>
        new DbContextOptionsBuilder<UserAuthDbContext>()
            .UseSqlite(MtuDataPaths.ConnectionString(path))
            .Options;

    /// <summary>Creates the file, or applies its pending migrations, and leaves an up-to-date file
    /// alone. Like the other data files it uses the rollback journal rather than write-ahead
    /// logging, so it is one self-contained file.</summary>
    public void MigrateIfNeeded()
    {
        var path = new SqliteConnectionStringBuilder(Database.GetConnectionString()).DataSource;
        if (
            File.Exists(path)
            && !DataFileContext.UsesWriteAheadLog(path)
            && !Database.GetPendingMigrations().Any()
        )
            return;
        Database.Migrate();
        Database.ExecuteSqlRaw("PRAGMA journal_mode = DELETE;");
    }
}

/// <summary>Used by the EF tooling (dotnet ef migrations ... --context UserAuthDbContext) only.</summary>
public class UserAuthDbContextFactory : IDesignTimeDbContextFactory<UserAuthDbContext>
{
    public UserAuthDbContext CreateDbContext(string[] args) =>
        new(UserAuthDbContext.Options(MtuDataPaths.Default.UserAuthPath));
}
