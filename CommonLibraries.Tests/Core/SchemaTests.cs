using CommonLibraries.Core.Database.Schema;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Migrations;

namespace CommonLibraries.Tests.Core;

public class SchemaTests
{
    public class Tag
    {
        public int Id { get; set; }

        public string Name { get; set; } = "";
    }

    public class TagsDbContext(DbContextOptions<TagsDbContext> options) : AppDbContext(options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Tag>().ToTable("Tags");
            base.OnModelCreating(modelBuilder);
        }
    }

    [DbContext(typeof(TagsDbContext))]
    [Migration("20260101000000_Tags")]
    // Without Down, like a migration that cannot be taken back.
    public class TagsMigration(IDbContextSchema schema) : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable("Tags", t => new { Id = t.Column<int>(), Name = t.Column<string>() }, constraints: t => t.PrimaryKey("PK_Tags", e => e.Id));
            migrationBuilder.InsertData("Tags", ["Id", "Name"], [1, "first"]);
            migrationBuilder.EnsureSchema("audit");
            migrationBuilder.CreateTable("Events", t => new { Id = t.Column<int>() }, "audit");
            migrationBuilder.RenameTable("Events", "audit", "Log");
            migrationBuilder.RenameTable("Tags", newName: "Labels");
            migrationBuilder.Sql($"-- schema: {schema.Schema ?? "none"}");
        }

        protected override void BuildTargetModel(ModelBuilder modelBuilder) => modelBuilder.Entity("Tag", tag =>
        {
            tag.Property<int>("Id").HasColumnType("integer");
            tag.Property<string>("Name").IsRequired().HasColumnType("text");
            tag.HasKey("Id");
            tag.ToTable("Tags");
        });
    }

    private sealed class Shelf : DbModel<Shelf>
    {
        private Shelf()
        {
        }

        public int Id { get; set; }

        public string Code { get; set; } = "";

        protected override void OnModelCreating(EntityTypeBuilder<Shelf> builder) => builder.HasIndex(s => s.Code).IsUnique();
    }

    private sealed class Box : DbModel<Box>
    {
        public int Id { get; set; }

        public int ShelfId { get; set; }

        protected override void OnModelCreating(EntityTypeBuilder<Box> builder) => builder.HasOne<Shelf>().WithMany().HasForeignKey(b => b.ShelfId);
    }

    private sealed class BoxDbContext() : AppDbContext(new DbContextOptionsBuilder<BoxDbContext>().UseSqlite("Data Source=:memory:").Options)
    {
        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Box>();
            base.OnModelCreating(modelBuilder);
        }
    }

    [Test]
    public void Inserted_data_follows_its_table_into_the_schema()
    {
        var script = scriptFor("app");
        Assert.That(script, Does.Contain("CREATE TABLE app.\"Tags\"").And.Contain("INSERT INTO app.\"Tags\"").And.Contain("-- schema: app"));
        Assert.That(script, Does.Contain("CREATE TABLE audit.\"Events\""), "a schema that the migration names itself stays");
        Assert.That(script, Does.Contain("ALTER TABLE audit.\"Events\" RENAME TO \"Log\"").And.Contain("ALTER TABLE app.\"Tags\" RENAME TO \"Labels\"")
            .And.Not.Contain("SET SCHEMA"));
    }

    [TestCase(null)]
    [TestCase("")]
    public void A_migration_can_ask_for_the_schema_when_there_is_none(string? schema) =>
        Assert.That(scriptFor(schema), Does.Contain("CREATE TABLE \"Tags\"").And.Contain("-- schema: none"));

    [Test]
    public void Entities_that_others_bring_into_the_model_configure_themselves_too()
    {
        using var db = new BoxDbContext();
        Assert.That(db.Model.FindEntityType(typeof(Shelf))!.GetIndexes().Single().IsUnique);
    }

    private static string scriptFor(string? schema)
    {
        var builder = new DbContextOptionsBuilder<TagsDbContext>().UseNpgsql("Host=unused");
        using var db = new TagsDbContext((DbContextOptions<TagsDbContext>)builder.UseSchema(schema).Options);
        return db.Database.MigrateGenerateScript();
    }
}
