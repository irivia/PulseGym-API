using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PulseGym.src.data.migrations
{
    /// <inheritdoc />
    public partial class AllBookingsColumns : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_bookings_classes_ClassId",
                table: "bookings");

            migrationBuilder.DropForeignKey(
                name: "FK_bookings_members_MemberId",
                table: "bookings");

            migrationBuilder.DropIndex(
                name: "IX_bookings_ClassId",
                table: "bookings");

            migrationBuilder.DropIndex(
                name: "IX_bookings_MemberId",
                table: "bookings");

            migrationBuilder.AddColumn<int>(
                name: "waitlist_position",
                table: "bookings",
                type: "INTEGER",
                nullable: false,
                defaultValue: 0);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "waitlist_position",
                table: "bookings");

            migrationBuilder.CreateIndex(
                name: "IX_bookings_ClassId",
                table: "bookings",
                column: "ClassId");

            migrationBuilder.CreateIndex(
                name: "IX_bookings_MemberId",
                table: "bookings",
                column: "MemberId");

            migrationBuilder.AddForeignKey(
                name: "FK_bookings_classes_ClassId",
                table: "bookings",
                column: "ClassId",
                principalTable: "classes",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);

            migrationBuilder.AddForeignKey(
                name: "FK_bookings_members_MemberId",
                table: "bookings",
                column: "MemberId",
                principalTable: "members",
                principalColumn: "id",
                onDelete: ReferentialAction.Cascade);
        }
    }
}
