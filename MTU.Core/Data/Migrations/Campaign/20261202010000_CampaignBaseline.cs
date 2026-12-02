using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MTU.Core.Data.Migrations.Campaign
{
    /// <inheritdoc />
    public partial class CampaignBaseline : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "Campaigns",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Day = table.Column<int>(type: "INTEGER", nullable: false),
                    Year = table.Column<int>(type: "INTEGER", nullable: false),
                    LocationSectorId = table.Column<int>(type: "INTEGER", nullable: true),
                    LocationHex = table.Column<string>(type: "TEXT", nullable: true),
                    IsActive = table.Column<bool>(type: "INTEGER", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Campaigns", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "TradeMarkets",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SectorId = table.Column<int>(type: "INTEGER", nullable: false),
                    Hex = table.Column<string>(type: "TEXT", nullable: false),
                    Mode = table.Column<string>(type: "TEXT", nullable: false),
                    ResultJson = table.Column<string>(type: "TEXT", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TradeMarkets", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "TransportMarkets",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SectorId = table.Column<int>(type: "INTEGER", nullable: false),
                    Hex = table.Column<string>(type: "TEXT", nullable: false),
                    Kind = table.Column<string>(type: "TEXT", nullable: false),
                    ResultJson = table.Column<string>(type: "TEXT", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_TransportMarkets", x => x.Id);
                }
            );

            migrationBuilder.CreateTable(
                name: "Characters",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    Description = table.Column<string>(type: "TEXT", nullable: false),
                    IsNpc = table.Column<bool>(type: "INTEGER", nullable: false),
                    CampaignId = table.Column<int>(type: "INTEGER", nullable: false),
                    PlayerName = table.Column<string>(type: "TEXT", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Race = table.Column<string>(type: "TEXT", nullable: false),
                    Upp = table.Column<string>(type: "TEXT", nullable: false),
                    Birthday = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 1),
                    NaturalDr = table.Column<int>(type: "INTEGER", nullable: false),
                    Speed = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 6),
                    VisualDistance = table.Column<int>(type: "INTEGER", nullable: false),
                    TokenImage = table.Column<byte[]>(type: "BLOB", nullable: true),
                    Inactive = table.Column<bool>(type: "INTEGER", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Characters", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Characters_Campaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "Campaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "Scenes",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CampaignId = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Image = table.Column<byte[]>(type: "BLOB", nullable: false),
                    ContentType = table.Column<string>(type: "TEXT", nullable: false),
                    GridSize = table.Column<int>(type: "INTEGER", nullable: false),
                    GridColour = table.Column<string>(type: "TEXT", nullable: false),
                    GridOpacity = table.Column<int>(type: "INTEGER", nullable: false),
                    GridlineWidth = table.Column<double>(type: "REAL", nullable: false),
                    FogState = table.Column<string>(type: "TEXT", nullable: true),
                    FogEnabled = table.Column<bool>(type: "INTEGER", nullable: false),
                    PolygonState = table.Column<string>(type: "TEXT", nullable: true),
                    AmbientVisualDistance = table.Column<int>(type: "INTEGER", nullable: false),
                    EncounterState = table.Column<string>(type: "TEXT", nullable: true),
                    Revision = table.Column<long>(type: "INTEGER", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Scenes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Scenes_Campaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "Campaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "Starships",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CampaignId = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    Classification = table.Column<string>(type: "TEXT", nullable: false),
                    TechLevel = table.Column<int>(type: "INTEGER", nullable: false),
                    Displacement = table.Column<int>(type: "INTEGER", nullable: false),
                    DamageTaken = table.Column<int>(type: "INTEGER", nullable: false),
                    Prototype = table.Column<bool>(type: "INTEGER", nullable: false),
                    PurchaseCost = table.Column<decimal>(type: "TEXT", nullable: false),
                    MaintenanceCost = table.Column<decimal>(type: "TEXT", nullable: false),
                    Crew = table.Column<string>(type: "TEXT", nullable: false),
                    Equipped = table.Column<bool>(type: "INTEGER", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Starships", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Starships_Campaigns_CampaignId",
                        column: x => x.CampaignId,
                        principalTable: "Campaigns",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "CareerTerms",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CharacterId = table.Column<int>(type: "INTEGER", nullable: false),
                    Sequence = table.Column<int>(type: "INTEGER", nullable: false),
                    Service = table.Column<string>(type: "TEXT", nullable: false),
                    SurvivalCheck = table.Column<bool>(type: "INTEGER", nullable: false),
                    AdvancementCheck = table.Column<bool>(type: "INTEGER", nullable: false),
                    CommissionCheck = table.Column<bool>(type: "INTEGER", nullable: false),
                    Notes = table.Column<string>(type: "TEXT", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CareerTerms", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CareerTerms_Characters_CharacterId",
                        column: x => x.CharacterId,
                        principalTable: "Characters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "CharacterEquipment",
                columns: table => new
                {
                    CharacterId = table.Column<int>(type: "INTEGER", nullable: false),
                    EquipmentId = table.Column<int>(type: "INTEGER", nullable: false),
                    XRayOutliningAid = table.Column<bool>(type: "INTEGER", nullable: false),
                    Equipped = table.Column<bool>(type: "INTEGER", nullable: false),
                    Quantity = table.Column<int>(type: "INTEGER", nullable: false, defaultValue: 1),
                    Scope = table.Column<bool>(type: "INTEGER", nullable: false),
                    TargetingSystem = table.Column<bool>(type: "INTEGER", nullable: false),
                    LaserSight = table.Column<bool>(type: "INTEGER", nullable: false),
                    HolographicSight = table.Column<bool>(type: "INTEGER", nullable: false),
                    Fof = table.Column<bool>(type: "INTEGER", nullable: false),
                    Phud = table.Column<bool>(type: "INTEGER", nullable: false),
                    SmartTracker = table.Column<bool>(type: "INTEGER", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey(
                        "PK_CharacterEquipment",
                        x => new { x.CharacterId, x.EquipmentId }
                    );
                    table.ForeignKey(
                        name: "FK_CharacterEquipment_Characters_CharacterId",
                        column: x => x.CharacterId,
                        principalTable: "Characters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "CharacterInjuryTolerances",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CharacterId = table.Column<int>(type: "INTEGER", nullable: false),
                    Sequence = table.Column<int>(type: "INTEGER", nullable: false),
                    Tolerance = table.Column<int>(type: "INTEGER", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CharacterInjuryTolerances", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CharacterInjuryTolerances_Characters_CharacterId",
                        column: x => x.CharacterId,
                        principalTable: "Characters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "CharacterSkills",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    CharacterId = table.Column<int>(type: "INTEGER", nullable: false),
                    Name = table.Column<string>(type: "TEXT", nullable: false, collation: "NOCASE"),
                    Level = table.Column<int>(type: "INTEGER", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CharacterSkills", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CharacterSkills_Characters_CharacterId",
                        column: x => x.CharacterId,
                        principalTable: "Characters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "NPCs",
                columns: table => new
                {
                    CharacterId = table.Column<int>(type: "INTEGER", nullable: false),
                    Type = table.Column<int>(type: "INTEGER", nullable: false),
                    Age = table.Column<int>(type: "INTEGER", nullable: true),
                    Occupation = table.Column<string>(type: "TEXT", nullable: false),
                    Gender = table.Column<string>(type: "TEXT", nullable: false),
                    Quirks1 = table.Column<string>(type: "TEXT", nullable: false),
                    Quirks2 = table.Column<string>(type: "TEXT", nullable: false),
                    SkillLevel = table.Column<int>(type: "INTEGER", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_NPCs", x => x.CharacterId);
                    table.ForeignKey(
                        name: "FK_NPCs_Characters_CharacterId",
                        column: x => x.CharacterId,
                        principalTable: "Characters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "SceneTokens",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    SceneId = table.Column<int>(type: "INTEGER", nullable: false),
                    CharacterId = table.Column<int>(type: "INTEGER", nullable: true),
                    AnimalId = table.Column<int>(type: "INTEGER", nullable: true),
                    Name = table.Column<string>(type: "TEXT", nullable: false),
                    HasCustomName = table.Column<bool>(type: "INTEGER", nullable: false),
                    InstanceNumber = table.Column<int>(type: "INTEGER", nullable: true),
                    IsVisible = table.Column<bool>(
                        type: "INTEGER",
                        nullable: false,
                        defaultValue: true
                    ),
                    Column = table.Column<int>(type: "INTEGER", nullable: true),
                    Row = table.Column<int>(type: "INTEGER", nullable: true),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SceneTokens", x => x.Id);
                    table.CheckConstraint(
                        "CK_SceneTokens_Position",
                        "(\"Column\" IS NULL AND \"Row\" IS NULL) OR (\"Column\" IS NOT NULL AND \"Row\" IS NOT NULL AND \"Column\" >= 0 AND \"Row\" >= 0)"
                    );
                    table.CheckConstraint(
                        "CK_SceneTokens_Subject",
                        "(\"CharacterId\" IS NULL) <> (\"AnimalId\" IS NULL)"
                    );
                    table.ForeignKey(
                        name: "FK_SceneTokens_Characters_CharacterId",
                        column: x => x.CharacterId,
                        principalTable: "Characters",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                    table.ForeignKey(
                        name: "FK_SceneTokens_Scenes_SceneId",
                        column: x => x.SceneId,
                        principalTable: "Scenes",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateTable(
                name: "StarshipSystems",
                columns: table => new
                {
                    Id = table
                        .Column<int>(type: "INTEGER", nullable: false)
                        .Annotation("Sqlite:Autoincrement", true),
                    StarshipId = table.Column<int>(type: "INTEGER", nullable: false),
                    Type = table.Column<int>(type: "INTEGER", nullable: false),
                    Sequence = table.Column<int>(type: "INTEGER", nullable: false),
                    Description = table.Column<string>(type: "TEXT", nullable: false),
                    Displacement = table.Column<decimal>(type: "TEXT", nullable: false),
                    Cost = table.Column<decimal>(type: "TEXT", nullable: false),
                    PowerRequirement = table.Column<decimal>(type: "TEXT", nullable: false),
                    Rating = table.Column<int>(type: "INTEGER", nullable: false),
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_StarshipSystems", x => x.Id);
                    table.ForeignKey(
                        name: "FK_StarshipSystems_Starships_StarshipId",
                        column: x => x.StarshipId,
                        principalTable: "Starships",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade
                    );
                }
            );

            migrationBuilder.CreateIndex(
                name: "IX_Campaigns_IsActive",
                table: "Campaigns",
                column: "IsActive",
                unique: true,
                filter: "\"IsActive\" = 1"
            );

            migrationBuilder.CreateIndex(
                name: "IX_CareerTerms_CharacterId_Sequence",
                table: "CareerTerms",
                columns: new[] { "CharacterId", "Sequence" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_CharacterEquipment_EquipmentId",
                table: "CharacterEquipment",
                column: "EquipmentId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_CharacterInjuryTolerances_CharacterId_Sequence",
                table: "CharacterInjuryTolerances",
                columns: new[] { "CharacterId", "Sequence" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_Characters_CampaignId_Name",
                table: "Characters",
                columns: new[] { "CampaignId", "Name" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_CharacterSkills_CharacterId_Name",
                table: "CharacterSkills",
                columns: new[] { "CharacterId", "Name" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_Scenes_CampaignId",
                table: "Scenes",
                column: "CampaignId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_SceneTokens_AnimalId",
                table: "SceneTokens",
                column: "AnimalId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_SceneTokens_CharacterId",
                table: "SceneTokens",
                column: "CharacterId"
            );

            migrationBuilder.CreateIndex(
                name: "IX_SceneTokens_SceneId_AnimalId_InstanceNumber",
                table: "SceneTokens",
                columns: new[] { "SceneId", "AnimalId", "InstanceNumber" },
                unique: true,
                filter: "\"AnimalId\" IS NOT NULL"
            );

            migrationBuilder.CreateIndex(
                name: "IX_SceneTokens_SceneId_CharacterId",
                table: "SceneTokens",
                columns: new[] { "SceneId", "CharacterId" },
                unique: true,
                filter: "\"InstanceNumber\" IS NULL AND \"CharacterId\" IS NOT NULL"
            );

            migrationBuilder.CreateIndex(
                name: "IX_SceneTokens_SceneId_CharacterId_InstanceNumber",
                table: "SceneTokens",
                columns: new[] { "SceneId", "CharacterId", "InstanceNumber" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_Starships_CampaignId_Equipped",
                table: "Starships",
                column: "CampaignId",
                unique: true,
                filter: "\"Equipped\" = 1"
            );

            migrationBuilder.CreateIndex(
                name: "IX_Starships_CampaignId_Name",
                table: "Starships",
                columns: new[] { "CampaignId", "Name" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_StarshipSystems_StarshipId_Type_Sequence",
                table: "StarshipSystems",
                columns: new[] { "StarshipId", "Type", "Sequence" }
            );

            migrationBuilder.CreateIndex(
                name: "IX_TradeMarkets_SectorId_Hex_Mode",
                table: "TradeMarkets",
                columns: new[] { "SectorId", "Hex", "Mode" },
                unique: true
            );

            migrationBuilder.CreateIndex(
                name: "IX_TransportMarkets_SectorId_Hex_Kind",
                table: "TransportMarkets",
                columns: new[] { "SectorId", "Hex", "Kind" },
                unique: true
            );
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(name: "CareerTerms");

            migrationBuilder.DropTable(name: "CharacterEquipment");

            migrationBuilder.DropTable(name: "CharacterInjuryTolerances");

            migrationBuilder.DropTable(name: "CharacterSkills");

            migrationBuilder.DropTable(name: "NPCs");

            migrationBuilder.DropTable(name: "SceneTokens");

            migrationBuilder.DropTable(name: "StarshipSystems");

            migrationBuilder.DropTable(name: "TradeMarkets");

            migrationBuilder.DropTable(name: "TransportMarkets");

            migrationBuilder.DropTable(name: "Characters");

            migrationBuilder.DropTable(name: "Scenes");

            migrationBuilder.DropTable(name: "Starships");

            migrationBuilder.DropTable(name: "Campaigns");
        }
    }
}
