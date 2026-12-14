using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace HospitalManagement.Data.Migrations
{
    /// <inheritdoc />
    public partial class SeedDemoPatients : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.InsertData(
                table: "Patients",
                columns: new[] { "Id", "Address", "ConsentCapturedUtc", "ConsentToTreatment", "DateOfBirth", "DoctorId", "Email", "EmergencyContactName", "EmergencyContactPhone", "EmergencyContactRelationship", "FirstName", "Gender", "LastName", "MedicalHistory", "MedicalRecordNumber", "PhoneNumber" },
                values: new object[,]
                {
                    { -2003, "Demo Clinic Training Address", new DateTime(2026, 3, 5, 9, 15, 0, 0, DateTimeKind.Utc), true, new DateTime(2012, 11, 21, 0, 0, 0, 0, DateTimeKind.Unspecified), null, "mia.test@example.invalid", "Taylor Test", "+1-555-0293", "Parent", "Mia", 1, "Test", null, "MRN-DEMO-0003", "+1-555-0203" },
                    { -2002, "Demo Clinic Training Address", new DateTime(2026, 2, 10, 11, 30, 0, 0, DateTimeKind.Utc), true, new DateTime(1976, 9, 3, 0, 0, 0, 0, DateTimeKind.Unspecified), null, "noah.sample@example.invalid", "Casey Sample", "+1-555-0292", "Partner", "Noah", 0, "Sample", null, "MRN-DEMO-0002", "+1-555-0202" },
                    { -2001, "Demo Clinic Training Address", new DateTime(2026, 1, 15, 10, 0, 0, 0, DateTimeKind.Utc), true, new DateTime(1988, 4, 12, 0, 0, 0, 0, DateTimeKind.Unspecified), null, "ava.demo@example.invalid", "Jordan Demo", "+1-555-0291", "Sibling", "Ava", 1, "Demo", null, "MRN-DEMO-0001", "+1-555-0201" }
                });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DeleteData(
                table: "Patients",
                keyColumn: "Id",
                keyValue: -2003);

            migrationBuilder.DeleteData(
                table: "Patients",
                keyColumn: "Id",
                keyValue: -2002);

            migrationBuilder.DeleteData(
                table: "Patients",
                keyColumn: "Id",
                keyValue: -2001);
        }
    }
}
