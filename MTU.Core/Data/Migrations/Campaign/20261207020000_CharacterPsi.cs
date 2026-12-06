using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MTU.Core.Data.Migrations.Campaign
{
    /// <inheritdoc />
    public partial class CharacterPsi : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // PSI is optional, so existing characters simply have none.
            migrationBuilder.AddColumn<int>(
                name: "Psi",
                table: "Characters",
                type: "INTEGER",
                nullable: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(name: "Psi", table: "Characters");
        }
    }
}
