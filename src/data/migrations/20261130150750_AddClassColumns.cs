using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PulseGym.src.data.migrations
{
    /// <inheritdoc />
    public partial class AddClassColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "booked_count",
                table: "classes",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);

            migrationBuilder.AddColumn<string>(
                name: "status",
                table: "bookings",
                type: "TEXT",
                nullable: false,
                defaultValue: "");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "booked_count",
                table: "classes");

            migrationBuilder.DropColumn(
                name: "status",
                table: "bookings");
        }
    }
}
