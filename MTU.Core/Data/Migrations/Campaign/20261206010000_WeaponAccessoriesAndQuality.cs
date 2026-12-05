using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MTU.Core.Data.Migrations.Campaign
{
    /// <inheritdoc />
    public partial class WeaponAccessoriesAndQuality : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<bool>(
                name: "BallisticTrackingLenses",
                table: "CharacterEquipment",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );
            migrationBuilder.AddColumn<bool>(
                name: "Bipod",
                table: "CharacterEquipment",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );
            migrationBuilder.AddColumn<bool>(
                name: "Gyrostabiliser",
                table: "CharacterEquipment",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );
            migrationBuilder.AddColumn<bool>(
                name: "GyrostabiliserRig",
                table: "CharacterEquipment",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );
            migrationBuilder.AddColumn<bool>(
                name: "ShoulderStock",
                table: "CharacterEquipment",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );
            migrationBuilder.AddColumn<bool>(
                name: "Accurate",
                table: "CharacterEquipment",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );
            migrationBuilder.AddColumn<bool>(
                name: "Deadly",
                table: "CharacterEquipment",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );
            migrationBuilder.AddColumn<bool>(
                name: "LongRange",
                table: "CharacterEquipment",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );
            migrationBuilder.AddColumn<bool>(
                name: "Improvised",
                table: "CharacterEquipment",
                type: "INTEGER",
                nullable: false,
                defaultValue: false
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "BallisticTrackingLenses",
                table: "CharacterEquipment"
            );
            migrationBuilder.DropColumn(name: "Bipod", table: "CharacterEquipment");
            migrationBuilder.DropColumn(name: "Gyrostabiliser", table: "CharacterEquipment");
            migrationBuilder.DropColumn(name: "GyrostabiliserRig", table: "CharacterEquipment");
            migrationBuilder.DropColumn(name: "ShoulderStock", table: "CharacterEquipment");
            migrationBuilder.DropColumn(name: "Accurate", table: "CharacterEquipment");
            migrationBuilder.DropColumn(name: "Deadly", table: "CharacterEquipment");
            migrationBuilder.DropColumn(name: "LongRange", table: "CharacterEquipment");
            migrationBuilder.DropColumn(name: "Improvised", table: "CharacterEquipment");
        }
    }
}
