using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Win32;

namespace Source2Boost.Core;

/// <summary>
/// Server-backed permanent Pro activation for the STANDARD application.
/// The server binds each key to one device and signs a token. The token is cached
/// with Windows DPAPI and can be verified offline on the same Windows user account.
/// </summary>
public enum Tier { Standard, Pro }

public static class LicenseService
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(12) };
    private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("GhostyVdomProject-License-v1");
    private static readonly string LicensePath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "GhostyVdom", "license.dat");
    private static CachedLicense? _cached;
    private static bool _initialized;
    private static bool _valid;

    /// <summary>Set GHOSTYVDOM_LICENSE_URL or place license-server.txt beside the EXE after deployment.</summary>
    private static string ApiBaseUrl
    {
        get
        {
            var configured = Environment.GetEnvironmentVariable("GHOSTYVDOM_LICENSE_URL");
            if (string.IsNullOrWhiteSpace(configured))
            {
                var file = Path.Combine(AppContext.BaseDirectory, "license-server.txt");
                if (File.Exists(file)) configured = File.ReadAllText(file).Trim();
            }
            return (configured ?? "https://license.example.invalid").TrimEnd('/');
        }
    }

#if DEBUG
    public static Tier DebugOverride { get; set; } = Tier.Standard;
#endif

    public static bool IsPro
    {
        get
        {
#if DEBUG
            if (DebugOverride == Tier.Pro) return true;
#endif
            EnsureInitialized();
            return _valid;
        }
    }

    public static bool IsActivated
    {
        get { EnsureInitialized(); return _valid; }
    }

    public static bool TrialActive => false;
    public static int TrialDaysLeft => 0;
    public static string LastActivationError { get; private set; } = "";

    /// <summary>Loads and verifies the locally cached signed license. No network is needed.</summary>
    public static Task InitializeAsync()
    {
        if (_initialized) return Task.CompletedTask;
        _initialized = true;
        try
        {
            if (!File.Exists(LicensePath)) return Task.CompletedTask;
            var protectedBytes = File.ReadAllBytes(LicensePath);
            var plain = ProtectedData.Unprotect(protectedBytes, Entropy, DataProtectionScope.CurrentUser);
            _cached = JsonSerializer.Deserialize<CachedLicense>(plain);
            _valid = _cached is not null && Verify(_cached, GetDeviceId());
            if (!_valid) _cached = null;
        }
        catch
        {
            _cached = null;
            _valid = false;
        }
        return Task.CompletedTask;
    }

    /// <summary>Activates a key online. A key already bound to this PC can be checked again.</summary>
    public static async Task<bool> TryActivateAsync(string? licenseKey)
    {
        LastActivationError = "";
        if (string.IsNullOrWhiteSpace(licenseKey))
        {
            LastActivationError = "Введи ключ активации.";
            return false;
        }

        try
        {
            if (!Uri.TryCreate(ApiBaseUrl, UriKind.Absolute, out var baseUri) ||
                baseUri.Scheme != Uri.UriSchemeHttps ||
                baseUri.Host.EndsWith(".invalid", StringComparison.OrdinalIgnoreCase))
            {
                LastActivationError = "Сервер лицензий ещё не настроен. Нужен рабочий HTTPS-адрес.";
                return false;
            }

            var publicKeyResponse = await Http.GetFromJsonAsync<PublicKeyResponse>(
                new Uri(baseUri, "/api/license/public-key"));
            if (string.IsNullOrWhiteSpace(publicKeyResponse?.PublicKeyPem))
            {
                LastActivationError = "Сервер не вернул ключ проверки лицензии.";
                return false;
            }

            var response = await Http.PostAsJsonAsync(new Uri(baseUri, "/api/license/activate"),
                new ActivateRequest(licenseKey.Trim(), GetDeviceId()));
            if (!response.IsSuccessStatusCode)
            {
                LastActivationError = response.StatusCode == System.Net.HttpStatusCode.Conflict
                    ? "Ключ недействителен или уже привязан к другому компьютеру."
                    : "Сервер отклонил активацию. Проверь ключ и попробуй позже.";
                return false;
            }

            var signed = await response.Content.ReadFromJsonAsync<SignedLicense>();
            if (signed is null)
            {
                LastActivationError = "Сервер вернул пустой ответ.";
                return false;
            }

            var candidate = new CachedLicense(signed.Payload, signed.Signature, publicKeyResponse.PublicKeyPem);
            if (!Verify(candidate, GetDeviceId()))
            {
                LastActivationError = "Подпись лицензии не прошла проверку.";
                return false;
            }

            var plain = JsonSerializer.SerializeToUtf8Bytes(candidate);
            var protectedBytes = ProtectedData.Protect(plain, Entropy, DataProtectionScope.CurrentUser);
            Directory.CreateDirectory(Path.GetDirectoryName(LicensePath)!);
            var temp = LicensePath + ".tmp";
            await File.WriteAllBytesAsync(temp, protectedBytes);
            File.Move(temp, LicensePath, true);

            _cached = candidate;
            _valid = true;
            _initialized = true;
            return true;
        }
        catch (HttpRequestException)
        {
            LastActivationError = "Не удалось связаться с сервером лицензий.";
            return false;
        }
        catch (TaskCanceledException)
        {
            LastActivationError = "Сервер лицензий не ответил вовремя.";
            return false;
        }
        catch (Exception ex)
        {
            LastActivationError = "Ошибка активации: " + ex.Message;
            return false;
        }
    }

    private static void EnsureInitialized()
    {
        if (!_initialized) InitializeAsync().GetAwaiter().GetResult();
    }

    private static bool Verify(CachedLicense license, string currentDevice)
    {
        try
        {
            var payloadBytes = Base64UrlDecode(license.Payload);
            var signature = Base64UrlDecode(license.Signature);
            using var verifier = ECDsa.Create();
            verifier.ImportFromPem(license.PublicKeyPem);
            if (!verifier.VerifyData(payloadBytes, signature, HashAlgorithmName.SHA256)) return false;
            var payload = JsonSerializer.Deserialize<LicensePayload>(payloadBytes);
            return payload is not null &&
                   string.Equals(payload.Edition, "pro", StringComparison.OrdinalIgnoreCase) &&
                   string.Equals(payload.DeviceId, currentDevice, StringComparison.OrdinalIgnoreCase);
        }
        catch { return false; }
    }

    private static string GetDeviceId()
    {
        string? machineGuid = null;
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography");
            machineGuid = key?.GetValue("MachineGuid")?.ToString();
        }
        catch { }
        if (string.IsNullOrWhiteSpace(machineGuid))
            throw new InvalidOperationException("Не удалось определить идентификатор Windows-компьютера.");
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(
            "GhostyVdomProject|" + machineGuid.Trim().ToUpperInvariant())));
    }

    private static byte[] Base64UrlDecode(string value)
    {
        var normalized = value.Replace('-', '+').Replace('_', '/');
        normalized += new string('=', (4 - normalized.Length % 4) % 4);
        return Convert.FromBase64String(normalized);
    }

    private sealed record PublicKeyResponse(string PublicKeyPem);
    private sealed record ActivateRequest(string Key, string DeviceId);
    private sealed record SignedLicense(string Payload, string Signature);
    private sealed record CachedLicense(string Payload, string Signature, string PublicKeyPem);
    private sealed record LicensePayload(string LicenseId, string DeviceId, string Edition, long IssuedAt);
}
