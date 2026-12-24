using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace Falcon.Data.Migrations;

/// <summary>The shared schema with row-level security, run exactly as written in the contract.</summary>
[DbContext(typeof(FalconDbContext))]
[Migration("0001_Initial")]
public sealed class Initial : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) =>
        migrationBuilder.Sql(ReadSql("0001_initial.sql"));

    protected override void Down(MigrationBuilder migrationBuilder) =>
        throw new NotSupportedException("The initial migration is not reversible.");

    private static string ReadSql(string name)
    {
        using var stream = typeof(Initial).Assembly.GetManifestResourceStream(name)
            ?? throw new InvalidOperationException($"Missing embedded SQL: {name}");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
