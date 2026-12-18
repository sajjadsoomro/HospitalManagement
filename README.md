# Hospital Management

An outpatient workflow for Windows and the web. Reception staff register patients, book visits and manage daily queues. Doctors use a dedicated web workspace to review patient history and document consultations. Both clients use the same SQL Server database.

**Local evaluation only.** All screenshots use fictional records from a disposable database. Use synthetic data when evaluating the application.

## Reception dashboard

The dashboard shows today's appointments, waiting patients, active consultations and completed visits. **Now serving** pairs each doctor with the current token. The schedule puts active visits first and finalized visits last.

![Reception dashboard showing daily counts, current tokens and appointments](HospitalManagement/docs/images/dashboard.png)

## From arrival to consultation

1. **Find the patient.** Search by name, phone or medical record number. Add date of birth to narrow the results. Register a new patient inside the booking dialog if needed.
2. **Book or issue a token.** Administrators can choose scheduled, walk-in or hybrid booking, with exceptions for individual doctors. Walk-ins enter the waiting list immediately.
3. **Check in and call the patient.** Print an issued token from the confirmation window. Scheduled visits that pass their start time without a check-in are automatically marked as no-shows while either app runs.
4. **Document the visit.** Doctors can save a draft, sign a note and record a reason for later amendments. Earlier versions remain available.

![Patient search inside the booking dialog](HospitalManagement/docs/images/booking.png)

## Doctor workspace

As an administrator, open **Accounts** and link a **Doctor** account to an active clinician. Sign in with that account in the web app. **My visits** lists that clinician's patients. Start a waiting visit or open an existing chart. Search **Past visits** to return to an earlier consultation.

![Doctor worklist with patient status and visit actions](HospitalManagement/docs/images/doctor-visits.png)

The chart places history, findings, assessment and follow-up alongside the clinical timeline. Save a draft before leaving the screen. Signing records the author and time. An amendment keeps the previous signed text.

![Consultation note with signed revisions and patient history](HospitalManagement/docs/images/doctor-chart.png)

## Run locally

Use Windows, the .NET 10 SDK and SQL Server Express. Check the HospitalDBContext connection in the desktop App.config before starting. The desktop app applies pending EF Core migrations at startup. Use a disposable database for evaluation.

From the repository root, run these commands in PowerShell.

```powershell
Set-Location HospitalManagement
dotnet restore HospitalManagement.sln
dotnet build HospitalManagement.sln
dotnet test HospitalManagement.Tests --no-build
dotnet run --project HospitalManagement.App
```

On first launch, create the administrator account. In a second terminal, start the web server from the repository root.

```powershell
dotnet run --project HospitalManagement/HospitalManagement.Web
```

Open [the local web app](http://localhost:5186/) and keep the server running. See the [web guide](HospitalManagement/HospitalManagement.Web/README.md) for queue settings, migrations and sign-in behavior.

## Development priorities

The following are proposed additions. The [roadmap](HospitalManagement/ROADMAP.md) covers the wider project.

| Priority | Workflow | Reference |
| --- | --- | --- |
| 1 | Show active conditions, allergies and current medicines together. Add structured vital signs and trends across visits. | [Bahmni clinical services](https://www.bahmni.org/clinical-services/) |
| 2 | Track test orders from request to results, clinician review and patient follow-up. | [OpenMRS product overview](https://openmrs.org/product/) |
| 3 | Let patients send follow-up questions to a staffed inbox with clear ownership. | [OpenEMR patient portal chat](https://www.open-emr.org/wiki/index.php/Patient_Portal_Chat) |

Before any clinical deployment, review access policies, chart-read auditing, transport security, backups, recovery and local requirements. The web app is configured for localhost. The doctor workspace is web-only.
