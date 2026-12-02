using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace MTU.Core.Data.Migrations.CoreData
{
    /// <inheritdoc />
    public partial class CoreDataBaseline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Animals",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Description = table.Column<string>(type: "TEXT", nullable: false),
                    Speed = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 6),
                    TokenImage = table.Column<byte[]>(type: "BLOB", nullable: true),
                    Hits = table.Column<int>(type: "INTEGER", nullable: false),
                    AnimalType = table.Column<string>(type: "TEXT", nullable: false),
                    Behaviour = table.Column<string>(type: "TEXT", nullable: false),
                    Traits = table.Column<string>(type: "TEXT", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Animals", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "CoverProtections",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(
                        type: "TEXT",
                        maxLength: 120,
                        nullable: false,
                        collation: "NOCASE"
                    ),
                    Protection = table.Column<int>(type: "INTEGER", nullable: false),
                    Hits = table.Column<int>(type: "INTEGER", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CoverProtections", x => x.Id);
                    table.CheckConstraint("CK_CoverProtections_Hits", "Hits > 0");
                    table.CheckConstraint("CK_CoverProtections_Protection", "Protection >= 0");
                }
            );

            migrationBuilder.CreateTable(
                name: "Equipment",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Kind = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Protection = table.Column<int>(type: "INTEGER", nullable: false),
                    ProtectionL = table.Column<int>(type: "INTEGER", nullable: true),
                    ProtectionE = table.Column<int>(type: "INTEGER", nullable: true),
                    ProtectionP = table.Column<int>(type: "INTEGER", nullable: true),
                    ProtectionK = table.Column<int>(type: "INTEGER", nullable: true),
                    Tl = table.Column<int>(type: "INTEGER", nullable: false),
                    Rad = table.Column<int>(type: "INTEGER", nullable: false),
                    Kg = table.Column<decimal>(type: "TEXT", nullable: false),
                    Cost = table.Column<decimal>(type: "TEXT", nullable: false),
                    RequiredSkill = table.Column<string>(type: "TEXT", nullable: true),
                    Range = table.Column<double>(type: "REAL", nullable: false),
                    Damage = table.Column<string>(type: "TEXT", nullable: false),
                    Magazine = table.Column<string>(type: "TEXT", nullable: false),
                    MagCost = table.Column<decimal>(type: "TEXT", nullable: false),
                    Traits = table.Column<string>(type: "TEXT", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Equipment", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "AnimalAttacks",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    AnimalId = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Damage = table.Column<string>(type: "TEXT", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnimalAttacks", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AnimalAttacks_Animals_AnimalId",
                        column: x => x.AnimalId,
                        principalTable: "Animals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "AnimalInjuryTolerances",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    AnimalId = table.Column<int>(type: "INTEGER", nullable: false),
                    Sequence = table.Column<int>(type: "INTEGER", nullable: false),
                    Tolerance = table.Column<int>(type: "INTEGER", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnimalInjuryTolerances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AnimalInjuryTolerances_Animals_AnimalId",
                        column: x => x.AnimalId,
                        principalTable: "Animals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "AnimalSkills",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    AnimalId = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    Level = table.Column<int>(type: "INTEGER", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AnimalSkills", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AnimalSkills_Animals_AnimalId",
                        column: x => x.AnimalId,
                        principalTable: "Animals",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.InsertData(
                table: "CoverProtections",
                columns: new[] { "Id", "Hits", "Name", "Protection" },
                values: new object[,]
                {
                    { 1, 1, "Vegetation", 2 },
                    { 2, 8, "Tree Trunk", 6 },
                    { 3, 24, "Stone Wall", 8 },
                    { 4, 50, "Civilian Vehicle", 10 },
                    { 5, 150, "Armoured Vehicle", 15 },
                    { 6, 250, "Fortifications", 20 },
                    { 7, 4, "Small Kitchen Appliance", 0 },
                    { 8, 6, "Personal Computer", 0 },
                    { 9, 8, "Wooden Chair", 2 },
                    { 10, 12, "Bar Table", 2 },
                    { 11, 6, "Wooden Door", 1 },
                    { 12, 8, "Reinforced Wooden Door", 2 },
                    { 13, 8, "Wooden Fence", 1 },
                    { 14, 5, "Plastic Door", 2 },
                    { 15, 16, "Brick Wall", 4 },
                    { 16, 24, "Concrete Wall", 8 },
                    { 17, 28, "Reinforced Concrete Wall", 10 },
                    { 18, 40, "Small Boulder", 10 },
                    { 19, 60, "Large Boulder", 10 },
                    { 20, 50, "Steel Hatch", 8 },
                    { 21, 150, "Steel Blast Door", 12 },
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_AnimalAttacks_AnimalId",
                table: "AnimalAttacks",
                column: "AnimalId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_AnimalInjuryTolerances_AnimalId_Sequence",
                table: "AnimalInjuryTolerances",
                columns: new[] { "AnimalId", "Sequence" }
            );

            migrationBuilder.CreateIndex(name: "IX_Animals_Name", table: "Animals", column: "Name");

            migrationBuilder.CreateIndex(
                name: "IX_AnimalSkills_AnimalId_Name",
                table: "AnimalSkills",
                columns: new[] { "AnimalId", "Name" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_CoverProtections_Name",
                table: "CoverProtections",
                column: "Name",
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_Equipment_Kind_Name_Tl",
                table: "Equipment",
                columns: new[] { "Kind", "Name", "Tl" },
                unique: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "AnimalAttacks");

            migrationBuilder.DropTable(name: "AnimalInjuryTolerances");

            migrationBuilder.DropTable(name: "AnimalSkills");

            migrationBuilder.DropTable(name: "CoverProtections");

            migrationBuilder.DropTable(name: "Equipment");

            migrationBuilder.DropTable(name: "Animals");
        }
    }
}
