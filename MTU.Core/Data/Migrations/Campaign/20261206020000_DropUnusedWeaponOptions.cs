using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MTU.Core.Data.Migrations.Campaign
{
    /// <inheritdoc />
    public partial class DropUnusedWeaponOptions : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Targeting System, FOF and Ballistic Tracking Lenses are no longer weapon options.
            // Whatever was ticked is discarded: none of them changed an attack.
            migrationBuilder.DropColumn(name: "TargetingSystem", table: "CharacterEquipment");
            migrationBuilder.DropColumn(name: "Fof", table: "CharacterEquipment");
            migrationBuilder.DropColumn(
                name: "BallisticTrackingLenses",
                table: "CharacterEquipment"
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // The columns come back unticked.
            migrationBuilder.AddColumn<bool>(
                name: "TargetingSystem",
                table: "CharacterEquipment",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );
            migrationBuilder.AddColumn<bool>(
                name: "Fof",
                table: "CharacterEquipment",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );
            migrationBuilder.AddColumn<bool>(
                name: "BallisticTrackingLenses",
                table: "CharacterEquipment",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );
        }
    }
}
