using System.Data;
using Bogus;
using Microsoft.Data.SqlClient;

// ── Configuration ────────────────────────────────────────────────────────────
const string ConnectionString =
    "Server=localhost,1434;Database=ClinicManagement;User Id=sa;Password=ClinicMgmt_Dev#2026;Encrypt=True;TrustServerCertificate=True;";

const int TotalPatients        = 5_000_000;
const int TotalDoctors         = 500;
const int BatchSize            = 5_000;
const int AppointmentBatchSize = 50_000;

static void Log(string msg) =>
    Console.WriteLine($"[{DateTime.Now:HH:mm:ss}] {msg}");

// ── Step 0: confirm ───────────────────────────────────────────────────────────
Log("=== ClinicManagement Data Seeder ===");
Log($"Target: {TotalPatients:N0} patients, ~{TotalPatients / 2:N0} appointments, {TotalDoctors} doctors");
Console.Write("Proceed? This will INSERT into the live ClinicDb. (y/n): ");
if (Console.ReadLine()?.Trim().ToLower() != "y")
{
    Log("Aborted.");
    return;
}

await using var conn = new SqlConnection(ConnectionString);
await conn.OpenAsync();

// ── Step 1: Seed doctors ──────────────────────────────────────────────────────
Log($"Seeding {TotalDoctors} doctors...");
var existingDoctors = await ScalarAsync<int>(conn, "SELECT COUNT(*) FROM Doctors");
if (existingDoctors >= TotalDoctors)
{
    Log($"  Already {existingDoctors} doctors, skipping.");
}
else
{
    var specialties = new[]
    {
        "Cardiology", "Neurology", "Orthopedics", "Pediatrics", "Dermatology",
        "Oncology", "Radiology", "Psychiatry", "Gastroenterology", "Endocrinology"
    };

    var faker = new Faker<DoctorRow>()
        .RuleFor(d => d.FirstName, f => f.Name.FirstName())
        .RuleFor(d => d.LastName,  f => f.Name.LastName())
        .RuleFor(d => d.Specialty, f => f.PickRandom(specialties))
        .RuleFor(d => d.IsActive,  _ => true);

    var dt = new DataTable();
    dt.Columns.Add("FirstName",  typeof(string));
    dt.Columns.Add("LastName",   typeof(string));
    dt.Columns.Add("Specialty",  typeof(string));
    dt.Columns.Add("IsActive",   typeof(bool));

    foreach (var d in faker.Generate(TotalDoctors - existingDoctors))
        dt.Rows.Add(d.FirstName, d.LastName, d.Specialty, d.IsActive);

    await BulkInsertAsync(conn, "Doctors", dt);
    Log("  Doctors done.");
}

var doctorIds = await LoadIdsAsync(conn, "SELECT Id FROM Doctors");
Log($"  Loaded {doctorIds.Count} doctor IDs.");

// ── Step 2: Seed patients ─────────────────────────────────────────────────────
var existingPatients = await ScalarAsync<int>(conn, "SELECT COUNT(*) FROM Patients");
int patientsToInsert = TotalPatients - existingPatients;
Log($"Existing patients: {existingPatients:N0} — inserting {patientsToInsert:N0} more...");

if (patientsToInsert > 0)
{
    var faker = new Faker<PatientRow>()
        .RuleFor(p => p.FirstName,   f => f.Name.FirstName())
        .RuleFor(p => p.LastName,    f => f.Name.LastName())
        .RuleFor(p => p.DateOfBirth, f => f.Date.Past(60, DateTime.Today.AddYears(-18)))
        .RuleFor(p => p.Email,       (f, p) => $"{p.FirstName.ToLower()}.{p.LastName.ToLower()}.{Guid.NewGuid():N}@clinic.dev")
        .RuleFor(p => p.Phone,       f => f.Phone.PhoneNumber("##########"))
        .RuleFor(p => p.IsActive,    f => f.Random.Bool(0.95f))
        .RuleFor(p => p.CreatedAt,   f => f.Date.Past(3).ToUniversalTime());

    var dt = BuildPatientTable();
    int inserted = 0;

    while (inserted < patientsToInsert)
    {
        int take = Math.Min(BatchSize, patientsToInsert - inserted);
        dt.Rows.Clear();
        foreach (var p in faker.Generate(take))
            dt.Rows.Add(p.FirstName, p.LastName, p.DateOfBirth, p.Email, p.Phone, p.IsActive, p.CreatedAt);

        await BulkInsertAsync(conn, "Patients", dt);
        inserted += take;

        if (inserted % 500_000 == 0 || inserted == patientsToInsert)
            Log($"  Patients: {inserted + existingPatients:N0} / {TotalPatients:N0}");
    }

    Log("Patients done.");
}

// ── Step 3: Seed appointments ─────────────────────────────────────────────────
var existingAppts = await ScalarAsync<int>(conn, "SELECT COUNT(*) FROM Appointments");
int targetAppts   = TotalPatients / 2;
int apptsToInsert = targetAppts - existingAppts;
Log($"Existing appointments: {existingAppts:N0} — inserting {apptsToInsert:N0} more...");

if (apptsToInsert > 0)
{
    Log("Loading patient ID sample for FK pool...");
    var patientIds = await LoadIdsAsync(conn,
        $"SELECT TOP 500000 Id FROM Patients ORDER BY NEWID()");
    Log($"  FK pool: {patientIds.Count:N0} patient IDs, {doctorIds.Count} doctor IDs.");

    var statusValues = new[] { 1, 2, 3, 4 };
    var faker = new Faker<AppointmentRow>()
        .RuleFor(a => a.PatientId,          f => f.PickRandom(patientIds))
        .RuleFor(a => a.DoctorId,           f => f.PickRandom(doctorIds))
        .RuleFor(a => a.ScheduledAt,        f => f.Date.Between(DateTime.Today.AddYears(-2), DateTime.Today.AddMonths(6)).ToUniversalTime())
        .RuleFor(a => a.DurationMinutes,    f => f.PickRandom(new[] { 15, 30, 45, 60 }))
        .RuleFor(a => a.Status,             f => f.PickRandom(statusValues))
        .RuleFor(a => a.Notes,              f => f.Random.Bool(0.4f) ? f.Lorem.Sentence() : null)
        .RuleFor(a => a.CreatedAt,          f => f.Date.Past(2).ToUniversalTime());

    var dt = BuildAppointmentTable();
    int inserted = 0;

    while (inserted < apptsToInsert)
    {
        int take = Math.Min(AppointmentBatchSize, apptsToInsert - inserted);
        dt.Rows.Clear();
        foreach (var a in faker.Generate(take))
            dt.Rows.Add(a.PatientId, a.DoctorId, a.ScheduledAt, a.DurationMinutes,
                        a.Status, a.Notes, (object?)null, a.CreatedAt);

        await BulkInsertAsync(conn, "Appointments", dt);
        inserted += take;

        if (inserted % 500_000 == 0 || inserted == apptsToInsert)
            Log($"  Appointments: {inserted + existingAppts:N0} / {targetAppts:N0}");
    }

    Log("Appointments done.");
}

// ── Summary ───────────────────────────────────────────────────────────────────
Log("=== Seeding complete! ===");
var fp = await ScalarAsync<int>(conn, "SELECT COUNT(*) FROM Patients");
var fa = await ScalarAsync<int>(conn, "SELECT COUNT(*) FROM Appointments");
Log($"Patients: {fp:N0}  |  Appointments: {fa:N0}");

// ── Utility methods ───────────────────────────────────────────────────────────
static async Task BulkInsertAsync(SqlConnection conn, string table, DataTable dt)
{
    using var bulk = new SqlBulkCopy(conn)
    {
        DestinationTableName = table,
        BatchSize            = 2_000,
        BulkCopyTimeout      = 600
    };
    foreach (DataColumn col in dt.Columns)
        bulk.ColumnMappings.Add(col.ColumnName, col.ColumnName);
    await bulk.WriteToServerAsync(dt);
}

static async Task<T> ScalarAsync<T>(SqlConnection conn, string sql)
{
    await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 120 };
    return (T)Convert.ChangeType((await cmd.ExecuteScalarAsync())!, typeof(T));
}

static async Task<List<int>> LoadIdsAsync(SqlConnection conn, string sql)
{
    var ids = new List<int>();
    await using var cmd = new SqlCommand(sql, conn) { CommandTimeout = 300 };
    await using var rdr = await cmd.ExecuteReaderAsync();
    while (await rdr.ReadAsync()) ids.Add(rdr.GetInt32(0));
    return ids;
}

static DataTable BuildPatientTable()
{
    var dt = new DataTable();
    dt.Columns.Add("FirstName",   typeof(string));
    dt.Columns.Add("LastName",    typeof(string));
    dt.Columns.Add("DateOfBirth", typeof(DateTime));
    dt.Columns.Add("Email",       typeof(string));
    dt.Columns.Add("Phone",       typeof(string));
    dt.Columns.Add("IsActive",    typeof(bool));
    dt.Columns.Add("CreatedAt",   typeof(DateTime));
    return dt;
}

static DataTable BuildAppointmentTable()
{
    var dt = new DataTable();
    dt.Columns.Add("PatientId",          typeof(int));
    dt.Columns.Add("DoctorId",           typeof(int));
    dt.Columns.Add("ScheduledAt",        typeof(DateTime));
    dt.Columns.Add("DurationMinutes",    typeof(int));
    dt.Columns.Add("Status",             typeof(int));
    dt.Columns.Add("Notes",              typeof(string));
    dt.Columns.Add("CancellationReason", typeof(string));
    dt.Columns.Add("CreatedAt",          typeof(DateTime));
    return dt;
}

class DoctorRow      { public string FirstName { get; set; } = ""; public string LastName { get; set; } = ""; public string Specialty { get; set; } = ""; public bool IsActive { get; set; } }
class PatientRow     { public string FirstName { get; set; } = ""; public string LastName { get; set; } = ""; public DateTime DateOfBirth { get; set; } public string Email { get; set; } = ""; public string Phone { get; set; } = ""; public bool IsActive { get; set; } public DateTime CreatedAt { get; set; } }
class AppointmentRow { public int PatientId { get; set; } public int DoctorId { get; set; } public DateTime ScheduledAt { get; set; } public int DurationMinutes { get; set; } public int Status { get; set; } public string? Notes { get; set; } public DateTime CreatedAt { get; set; } }
