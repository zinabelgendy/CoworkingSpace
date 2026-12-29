using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace CoWorkingSpace.Api.Migrations
{
    /// <inheritdoc />
    public partial class VisitorApp : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "AppBookings",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PublicId = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: false),
                    VisitorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    WorkspaceId = table.Column<int>(type: "int", nullable: false),
                    SpaceListingId = table.Column<int>(type: "int", nullable: false),
                    WorkspaceName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    SpaceName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    SpaceKind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    People = table.Column<int>(type: "int", nullable: false),
                    ContactName = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                    ContactPhone = table.Column<string>(type: "nvarchar(11)", maxLength: 11, nullable: false),
                    BookedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppBookings", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Listings",
                columns: table => new
                {
                    WorkspaceId = table.Column<int>(type: "int", nullable: false),
                    PublicId = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: false),
                    IsPublished = table.Column<bool>(type: "bit", nullable: false),
                    IsPopular = table.Column<bool>(type: "bit", nullable: false),
                    AreaId = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Latitude = table.Column<double>(type: "float", nullable: false),
                    Longitude = table.Column<double>(type: "float", nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    Amenities = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    HouseRules = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    About_Ar = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    About_En = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Address_Ar = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Address_En = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Landmark_Ar = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Landmark_En = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Listings", x => x.WorkspaceId);
                    table.ForeignKey(
                        name: "FK_Listings_Workspaces_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "Workspaces",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "LoginCodes",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(11)", maxLength: 11, nullable: false),
                    CodeHash = table.Column<byte[]>(type: "varbinary(32)", maxLength: 32, nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    WrongTries = table.Column<int>(type: "int", nullable: false),
                    BlockedUntil = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    UsedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_LoginCodes", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "SearchAreas",
                columns: table => new
                {
                    Id = table.Column<string>(type: "nvarchar(60)", maxLength: 60, nullable: false),
                    Latitude = table.Column<double>(type: "float", nullable: false),
                    Longitude = table.Column<double>(type: "float", nullable: false),
                    IsLandmark = table.Column<bool>(type: "bit", nullable: false),
                    Name_Ar = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    Name_En = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SearchAreas", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "Visitors",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Phone = table.Column<string>(type: "nvarchar(11)", maxLength: 11, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    WantsReminders = table.Column<bool>(type: "bit", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Visitors", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "AppBookingDays",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    AppBookingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    BookingId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Price = table.Column<int>(type: "int", nullable: false),
                    CancelledAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_AppBookingDays", x => x.Id);
                    table.ForeignKey(
                        name: "FK_AppBookingDays_AppBookings_AppBookingId",
                        column: x => x.AppBookingId,
                        principalTable: "AppBookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "VisitorMessages",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    AppBookingId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    Kind = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    SentAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ReadAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VisitorMessages", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VisitorMessages_AppBookings_AppBookingId",
                        column: x => x.AppBookingId,
                        principalTable: "AppBookings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SavedWorkspaces",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    VisitorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    WorkspaceId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SavedWorkspaces", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SavedWorkspaces_Listings_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "Listings",
                        principalColumn: "WorkspaceId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "SpaceListings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    WorkspaceId = table.Column<int>(type: "int", nullable: false),
                    PublicId = table.Column<string>(type: "nvarchar(12)", maxLength: 12, nullable: false),
                    Type = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: true),
                    Kind = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    Position = table.Column<int>(type: "int", nullable: false),
                    HourlyPrice = table.Column<int>(type: "int", nullable: true),
                    PeopleIncluded = table.Column<int>(type: "int", nullable: true),
                    EveryPeople = table.Column<int>(type: "int", nullable: false),
                    ExtraHourlyPrice = table.Column<int>(type: "int", nullable: false),
                    MonthlyPrice = table.Column<int>(type: "int", nullable: true),
                    SquareMeters = table.Column<int>(type: "int", nullable: true),
                    Amenities = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_SpaceListings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_SpaceListings_Listings_WorkspaceId",
                        column: x => x.WorkspaceId,
                        principalTable: "Listings",
                        principalColumn: "WorkspaceId",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "VisitorSessions",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    TokenHash = table.Column<byte[]>(type: "varbinary(32)", maxLength: 32, nullable: false),
                    VisitorId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    LastSeenAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_VisitorSessions", x => x.Id);
                    table.ForeignKey(
                        name: "FK_VisitorSessions_Visitors_VisitorId",
                        column: x => x.VisitorId,
                        principalTable: "Visitors",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.SetNull);
                });

            migrationBuilder.CreateTable(
                name: "Holds",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SessionId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    SpaceListingId = table.Column<int>(type: "int", nullable: false),
                    People = table.Column<int>(type: "int", nullable: false),
                    Price = table.Column<int>(type: "int", nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    ExpiresAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_Holds", x => x.Id);
                    table.ForeignKey(
                        name: "FK_Holds_SpaceListings_SpaceListingId",
                        column: x => x.SpaceListingId,
                        principalTable: "SpaceListings",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "HoldTimes",
                columns: table => new
                {
                    Id = table.Column<long>(type: "bigint", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    HoldId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    Units = table.Column<string>(type: "nvarchar(max)", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_HoldTimes", x => x.Id);
                    table.ForeignKey(
                        name: "FK_HoldTimes_Holds_HoldId",
                        column: x => x.HoldId,
                        principalTable: "Holds",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_AppBookingDays_AppBookingId",
                table: "AppBookingDays",
                column: "AppBookingId");

            migrationBuilder.CreateIndex(
                name: "IX_AppBookingDays_BookingId",
                table: "AppBookingDays",
                column: "BookingId");

            migrationBuilder.CreateIndex(
                name: "IX_AppBookings_ContactPhone",
                table: "AppBookings",
                column: "ContactPhone");

            migrationBuilder.CreateIndex(
                name: "IX_AppBookings_PublicId",
                table: "AppBookings",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_AppBookings_SessionId",
                table: "AppBookings",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_AppBookings_VisitorId",
                table: "AppBookings",
                column: "VisitorId");

            migrationBuilder.CreateIndex(
                name: "IX_Holds_ExpiresAt",
                table: "Holds",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_Holds_SessionId",
                table: "Holds",
                column: "SessionId");

            migrationBuilder.CreateIndex(
                name: "IX_Holds_SpaceListingId_ExpiresAt",
                table: "Holds",
                columns: new[] { "SpaceListingId", "ExpiresAt" });

            migrationBuilder.CreateIndex(
                name: "IX_HoldTimes_HoldId",
                table: "HoldTimes",
                column: "HoldId");

            migrationBuilder.CreateIndex(
                name: "IX_Listings_PublicId",
                table: "Listings",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_LoginCodes_Phone_SentAt",
                table: "LoginCodes",
                columns: new[] { "Phone", "SentAt" });

            migrationBuilder.CreateIndex(
                name: "IX_LoginCodes_SentAt",
                table: "LoginCodes",
                column: "SentAt");

            migrationBuilder.CreateIndex(
                name: "IX_SavedWorkspaces_SessionId_WorkspaceId",
                table: "SavedWorkspaces",
                columns: new[] { "SessionId", "WorkspaceId" },
                unique: true,
                filter: "[SessionId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SavedWorkspaces_VisitorId_WorkspaceId",
                table: "SavedWorkspaces",
                columns: new[] { "VisitorId", "WorkspaceId" },
                unique: true,
                filter: "[VisitorId] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_SavedWorkspaces_WorkspaceId",
                table: "SavedWorkspaces",
                column: "WorkspaceId");

            migrationBuilder.CreateIndex(
                name: "IX_SpaceListings_PublicId",
                table: "SpaceListings",
                column: "PublicId",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_SpaceListings_WorkspaceId_Type_Name",
                table: "SpaceListings",
                columns: new[] { "WorkspaceId", "Type", "Name" },
                unique: true,
                filter: "[Name] IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_VisitorMessages_AppBookingId_Kind_StartsAt",
                table: "VisitorMessages",
                columns: new[] { "AppBookingId", "Kind", "StartsAt" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_Visitors_Phone",
                table: "Visitors",
                column: "Phone",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VisitorSessions_ExpiresAt",
                table: "VisitorSessions",
                column: "ExpiresAt");

            migrationBuilder.CreateIndex(
                name: "IX_VisitorSessions_TokenHash",
                table: "VisitorSessions",
                column: "TokenHash",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_VisitorSessions_VisitorId",
                table: "VisitorSessions",
                column: "VisitorId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "AppBookingDays");

            migrationBuilder.DropTable(
                name: "HoldTimes");

            migrationBuilder.DropTable(
                name: "LoginCodes");

            migrationBuilder.DropTable(
                name: "SavedWorkspaces");

            migrationBuilder.DropTable(
                name: "SearchAreas");

            migrationBuilder.DropTable(
                name: "VisitorMessages");

            migrationBuilder.DropTable(
                name: "VisitorSessions");

            migrationBuilder.DropTable(
                name: "Holds");

            migrationBuilder.DropTable(
                name: "AppBookings");

            migrationBuilder.DropTable(
                name: "Visitors");

            migrationBuilder.DropTable(
                name: "SpaceListings");

            migrationBuilder.DropTable(
                name: "Listings");
        }
    }
}
