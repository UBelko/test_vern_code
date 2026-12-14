using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DataAccessLayer.Migrations
{
    public partial class BookingReplay : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "request_hash",
                table: "enrollments",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "requested_seats",
                table: "enrollments",
                type: "integer",
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_enrollments_user_id_request_hash",
                table: "enrollments",
                columns: new[] { "user_id", "request_hash" },
                unique: true,
                filter: "request_hash IS NOT NULL");
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_enrollments_user_id_request_hash",
                table: "enrollments");

            migrationBuilder.DropColumn(
                name: "request_hash",
                table: "enrollments");

            migrationBuilder.DropColumn(
                name: "requested_seats",
                table: "enrollments");
        }
    }
}
