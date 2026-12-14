using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace HospitalManagement.Data.Migrations
{
    /// <inheritdoc />
    public partial class SeedDemoDoctors : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "Doctors",
                columns: new[] { "Id", "Address", "DoctorName", "Email", "PhoneNumber", "Specialization" },
                values: new object[,]
                {
                    { -1003, "Demo Clinic, Training Wing", "[DEMO] Dr. Mia", "mia.test@example.invalid", "+1-555-0103", "Pediatrics" },
                    { -1002, "Demo Clinic, Training Wing", "[DEMO] Dr. Noah", "noah.sample@example.invalid", "+1-555-0102", "Cardiology" },
                    { -1001, "Demo Clinic, Training Wing", "[DEMO] Dr. Ava", "ava.demo@example.invalid", "+1-555-0101", "General Medicine" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Doctors",
                keyColumn: "Id",
                keyValue: -1003);

            migrationBuilder.DeleteData(
                table: "Doctors",
                keyColumn: "Id",
                keyValue: -1002);

            migrationBuilder.DeleteData(
                table: "Doctors",
                keyColumn: "Id",
                keyValue: -1001);
        }
    }
}
