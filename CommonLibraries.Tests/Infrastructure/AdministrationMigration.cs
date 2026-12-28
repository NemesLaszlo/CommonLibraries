using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CommonLibraries.Tests.Infrastructure;

/// <summary>Holds the operations that "dotnet ef migrations add" would write for the engine in use.</summary>
[DbContext(typeof(AdministrationTestDbContext))]
[Migration("20260101000000_Administration")]
public class AdministrationMigration : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        var engine = ActiveProvider switch
        {
            "Microsoft.EntityFrameworkCore.Sqlite" => DatabaseEngine.Sqlite,
            "Npgsql.EntityFrameworkCore.PostgreSQL" => DatabaseEngine.Postgres,
            "Microsoft.EntityFrameworkCore.SqlServer" => DatabaseEngine.SqlServer,
            _ => DatabaseEngine.MySql
        };
        using var db = AdministrationDatabase.ModelOnly(engine);
        var model = db.GetService<IDesignTimeModel>().Model.GetRelationalModel();
        migrationBuilder.Operations.AddRange(db.GetService<IMigrationsModelDiffer>().GetDifferences(null, model));
    }
}
