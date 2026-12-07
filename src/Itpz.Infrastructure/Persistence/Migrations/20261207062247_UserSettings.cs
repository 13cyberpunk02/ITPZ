using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Itpz.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261207062247_UserSettings : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<bool>(
            name: "auto_save",
            table: "users",
            type: "boolean",
            nullable: false,
            defaultValue: true);

        migrationBuilder.AddColumn<string>(
            name: "note_view",
            table: "users",
            type: "character varying(32)",
            maxLength: 32,
            nullable: false,
            defaultValue: "Document");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(
            name: "auto_save",
            table: "users");

        migrationBuilder.DropColumn(
            name: "note_view",
            table: "users");
    }
}
