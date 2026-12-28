using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gms.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCosting : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "default_rate_per_second",
                table: "processes",
                type: "numeric(18,5)",
                precision: 18,
                scale: 5,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "costing_global_changes",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "citext", maxLength: 30, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    percent = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: false),
                    effective_date = table.Column<DateOnly>(type: "date", nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    customer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    fg_kind = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: true),
                    process_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    excluded_fg_ids = table.Column<List<Guid>>(type: "uuid[]", nullable: false),
                    applied_by = table.Column<Guid>(type: "uuid", nullable: true),
                    applied_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_by = table.Column<Guid>(type: "uuid", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_costing_global_changes", x => x.id);
                    table.CheckConstraint("ck_costing_global_changes_percent", "percent > -100 AND percent <> 0");
                    table.CheckConstraint("ck_costing_global_changes_status", "status IN ('Draft','Applied','Cancelled')");
                    table.ForeignKey(
                        name: "FK_costing_global_changes_customers_customer_id",
                        column: x => x.customer_id,
                        principalTable: "customers",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "costings",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    fg_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version = table.Column<int>(type: "integer", nullable: false),
                    code = table.Column<string>(type: "citext", maxLength: 80, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    origin = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    effective_date = table.Column<DateOnly>(type: "date", nullable: true),
                    notes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    submitted_by = table.Column<Guid>(type: "uuid", nullable: true),
                    submitted_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decided_by = table.Column<Guid>(type: "uuid", nullable: true),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    decision_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    global_change_id = table.Column<Guid>(type: "uuid", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<Guid>(type: "uuid", nullable: true),
                    updated_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    updated_by = table.Column<Guid>(type: "uuid", nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_costings", x => x.id);
                    table.CheckConstraint("ck_costings_effective_date", "status NOT IN ('PendingApproval','Approved') OR effective_date IS NOT NULL");
                    table.CheckConstraint("ck_costings_origin", "origin IN ('Manual','Mass','Migration')");
                    table.CheckConstraint("ck_costings_status", "status IN ('Draft','PendingApproval','Rejected','Approved','Cancelled','Discarded')");
                    table.CheckConstraint("ck_costings_version", "version >= 1");
                    table.ForeignKey(
                        name: "FK_costings_costing_global_changes_global_change_id",
                        column: x => x.global_change_id,
                        principalTable: "costing_global_changes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_costings_fgs_fg_id",
                        column: x => x.fg_id,
                        principalTable: "fgs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "costing_global_change_items",
                columns: table => new
                {
                    global_change_id = table.Column<Guid>(type: "uuid", nullable: false),
                    fg_id = table.Column<Guid>(type: "uuid", nullable: false),
                    source_costing_id = table.Column<Guid>(type: "uuid", nullable: true),
                    result_costing_id = table.Column<Guid>(type: "uuid", nullable: true),
                    skip_reason = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_costing_global_change_items", x => new { x.global_change_id, x.fg_id });
                    table.ForeignKey(
                        name: "FK_costing_global_change_items_costing_global_changes_global_c~",
                        column: x => x.global_change_id,
                        principalTable: "costing_global_changes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_costing_global_change_items_costings_result_costing_id",
                        column: x => x.result_costing_id,
                        principalTable: "costings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_costing_global_change_items_costings_source_costing_id",
                        column: x => x.source_costing_id,
                        principalTable: "costings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_costing_global_change_items_fgs_fg_id",
                        column: x => x.fg_id,
                        principalTable: "fgs",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "costing_lines",
                columns: table => new
                {
                    costing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    process_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false),
                    rate_per_second = table.Column<decimal>(type: "numeric(18,5)", precision: 18, scale: 5, nullable: true),
                    adjustment_percent = table.Column<decimal>(type: "numeric(9,2)", precision: 9, scale: 2, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_costing_lines", x => new { x.costing_id, x.process_id });
                    table.CheckConstraint("ck_costing_lines_adjustment", "adjustment_percent >= 0");
                    table.CheckConstraint("ck_costing_lines_rate", "rate_per_second IS NULL OR rate_per_second > 0");
                    table.ForeignKey(
                        name: "FK_costing_lines_costings_costing_id",
                        column: x => x.costing_id,
                        principalTable: "costings",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_costing_lines_processes_process_id",
                        column: x => x.process_id,
                        principalTable: "processes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "costing_cells",
                columns: table => new
                {
                    costing_id = table.Column<Guid>(type: "uuid", nullable: false),
                    process_id = table.Column<Guid>(type: "uuid", nullable: false),
                    size_id = table.Column<Guid>(type: "uuid", nullable: false),
                    standard_seconds = table.Column<decimal>(type: "numeric(12,2)", precision: 12, scale: 2, nullable: true),
                    tariff = table.Column<decimal>(type: "numeric(18,5)", precision: 18, scale: 5, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_costing_cells", x => new { x.costing_id, x.process_id, x.size_id });
                    table.CheckConstraint("ck_costing_cells_seconds", "standard_seconds IS NULL OR standard_seconds > 0");
                    table.CheckConstraint("ck_costing_cells_tariff", "tariff IS NULL OR tariff > 0");
                    table.ForeignKey(
                        name: "FK_costing_cells_costing_lines_costing_id_process_id",
                        columns: x => new { x.costing_id, x.process_id },
                        principalTable: "costing_lines",
                        principalColumns: new[] { "costing_id", "process_id" },
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_costing_cells_sizes_size_id",
                        column: x => x.size_id,
                        principalTable: "sizes",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.AddCheckConstraint(
                name: "ck_processes_default_rate",
                table: "processes",
                sql: "default_rate_per_second IS NULL OR (default_rate_per_second > 0 AND type = 'Internal')");

            migrationBuilder.CreateIndex(
                name: "IX_costing_cells_size_id",
                table: "costing_cells",
                column: "size_id");

            migrationBuilder.CreateIndex(
                name: "IX_costing_global_change_items_fg_id",
                table: "costing_global_change_items",
                column: "fg_id");

            migrationBuilder.CreateIndex(
                name: "IX_costing_global_change_items_result_costing_id",
                table: "costing_global_change_items",
                column: "result_costing_id");

            migrationBuilder.CreateIndex(
                name: "IX_costing_global_change_items_source_costing_id",
                table: "costing_global_change_items",
                column: "source_costing_id");

            migrationBuilder.CreateIndex(
                name: "IX_costing_global_changes_code",
                table: "costing_global_changes",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_costing_global_changes_customer_id",
                table: "costing_global_changes",
                column: "customer_id");

            migrationBuilder.CreateIndex(
                name: "IX_costing_global_changes_status",
                table: "costing_global_changes",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "IX_costing_lines_process_id",
                table: "costing_lines",
                column: "process_id");

            migrationBuilder.CreateIndex(
                name: "IX_costings_code",
                table: "costings",
                column: "code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_costings_fg_id_version",
                table: "costings",
                columns: new[] { "fg_id", "version" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_costings_global_change_id",
                table: "costings",
                column: "global_change_id");

            migrationBuilder.CreateIndex(
                name: "IX_costings_status",
                table: "costings",
                column: "status");

            migrationBuilder.CreateIndex(
                name: "IX_costings_submitted_by",
                table: "costings",
                column: "submitted_by");

            migrationBuilder.CreateIndex(
                name: "ux_costings_approved_effective",
                table: "costings",
                columns: new[] { "fg_id", "effective_date" },
                unique: true,
                filter: "status = 'Approved'");

            migrationBuilder.CreateIndex(
                name: "ux_costings_open_per_fg",
                table: "costings",
                column: "fg_id",
                unique: true,
                filter: "status IN ('Draft','PendingApproval','Rejected')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "costing_cells");

            migrationBuilder.DropTable(
                name: "costing_global_change_items");

            migrationBuilder.DropTable(
                name: "costing_lines");

            migrationBuilder.DropTable(
                name: "costings");

            migrationBuilder.DropTable(
                name: "costing_global_changes");

            migrationBuilder.DropCheckConstraint(
                name: "ck_processes_default_rate",
                table: "processes");

            migrationBuilder.DropColumn(
                name: "default_rate_per_second",
                table: "processes");
        }
    }
}
