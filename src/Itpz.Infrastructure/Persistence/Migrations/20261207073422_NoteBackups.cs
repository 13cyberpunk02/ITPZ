using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Itpz.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261207073422_NoteBackups : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "note_backups",
            columns: table => new
            {
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                schema_version_id = table.Column<int>(type: "integer", nullable: false),
                content = table.Column<string>(type: "xml", nullable: false),
                lost = table.Column<string>(type: "jsonb", nullable: false),
                moved = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                created_by_id = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_note_backups", x => x.project_id);
                table.ForeignKey(
                    name: "fk_note_backups_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
                table.ForeignKey(
                    name: "fk_note_backups_schema_versions_schema_version_id",
                    column: x => x.schema_version_id,
                    principalTable: "schema_versions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateIndex(
            name: "ix_note_backups_schema_version_id",
            table: "note_backups",
            column: "schema_version_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "note_backups");
    }
}
