using System;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql.EntityFrameworkCore.PostgreSQL.Metadata;

#nullable disable

namespace Itpz.Infrastructure.Persistence.Migrations;

/// <inheritdoc />
public partial class _20261204093914_InitialCreate : Migration
{
    /// <inheritdoc />
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "schema_versions",
            columns: table => new
            {
                id = table.Column<int>(type: "integer", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                major = table.Column<int>(type: "integer", nullable: false),
                minor = table.Column<int>(type: "integer", nullable: false),
                xsd = table.Column<string>(type: "text", nullable: false),
                xsl = table.Column<string>(type: "text", nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_schema_versions", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "users",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                login = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                password_hash = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                last_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                first_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                middle_name = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                email = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: true),
                phone = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: true),
                role = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                is_active = table.Column<bool>(type: "boolean", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_users", x => x.id);
            });

        migrationBuilder.CreateTable(
            name: "audit_events",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: true),
                user_name = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                title = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                entity = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                details = table.Column<string>(type: "text", nullable: true),
                properties = table.Column<string>(type: "jsonb", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_audit_events", x => x.id);
                table.ForeignKey(
                    name: "fk_audit_events_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.SetNull);
            });

        migrationBuilder.CreateTable(
            name: "projects",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                comment = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                type = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                is_public = table.Column<bool>(type: "boolean", nullable: false),
                owner_id = table.Column<Guid>(type: "uuid", nullable: false),
                schema_version_id = table.Column<int>(type: "integer", nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                validated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                deleted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_projects", x => x.id);
                table.ForeignKey(
                    name: "fk_projects_schema_versions_schema_version_id",
                    column: x => x.schema_version_id,
                    principalTable: "schema_versions",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
                table.ForeignKey(
                    name: "fk_projects_users_owner_id",
                    column: x => x.owner_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Restrict);
            });

        migrationBuilder.CreateTable(
            name: "refresh_tokens",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                token_hash = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: false),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                expires_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                revoked_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                replaced_by_id = table.Column<Guid>(type: "uuid", nullable: true)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_refresh_tokens", x => x.id);
                table.ForeignKey(
                    name: "fk_refresh_tokens_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "user_words",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                user_id = table.Column<Guid>(type: "uuid", nullable: false),
                word = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_user_words", x => x.id);
                table.ForeignKey(
                    name: "fk_user_words_users_user_id",
                    column: x => x.user_id,
                    principalTable: "users",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "note_documents",
            columns: table => new
            {
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                content = table.Column<string>(type: "xml", nullable: false),
                updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_note_documents", x => x.project_id);
                table.ForeignKey(
                    name: "fk_note_documents_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "project_files",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                extension = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                relative_path = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: false),
                size = table.Column<long>(type: "bigint", nullable: false),
                checksum = table.Column<string>(type: "character(8)", fixedLength: true, maxLength: 8, nullable: true),
                status = table.Column<string>(type: "character varying(32)", maxLength: 32, nullable: false),
                storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false),
                upload_id = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: true),
                created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_project_files", x => x.id);
                table.ForeignKey(
                    name: "fk_project_files_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "validation_errors",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                project_id = table.Column<Guid>(type: "uuid", nullable: false),
                path = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: false),
                message = table.Column<string>(type: "text", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_validation_errors", x => x.id);
                table.ForeignKey(
                    name: "fk_validation_errors_projects_project_id",
                    column: x => x.project_id,
                    principalTable: "projects",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "file_parts",
            columns: table => new
            {
                id = table.Column<long>(type: "bigint", nullable: false)
                    .Annotation("Npgsql:ValueGenerationStrategy", NpgsqlValueGenerationStrategy.IdentityAlwaysColumn),
                file_id = table.Column<Guid>(type: "uuid", nullable: false),
                part_number = table.Column<int>(type: "integer", nullable: false),
                e_tag = table.Column<string>(type: "character varying(128)", maxLength: 128, nullable: false),
                size = table.Column<long>(type: "bigint", nullable: false),
                incremental_crc = table.Column<long>(type: "bigint", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_file_parts", x => x.id);
                table.ForeignKey(
                    name: "fk_file_parts_project_files_file_id",
                    column: x => x.file_id,
                    principalTable: "project_files",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateTable(
            name: "file_signatures",
            columns: table => new
            {
                id = table.Column<Guid>(type: "uuid", nullable: false),
                file_id = table.Column<Guid>(type: "uuid", nullable: false),
                name = table.Column<string>(type: "character varying(260)", maxLength: 260, nullable: false),
                size = table.Column<long>(type: "bigint", nullable: false),
                checksum = table.Column<string>(type: "character(8)", fixedLength: true, maxLength: 8, nullable: false),
                storage_key = table.Column<string>(type: "character varying(512)", maxLength: 512, nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("pk_file_signatures", x => x.id);
                table.ForeignKey(
                    name: "fk_file_signatures_project_files_file_id",
                    column: x => x.file_id,
                    principalTable: "project_files",
                    principalColumn: "id",
                    onDelete: ReferentialAction.Cascade);
            });

        migrationBuilder.CreateIndex(
            name: "ix_audit_events_occurred_at",
            table: "audit_events",
            column: "occurred_at");

        migrationBuilder.CreateIndex(
            name: "ix_audit_events_type",
            table: "audit_events",
            column: "type");

        migrationBuilder.CreateIndex(
            name: "ix_audit_events_user_id",
            table: "audit_events",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_file_parts_file_id_part_number",
            table: "file_parts",
            columns: new[] { "file_id", "part_number" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_file_signatures_file_id",
            table: "file_signatures",
            column: "file_id");

        migrationBuilder.CreateIndex(
            name: "ix_file_signatures_storage_key",
            table: "file_signatures",
            column: "storage_key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_project_files_project_id_relative_path_name",
            table: "project_files",
            columns: new[] { "project_id", "relative_path", "name" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_project_files_storage_key",
            table: "project_files",
            column: "storage_key",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_projects_deleted_at",
            table: "projects",
            column: "deleted_at");

        migrationBuilder.CreateIndex(
            name: "ix_projects_owner_id",
            table: "projects",
            column: "owner_id");

        migrationBuilder.CreateIndex(
            name: "ix_projects_schema_version_id",
            table: "projects",
            column: "schema_version_id");

        migrationBuilder.CreateIndex(
            name: "ix_projects_status",
            table: "projects",
            column: "status");

        migrationBuilder.CreateIndex(
            name: "ix_refresh_tokens_expires_at",
            table: "refresh_tokens",
            column: "expires_at");

        migrationBuilder.CreateIndex(
            name: "ix_refresh_tokens_token_hash",
            table: "refresh_tokens",
            column: "token_hash",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_refresh_tokens_user_id",
            table: "refresh_tokens",
            column: "user_id");

        migrationBuilder.CreateIndex(
            name: "ix_schema_versions_major_minor",
            table: "schema_versions",
            columns: new[] { "major", "minor" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_user_words_user_id_word",
            table: "user_words",
            columns: new[] { "user_id", "word" },
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_users_login",
            table: "users",
            column: "login",
            unique: true);

        migrationBuilder.CreateIndex(
            name: "ix_validation_errors_project_id",
            table: "validation_errors",
            column: "project_id");
    }

    /// <inheritdoc />
    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable(
            name: "audit_events");

        migrationBuilder.DropTable(
            name: "file_parts");

        migrationBuilder.DropTable(
            name: "file_signatures");

        migrationBuilder.DropTable(
            name: "note_documents");

        migrationBuilder.DropTable(
            name: "refresh_tokens");

        migrationBuilder.DropTable(
            name: "user_words");

        migrationBuilder.DropTable(
            name: "validation_errors");

        migrationBuilder.DropTable(
            name: "project_files");

        migrationBuilder.DropTable(
            name: "projects");

        migrationBuilder.DropTable(
            name: "schema_versions");

        migrationBuilder.DropTable(
            name: "users");
    }
}
