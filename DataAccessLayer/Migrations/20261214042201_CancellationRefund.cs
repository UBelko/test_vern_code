using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace DataAccessLayer.Migrations
{
    public partial class CancellationRefund : Migration
    {
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<int>(
                name: "refunded_visits",
                table: "enrollments",
                type: "integer",
                nullable: true);

            // решение: для старых отмен реконструируем ответ по доступным данным без изменения баланса.
            migrationBuilder.Sql("""
                UPDATE enrollments e
                SET refunded_visits = CASE WHEN c.is_cancelled OR c.starts_at - e.cancelled_at >= interval '2 hours'
                    THEN e.seats ELSE 0 END
                FROM classes c
                WHERE e.class_id = c.id AND e.status = 'cancelled'
                """);
        }

        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "refunded_visits",
                table: "enrollments");
        }
    }
}
