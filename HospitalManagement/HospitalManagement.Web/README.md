# Hospital Management Web

Run `dotnet run --project HospitalManagement.Web` from the solution folder with .NET 10. Open http://localhost:5186 and sign in with an existing staff account. Start the desktop app first on a new installation to apply migrations and set up the first administrator.

This local development site reads HospitalDBContext from the desktop App.config. Set the environment variable `ConnectionStrings__HospitalDBContext` to select an initialized test database instead. Changes are shared with the desktop app when both use the same database. Refresh the dashboard to load changes from another session.

The site uses the existing role checks and data managers. It supports patient registration and editing, doctor availability and schedules, appointment booking, rescheduling and status changes, and administrator account management. It uses cancellation and deactivation instead of permanent removal. Potential duplicate patients are blocked for review. The dashboard counts visits from today through six days ahead, excluding cancellations and no-shows.

Use synthetic data for evaluation. This HTTP setup is for localhost only. Before clinical deployment, configure HTTPS, review access and auditing, enforce concurrency controls for bookings and edits, and validate session handling. The browser currently loads authorized lists together and filters them locally.

## Doctor availability

The dashboard and doctor list use local time and update every minute. A shift such as `Mon-Fri 09:00-17:00` includes 09:00 and excludes 17:00. Separate shifts with semicolons. Inactive doctors and doctors with bookings paused are unavailable regardless of schedule. Missing hours count as off duty. Booking checks use the appointment time, so future shifts remain bookable. A scheduled shift does not guarantee a free slot. Conflicting bookings are still checked separately. Refresh after another user changes a schedule.

## Appointment records

Apply the AppointmentHistory migration before running this version. Starting the rebuilt desktop app applies pending migrations. For a standalone web setup run `dotnet ef database update --project HospitalManagement.Data --startup-project HospitalManagement.App` from the solution directory against the intended SQL Express instance.

Both clients default to Today. Upcoming shows unresolved visits after today. Needs Review contains unresolved visits before today, including walk-ins. History lists all finalized outcomes, including cancellations made ahead of the visit date. All includes every status. Dates follow the local calendar. Lists show 25 visits per page after filtering. Patient history includes upcoming appointments so staff can check existing bookings before adding a follow-up.

Use Review (Record outcome on desktop) to confirm completion, cancellation or nonattendance with a reason. Administrators may correct a finalized outcome with a reason. Changes shows the actor, UTC timestamp and previous booking details. The audit trail starts with this migration and cannot reconstruct earlier changes. No records are exported or automatically purged. Patients with appointments cannot be cascade-deleted. Scheduling changes preserve the patient identity.

## Verification

Run `dotnet build HospitalManagement.sln -c Release` and `dotnet test HospitalManagement.Tests -c Release`. For browser verification use a disposable migrated database with synthetic staff accounts. Check anonymous access, administrator sign-in, patient creation and duplicate handling, doctor creation, conflicting bookings, status changes, account creation and sign-out. Verify a Staff user cannot access patient details. Check navigation at narrow widths.
