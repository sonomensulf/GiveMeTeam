using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Data.Migrations
{
    /// <inheritdoc />
    public partial class MessagesCursorIndex : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_messages_announcement_created",
                table: "messages");

            migrationBuilder.CreateIndex(
                name: "ix_messages_announcement_id_id",
                table: "messages",
                columns: new[] { "announcement_id", "id" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "ix_messages_announcement_id_id",
                table: "messages");

            migrationBuilder.CreateIndex(
                name: "ix_messages_announcement_created",
                table: "messages",
                columns: new[] { "announcement_id", "created_at" });
        }
    }
}
