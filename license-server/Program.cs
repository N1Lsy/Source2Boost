using System.Data;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;

var builder = WebApplication.CreateBuilder(args);
var dataDir = Environment.GetEnvironmentVariable("LICENSE_DATA_DIR") ?? "/data";
Directory.CreateDirectory(dataDir);
var dbPath = Path.Combine(dataDir, "licenses.db");
var keyPath = Path.Combine(dataDir, "signing-key.pem");
var pepper = Environment.GetEnvironmentVariable("KEY_HASH_PEPPER")
    ?? throw new InvalidOperationException("KEY_HASH_PEPPER must be configured.");
var adminToken = Environment.GetEnvironmentVariable("LICENSE_ADMIN_TOKEN")
    ?? throw new InvalidOperationException("LICENSE_ADMIN_TOKEN must be configured.");
if (pepper.Length < 32 || adminToken.Length < 32)
    throw new InvalidOperationException("Server secrets must contain at least 32 characters.");

using var signer = LoadOrCreateSigner(keyPath);
var publicKeyPem = signer.ExportSubjectPublicKeyInfoPem();
InitializeDatabase(dbPath);

var app = builder.Build();

app.MapGet("/health", () => Results.Ok(new { status = "ok", service = "ghostyvdom-license" }));

app.MapGet("/api/license/public-key", () =>
    Results.Ok(new { publicKeyPem }));

app.MapPost("/api/license/activate", async (ActivateRequest request) =>
{
    var normalizedKey = NormalizeKey(request.Key);
    if (normalizedKey.Length < 20 || string.IsNullOrWhiteSpace(request.DeviceId) ||
        request.DeviceId.Length != 64 || !request.DeviceId.All(Uri.IsHexDigit))
        return Results.BadRequest(new { error = "invalid_request" });

    var keyHash = HashKey(normalizedKey, pepper);
    await using var connection = new SqliteConnection($"Data Source={dbPath};");
    await connection.OpenAsync();
    await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.Serializable);

    await using (var update = connection.CreateCommand())
    {
        update.Transaction = (SqliteTransaction)transaction;
        update.CommandText = """
            UPDATE licenses
            SET activated_device = $device, activated_at = COALESCE(activated_at, $now)
            WHERE key_hash = $hash
              AND (activated_device IS NULL OR activated_device = $device);
            """;
        update.Parameters.AddWithValue("$device", request.DeviceId.ToUpperInvariant());
        update.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
        update.Parameters.AddWithValue("$hash", keyHash);
        var changed = await update.ExecuteNonQueryAsync();
        if (changed != 1)
        {
            await transaction.RollbackAsync();
            return Results.Conflict(new { error = "invalid_or_bound_to_another_pc" });
        }
    }

    string licenseId;
    await using (var read = connection.CreateCommand())
    {
        read.Transaction = (SqliteTransaction)transaction;
        read.CommandText = "SELECT id FROM licenses WHERE key_hash = $hash LIMIT 1;";
        read.Parameters.AddWithValue("$hash", keyHash);
        licenseId = (string?)await read.ExecuteScalarAsync() ?? "";
    }
    await transaction.CommitAsync();

    var payloadJson = JsonSerializer.SerializeToUtf8Bytes(new LicensePayload(
        licenseId, request.DeviceId.ToUpperInvariant(), "pro",
        DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
    var payload = Base64UrlEncode(payloadJson);
    var signature = Base64UrlEncode(signer.SignData(payloadJson, HashAlgorithmName.SHA256));
    return Results.Ok(new SignedLicense(payload, signature));
});

app.MapPost("/admin/licenses/generate", async (GenerateRequest request, HttpContext context) =>
{
    var supplied = context.Request.Headers.Authorization.ToString();
    if (!supplied.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ||
        !FixedTimeEquals(supplied[7..], adminToken))
        return Results.Unauthorized();

    if (request.Count is < 1 or > 10000)
        return Results.BadRequest(new { error = "count_must_be_between_1_and_10000" });

    var generated = new List<string>(request.Count);
    await using var connection = new SqliteConnection($"Data Source={dbPath};");
    await connection.OpenAsync();
    await using var transaction = await connection.BeginTransactionAsync(IsolationLevel.Serializable);
    for (var i = 0; i < request.Count; i++)
    {
        string key;
        while (true)
        {
            key = CreateKey();
            var hash = HashKey(NormalizeKey(key), pepper);
            await using var insert = connection.CreateCommand();
            insert.Transaction = (SqliteTransaction)transaction;
            insert.CommandText = """
                INSERT OR IGNORE INTO licenses (id, key_hash, batch_name, created_at)
                VALUES ($id, $hash, $batch, $now);
                """;
            insert.Parameters.AddWithValue("$id", Guid.NewGuid().ToString("N"));
            insert.Parameters.AddWithValue("$hash", hash);
            insert.Parameters.AddWithValue("$batch", string.IsNullOrWhiteSpace(request.BatchName) ? "manual" : request.BatchName.Trim());
            insert.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (await insert.ExecuteNonQueryAsync() == 1) break;
        }
        generated.Add(key);
    }
    await transaction.CommitAsync();
    return Results.Ok(new { count = generated.Count, batchName = request.BatchName, keys = generated });
});

app.Run();

static ECDsa LoadOrCreateSigner(string path)
{
    var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
    if (File.Exists(path))
    {
        ecdsa.ImportFromPem(File.ReadAllText(path));
        return ecdsa;
    }
    File.WriteAllText(path, ecdsa.ExportPkcs8PrivateKeyPem());
    try { File.SetUnixFileMode(path, UnixFileMode.UserRead | UnixFileMode.UserWrite); } catch { }
    return ecdsa;
}

static void InitializeDatabase(string path)
{
    using var connection = new SqliteConnection($"Data Source={path};");
    connection.Open();
    using var command = connection.CreateCommand();
    command.CommandText = """
        PRAGMA journal_mode=WAL;
        CREATE TABLE IF NOT EXISTS licenses (
            id TEXT PRIMARY KEY,
            key_hash TEXT NOT NULL UNIQUE,
            batch_name TEXT NOT NULL,
            created_at INTEGER NOT NULL,
            activated_device TEXT NULL,
            activated_at INTEGER NULL
        );
        CREATE INDEX IF NOT EXISTS ix_licenses_activated_device
            ON licenses(activated_device);
        """;
    command.ExecuteNonQuery();
}

static string NormalizeKey(string? key) =>
    new((key ?? "").Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

static string HashKey(string key, string secret) =>
    Convert.ToHexString(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), Encoding.UTF8.GetBytes(key)));

static bool FixedTimeEquals(string left, string right)
{
    var a = Encoding.UTF8.GetBytes(left);
    var b = Encoding.UTF8.GetBytes(right);
    return a.Length == b.Length && CryptographicOperations.FixedTimeEquals(a, b);
}

static string CreateKey()
{
    const string alphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";
    var bytes = RandomNumberGenerator.GetBytes(20);
    var chars = new char[20];
    for (var i = 0; i < chars.Length; i++) chars[i] = alphabet[bytes[i] & 31];
    var raw = new string(chars);
    return $"GVP-{raw[..5]}-{raw[5..10]}-{raw[10..15]}-{raw[15..20]}";
}

static string Base64UrlEncode(byte[] value) =>
    Convert.ToBase64String(value).TrimEnd('=').Replace('+', '-').Replace('/', '_');

record ActivateRequest(string? Key, string DeviceId);
record GenerateRequest(int Count, string? BatchName);
record LicensePayload(string LicenseId, string DeviceId, string Edition, long IssuedAt);
record SignedLicense(string Payload, string Signature);
