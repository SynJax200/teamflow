using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using TeamFlow.Infrastructure.Persistence;

#nullable disable

namespace TeamFlow.Infrastructure.Persistence.Migrations;

[Microsoft.EntityFrameworkCore.Infrastructure.DbContextAttribute(typeof(TeamFlowDbContext))]
[Migration("20261127010000_EmailOutbox")]
public sealed class EmailOutbox : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(
            name: "OutboxEmails",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uuid", nullable: false),
                ToEmail = table.Column<string>(type: "character varying(256)", maxLength: 256, nullable: false),
                Subject = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                Body = table.Column<string>(type: "character varying(100000)", maxLength: 100000, nullable: false),
                Status = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                AttemptCount = table.Column<int>(type: "integer", nullable: false),
                LastError = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                CreatedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                NextAttemptAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: false),
                ProcessingStartedAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                SentAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                RowVersion = table.Column<Guid>(type: "uuid", nullable: false)
            },
            constraints: table =>
            {
                table.PrimaryKey("PK_OutboxEmails", x => x.Id);
                table.CheckConstraint("CK_OutboxEmails_AttemptCount", "\"AttemptCount\" >= 0");
            });

        migrationBuilder.CreateIndex(
            name: "IX_OutboxEmails_Status_NextAttemptAt_CreatedAt",
            table: "OutboxEmails",
            columns: ["Status", "NextAttemptAt", "CreatedAt"]);
    }

    protected override void Down(MigrationBuilder migrationBuilder) =>
        migrationBuilder.DropTable(name: "OutboxEmails");
}
