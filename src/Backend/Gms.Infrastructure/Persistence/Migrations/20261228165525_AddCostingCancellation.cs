using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Gms.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddCostingCancellation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "cancelled_at",
                table: "costings",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<Guid>(
                name: "cancelled_by",
                table: "costings",
                type: "uuid",
                nullable: true);

            // Baris yang sudah dibatalkan sebelumnya: decided_* berisi pelaku pembatalan (approval asli hanya di audit log).
            migrationBuilder.Sql(
                "UPDATE costings SET cancelled_by = decided_by, cancelled_at = decided_at, decided_by = NULL, decided_at = NULL " +
                "WHERE status = 'Cancelled';");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "UPDATE costings SET decided_by = cancelled_by, decided_at = cancelled_at WHERE status = 'Cancelled';");

            migrationBuilder.DropColumn(
                name: "cancelled_at",
                table: "costings");

            migrationBuilder.DropColumn(
                name: "cancelled_by",
                table: "costings");
        }
    }
}
