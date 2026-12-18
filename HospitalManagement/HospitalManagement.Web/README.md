# Hospital Management Web

Run `dotnet run --project HospitalManagement.Web` from the solution folder with .NET 10. Open http://localhost:5186 and sign in with an existing staff account. Start the desktop app first on a new installation to apply migrations and set up the first administrator.

This local development site reads HospitalDBContext from the desktop App.config. Set the environment variable `ConnectionStrings__HospitalDBContext` to select an initialized test database instead. Changes are shared with the desktop app when both use the same database. Refresh the dashboard to load changes from another session.

The site uses the existing role checks and data managers. It supports patient registration and editing, doctor availability and schedules, appointment booking, rescheduling and status changes, and administrator account management. It uses cancellation and deactivation instead of permanent removal. Potential duplicate patients are blocked for review. The dashboard refreshes today's doctor queues every 15 seconds while visible. Each doctor starts at #001 each local day. The first load assigns tickets in appointment-time order, breaking ties by appointment ID. Later additions take the next unused number. Cancellations leave gaps. Total includes all appointments for the day.

Today's dashboard schedule lists in-progress visits first, then open visits, then finalized visits. Within each group, tickets sort numerically with appointment time breaking ties between doctors. Visits without a visible ticket sort last in their group.

Check in patients on arrival. Check in, Start and Complete save immediately and show a brief notification. Cancelling an appointment or marking a no-show requires confirmation. Go back or press Escape to return without saving. Checked-in patients, walk-ins and legacy Active visits count as waiting. Next up follows the configured serving order. Start a consultation to display its ticket under Now serving. Complete it before starting another consultation for that doctor. Staff can choose a different waiting ticket when needed.

Use synthetic data for evaluation. This HTTP setup is for localhost only. Before clinical deployment, configure HTTPS, review access and auditing, enforce concurrency controls for bookings and edits, and validate session handling. Appointment lists are still filtered locally. Patient directory and booking searches are paged by the server.

## Booking at reception

Choose **New appointment** to search by name, phone or medical record number. Add a birth date to distinguish patients with similar names. Search queries run against SQL Server after a 300 ms pause and return up to ten matches. Use Ctrl+K to focus the search and the arrow keys and Enter to select a result. Verify the name, birth date and record number before confirming.

Use **Register new patient** if there is no match. Cancel returns to the search. **Save & Continue** creates a patient independently of the booking. Cancelling the booking leaves that registration intact. From **Patients**, use **Book appointment** on an existing row or **Save & Book** during registration.

Choose a department or doctor and a date. Suggested start times use 30-minute increments from shift start and omit past and already booked starts. Manual times remain available. Suggestions do not imply a fixed visit duration. Booking checks the start time again when saved.

## Doctor availability

The dashboard and doctor list use local time and update every minute. A shift such as `Mon-Fri 09:00-17:00` includes 09:00 and excludes 17:00. Separate shifts with semicolons. Inactive doctors and doctors with bookings paused are unavailable regardless of schedule. Missing hours count as off duty. Booking checks use the appointment time, so future shifts remain bookable. A scheduled shift does not guarantee a free slot. Conflicting bookings are still checked separately. Refresh after another user changes a schedule.

## Appointment and queue settings

After saving a booking with an assigned ticket, choose **Print token** beside **Done**. Select the printer and paper size in the system dialog. The compact slip shows the ticket, doctor and visit date and time. You can print another copy while the confirmation remains open. If the ticket is issued later, the confirmation explains when and hides the print button.

Administrators can open Settings in either client. The defaults are Hybrid, advance booking enabled, ticket order, separate numbering per doctor and a daily start at 001. Each doctor inherits the hospital mode unless an administrator selects a different mode. Reload to discard unsaved changes or recover from a concurrent edit. The database retains each revision with the administrator ID and UTC time.

- Scheduled only requires a date and time within a shift. Disabling advance bookings limits new slots to today.
- Walk-in only records the current local time and puts the arrival directly into the waiting list. The doctor must be active, accepting patients and on duty. Hybrid offers both paths.
- First come, first served assigns new scheduled tickets at check-in and orders waiting visits by their recorded arrival. Scheduled arrivals first prioritizes checked-in scheduled visits over walk-ins. Ticket order uses ascending ticket numbers. Staff still start each consultation explicitly.
- Hospital-wide numbering shares the sequence across doctors. Doctors retain individual consultations. Existing tickets stay unchanged, including any matching numbers issued before switching to shared numbering. Switch before the first ticket of the day to avoid those duplicates. The first number applies to new sequences only. Numbers reset daily.

Reopen a booking form to pick up changed rules. Both apps validate new bookings and rescheduling against current rules at save time. Existing visits can still check in and finish.

## Appointment records

Both apps check every 15 seconds for Scheduled visits whose local time has passed without check-in. They record NoShow and a System history entry together. There is no grace period. Pending, checked-in, active, walk-in, in-progress and finalized visits are excluded. The dashboard and appointment list update on their next refresh. Administrators can correct a finalized outcome with a reason.

Keep either the web server or desktop app running for continuous checks. At startup processing begins at local midnight. Older unresolved visits remain in Needs Review if both apps were offline across midnight.

Apply migrations through EncounterNotes before running this version. Starting the rebuilt desktop app applies pending migrations. For a standalone web setup run `dotnet ef database update --project HospitalManagement.Data --startup-project HospitalManagement.App` from the solution directory against the intended SQL Express instance.

## Doctor workspace

An administrator links a Doctor account to an active clinician under Accounts. Signing in to the web app with that account opens My visits. Refresh the list to see new check-ins. Start a waiting visit or open an in-progress or completed chart. Past visits includes prior consultations. Check the name, record number and date of birth before writing.

Save draft before leaving a chart or stepping away. Unsaved text is lost on session expiry. Signing requires history, assessment and plan. An amendment creates a new signed revision and requires a reason. The clinical timeline includes the author's drafts for this appointment and the patient's signed notes from this or earlier visits. Expand a revision to see when it was recorded. The Complete visit button appears after signing an in-progress visit today.

Clinical notes are stored separately from editable registration history. The doctor web worklist is scoped to the linked clinician. Existing desktop role permissions are unchanged. Sign-off records the logged-in user and time. Clinical access logging, structured medical data and production deployment controls still need further work.

Both clients default to Today. Upcoming shows unresolved visits after today. Needs Review contains unresolved visits before today, including walk-ins. History lists all finalized outcomes, including cancellations made ahead of the visit date. All includes every status. Dates follow the local calendar. Lists show 25 visits per page after filtering. Patient history includes upcoming appointments so staff can check existing bookings before adding a follow-up.

Use Review (Record outcome on desktop) to confirm completion, cancellation or nonattendance with a reason. Administrators may correct a finalized outcome with a reason. Changes shows the actor, UTC timestamp and previous booking details. The audit trail starts with this migration and cannot reconstruct earlier changes. No records are exported or automatically purged. Patients with appointments cannot be cascade-deleted. Scheduling changes preserve the patient identity.

## Verification

Run `dotnet build HospitalManagement.sln -c Release` and `dotnet test HospitalManagement.Tests -c Release`. For browser verification use a disposable migrated database with synthetic staff accounts. Check anonymous access, administrator sign-in, patient creation and duplicate handling, doctor creation, conflicting bookings, status changes, account creation and sign-out. Verify a Staff user cannot access patient details. Check navigation at narrow widths.
