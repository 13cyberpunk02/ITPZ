using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Itpz.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261204104330_ValidationErrorSection : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_validation_errors_project_id",
            table: "validation_errors");

        migrationBuilder.AddColumn<string>(
            name: "section",
            table: "validation_errors",
            type: "character varying(2000)",
            maxLength: 2000,
            nullable: false,
            defaultValue: "");

        migrationBuilder.AddColumn<string>(
            name: "section_label",
            table: "validation_errors",
            type: "text",
            nullable: false,
            defaultValue: "");

        migrationBuilder.CreateIndex(
            name: "ix_validation_errors_project_id_section",
            table: "validation_errors",
            columns: new[] { "project_id", "section" });
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "ix_validation_errors_project_id_section",
            table: "validation_errors");

        migrationBuilder.DropColumn(
            name: "section",
            table: "validation_errors");

        migrationBuilder.DropColumn(
            name: "section_label",
            table: "validation_errors");

        migrationBuilder.CreateIndex(
            name: "ix_validation_errors_project_id",
            table: "validation_errors",
            column: "project_id");
    }
}
