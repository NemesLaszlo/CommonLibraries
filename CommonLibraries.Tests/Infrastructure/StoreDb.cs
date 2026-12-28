using CommonLibraries.AspNetCore.HostedJobs.Runs;
using CommonLibraries.Core.Database;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>A context with a derived one for each engine, as an application with a choice of engines has.</summary>
internal abstract class StoreDb(DbContextOptions options) : AppDbContext(options), IJobRunDbContext
{
    public DbSet<JobRun> JobRuns => Set<JobRun>();

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder) =>
        configurationBuilder.Properties<DateTime>().HaveConversion<UtcConverter>();
}

internal sealed class SqliteStoreDb(DbContextOptions<SqliteStoreDb> options) : StoreDb(options);

internal sealed class PostgresStoreDb(DbContextOptions<PostgresStoreDb> options) : StoreDb(options);

internal sealed class SqlServerStoreDb(DbContextOptions<SqlServerStoreDb> options) : StoreDb(options);

internal sealed class MySqlStoreDb(DbContextOptions<MySqlStoreDb> options) : StoreDb(options);

internal abstract class JobRunsMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.CreateTable("JobRuns", t => new
    {
        Job = t.Column<string>(maxLength: 100),
        LastClaim = t.Column<DateTime>()
    }, constraints: t => t.PrimaryKey("PK_JobRuns", r => r.Job));

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("JobRuns");
}

[DbContext(typeof(SqliteStoreDb))]
[Migration("20260101000000_JobRuns")]
internal sealed class SqliteJobRunsMigration : JobRunsMigration;

[DbContext(typeof(PostgresStoreDb))]
[Migration("20260101000000_JobRuns")]
internal sealed class PostgresJobRunsMigration : JobRunsMigration;

[DbContext(typeof(SqlServerStoreDb))]
[Migration("20260101000000_JobRuns")]
internal sealed class SqlServerJobRunsMigration : JobRunsMigration;

[DbContext(typeof(MySqlStoreDb))]
[Migration("20260101000000_JobRuns")]
internal sealed class MySqlJobRunsMigration : JobRunsMigration;
