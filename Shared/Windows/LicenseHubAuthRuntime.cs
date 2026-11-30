using LicenseHub.DeviceAuth.Core;
using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Management;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NewHyOn.Shared.Auth
{
    public static class LicenseHubAuthPolicy
    {
        public const int ProductId = 6;
        public const int AuthWindowWidth = 1060;
        public const int AuthWindowHeight = 760;
        public const string ApiBaseUrl = "https://licensehub.ilycode.app";
        public const string AuthWindowTitle = "디바이스 인증 필요";

        public static string LicenseFilePath
        {
            get
            {
                return Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "LicenseHub",
                    "licenses",
                    "product-" + ProductId + ".json");
            }
        }

        public static string PublicKeyPem
        {
            get { return DeviceAuthDefaults.DefaultPublicKeyPem; }
        }
    }

    public sealed class LicenseHubLocalLicenseFile
    {
        public int ProductId { get; set; }
        public string DeviceFingerprint { get; set; }
        public string DeviceId { get; set; }
        public string LicenseToken { get; set; }
        public DateTimeOffset SavedAt { get; set; }

        public LicenseHubLocalLicenseFile()
        {
            DeviceFingerprint = string.Empty;
            DeviceId = string.Empty;
            LicenseToken = string.Empty;
            SavedAt = DateTimeOffset.UtcNow;
        }
    }

    public static class LicenseHubLocalLicenseStore
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true
        };

        public static LicenseHubLocalLicenseFile Read()
        {
            string path = LicenseHubAuthPolicy.LicenseFilePath;
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                return null;
            }

            try
            {
                return Deserialize(File.ReadAllText(path));
            }
            catch
            {
                return null;
            }
        }

        public static void Write(LicenseHubLocalLicenseFile license)
        {
            if (license == null)
            {
                return;
            }

            string path = LicenseHubAuthPolicy.LicenseFilePath;
            string directory = Path.GetDirectoryName(path) ?? string.Empty;
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllText(path, Serialize(license));
        }

        public static string Serialize(LicenseHubLocalLicenseFile license)
        {
            return license == null ? string.Empty : JsonSerializer.Serialize(license, JsonOptions);
        }

        public static LicenseHubLocalLicenseFile Deserialize(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw))
            {
                return null;
            }

            return JsonSerializer.Deserialize<LicenseHubLocalLicenseFile>(raw, JsonOptions);
        }

        public static LicenseHubLocalLicenseFile TryDeserialize(string raw)
        {
            try
            {
                return Deserialize(raw);
            }
            catch
            {
                return null;
            }
        }

        public static void Delete()
        {
            string path = LicenseHubAuthPolicy.LicenseFilePath;
            if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    public sealed class LicenseHubValidationMarker
    {
        public string AuthProvider { get; set; }
        public string AuthSchema { get; set; }
        public int AuthVersion { get; set; }
        public int ProductId { get; set; }
        public bool IsValid { get; set; }
        public string DeviceId { get; set; }

        public LicenseHubValidationMarker()
        {
            AuthProvider = "LicenseHub";
            AuthSchema = "ValidationResult";
            AuthVersion = 2;
            DeviceId = string.Empty;
        }
    }

    public static class LicenseHubAuthMarker
    {
        private static readonly JsonSerializerOptions JsonOptions = new JsonSerializerOptions
        {
            PropertyNameCaseInsensitive = true
        };

        public static string Build(string deviceId)
        {
            return Build(LicenseHubAuthPolicy.ProductId, deviceId);
        }

        public static string Build(int productId, string deviceId)
        {
            string normalizedDeviceId = (deviceId ?? string.Empty).Trim();
            if (productId <= 0 || string.IsNullOrWhiteSpace(normalizedDeviceId))
            {
                return string.Empty;
            }

            return JsonSerializer.Serialize(
                new LicenseHubValidationMarker
                {
                    ProductId = productId,
                    IsValid = true,
                    DeviceId = normalizedDeviceId
                },
                JsonOptions);
        }

        public static string Build(LicenseHubLocalLicenseFile license)
        {
            if (license == null || license.ProductId != LicenseHubAuthPolicy.ProductId)
            {
                return string.Empty;
            }

            string deviceId = string.IsNullOrWhiteSpace(license.DeviceId)
                ? license.DeviceFingerprint
                : license.DeviceId;
            return Build(license.ProductId, deviceId);
        }

        public static string Build(ValidationResult validation)
        {
            if (validation == null || !validation.IsValid || string.IsNullOrWhiteSpace(validation.PayloadJson))
            {
                return string.Empty;
            }

            try
            {
                LicenseTokenPayload payload = JsonSerializer.Deserialize<LicenseTokenPayload>(
                    validation.PayloadJson,
                    JsonOptions);
                if (payload == null || payload.ProductId != LicenseHubAuthPolicy.ProductId)
                {
                    return string.Empty;
                }

                string deviceId = string.IsNullOrWhiteSpace(payload.DeviceId)
                    ? payload.DeviceFingerprint
                    : payload.DeviceId;
                return Build(payload.ProductId, deviceId);
            }
            catch
            {
                return string.Empty;
            }
        }

        public static string ResolveDeviceFingerprint(LicenseHubLocalLicenseFile license, ValidationResult validation)
        {
            if (license != null &&
                license.ProductId == LicenseHubAuthPolicy.ProductId &&
                !string.IsNullOrWhiteSpace(license.DeviceFingerprint))
            {
                return license.DeviceFingerprint.Trim();
            }

            if (validation == null || string.IsNullOrWhiteSpace(validation.PayloadJson))
            {
                return string.Empty;
            }

            try
            {
                LicenseTokenPayload payload = JsonSerializer.Deserialize<LicenseTokenPayload>(
                    validation.PayloadJson,
                    JsonOptions);
                if (payload == null ||
                    payload.ProductId != LicenseHubAuthPolicy.ProductId ||
                    string.IsNullOrWhiteSpace(payload.DeviceFingerprint))
                {
                    return string.Empty;
                }

                return payload.DeviceFingerprint.Trim();
            }
            catch
            {
                return string.Empty;
            }
        }

        public static bool IsValidationMarker(string raw)
        {
            LicenseHubValidationMarker marker;
            return TryParse(raw, out marker);
        }

        public static bool TryParse(string raw, out LicenseHubValidationMarker marker)
        {
            marker = new LicenseHubValidationMarker();
            if (string.IsNullOrWhiteSpace(raw))
            {
                return false;
            }

            LicenseHubValidationMarker parsedMarker;
            try
            {
                parsedMarker = JsonSerializer.Deserialize<LicenseHubValidationMarker>(raw, JsonOptions);
            }
            catch
            {
                return false;
            }

            if (parsedMarker == null)
            {
                return false;
            }

            marker = parsedMarker;
            return string.Equals(marker.AuthProvider, "LicenseHub", StringComparison.OrdinalIgnoreCase)
                && string.Equals(marker.AuthSchema, "ValidationResult", StringComparison.OrdinalIgnoreCase)
                && marker.AuthVersion >= 2
                && marker.ProductId > 0
                && marker.IsValid
                && !string.IsNullOrWhiteSpace(marker.DeviceId);
        }
    }

    public static class LicenseHubOfflineMarkerValidator
    {
        public static bool CanUseOfflineMarker(ValidationResult validation)
        {
            return validation != null &&
                !validation.IsValid &&
                !validation.ServerChecked &&
                validation.UsedOfflineFallback;
        }

        public static bool TryValidateForCurrentDevice(
            ValidationResult coreValidation,
            string authKey,
            string storedFingerprint,
            out ValidationResult offlineValidation)
        {
            offlineValidation = null;
            if (!CanUseOfflineMarker(coreValidation) ||
                !IsStoredMarkerForCurrentDevice(authKey, storedFingerprint))
            {
                return false;
            }

            offlineValidation = new ValidationResult
            {
                IsValid = true,
                Reason = string.Empty,
                ServerChecked = false,
                UsedOfflineFallback = true
            };
            return true;
        }

        public static bool IsStoredMarkerForCurrentDevice(string authKey, string storedFingerprint)
        {
            LicenseHubValidationMarker marker;
            if (!LicenseHubAuthMarker.TryParse((authKey ?? string.Empty).Trim(), out marker) ||
                marker.ProductId != LicenseHubAuthPolicy.ProductId)
            {
                return false;
            }

            string normalizedStoredFingerprint = (storedFingerprint ?? string.Empty).Trim();
            string fingerprint;
            return !string.IsNullOrWhiteSpace(normalizedStoredFingerprint) &&
                LicenseHubDeviceFingerprint.TryResolveForValidation(normalizedStoredFingerprint, out fingerprint);
        }
    }

    public static class LicenseHubLocalValidator
    {
        public static ValidationResult Validate()
        {
            return ValidateForCurrentDevice(LicenseHubLocalLicenseStore.Read());
        }

        public static ValidationResult ValidateForCurrentDevice(LicenseHubLocalLicenseFile license)
        {
            string storedFingerprint = license == null ? string.Empty : license.DeviceFingerprint ?? string.Empty;
            return ValidateForStoredFingerprint(license, storedFingerprint);
        }

        public static ValidationResult ValidateForStoredFingerprint(LicenseHubLocalLicenseFile license, string storedFingerprint)
        {
            string validationFingerprint;
            if (!LicenseHubDeviceFingerprint.TryResolveForValidation(
                ResolveStoredFingerprint(license, storedFingerprint),
                out validationFingerprint))
            {
                return new ValidationResult
                {
                    IsValid = false,
                    Reason = "저장된 기기 식별키와 현재 기기가 일치하지 않습니다. 이 기기에서 다시 인증해 주세요.",
                    ServerChecked = false,
                    UsedOfflineFallback = false
                };
            }

            return ValidateUsingCore(
                license,
                validationFingerprint,
                LicenseHubAuthPolicy.LicenseFilePath,
                discardLocalLicenseWhenServerInvalid: true,
                enableServerValidation: true);
        }

        public static ValidationResult ValidateForDeviceFingerprint(LicenseHubLocalLicenseFile license, string expectedFingerprint)
        {
            return ValidateUsingCore(
                license,
                expectedFingerprint,
                LicenseHubAuthPolicy.LicenseFilePath,
                discardLocalLicenseWhenServerInvalid: false,
                enableServerValidation: false);
        }

        public static ValidationResult ValidateLocalForDeviceFingerprintOnly(LicenseHubLocalLicenseFile license, string expectedFingerprint)
        {
            return ValidateForDeviceFingerprint(license, expectedFingerprint);
        }

        public static bool IsCurrentDeviceLicense(string raw)
        {
            LicenseHubLocalLicenseFile license = LicenseHubLocalLicenseStore.TryDeserialize(raw);
            return ValidateForCurrentDevice(license).IsValid;
        }

        private static string ResolveStoredFingerprint(LicenseHubLocalLicenseFile license, string storedFingerprint)
        {
            string normalizedStoredFingerprint = (storedFingerprint ?? string.Empty).Trim();
            if (!string.IsNullOrWhiteSpace(normalizedStoredFingerprint))
            {
                return normalizedStoredFingerprint;
            }

            return license == null ? string.Empty : (license.DeviceFingerprint ?? string.Empty).Trim();
        }

        private static ValidationResult ValidateUsingCore(
            LicenseHubLocalLicenseFile license,
            string expectedFingerprint,
            string licenseFilePath,
            bool discardLocalLicenseWhenServerInvalid,
            bool enableServerValidation)
        {
            string currentFingerprint = (expectedFingerprint ?? string.Empty).Trim();
            if (string.IsNullOrWhiteSpace(currentFingerprint))
            {
                // Core는 지문이 비면 라이선스 파일의 지문으로 대체하므로, 여기서 먼저 차단한다.
                return new ValidationResult
                {
                    IsValid = false,
                    Reason = "기기 식별키를 확인할 수 없습니다.",
                    ServerChecked = false,
                    UsedOfflineFallback = false
                };
            }

            return DeviceAuthClient.ValidateAsync(
                new ValidateOptions
                {
                    ApiBaseUrl = LicenseHubAuthPolicy.ApiBaseUrl,
                    ProductId = LicenseHubAuthPolicy.ProductId,
                    PublicKeyPem = LicenseHubAuthPolicy.PublicKeyPem,
                    LicenseFilePath = licenseFilePath ?? string.Empty,
                    LicenseToken = license == null ? string.Empty : license.LicenseToken ?? string.Empty,
                    DeviceFingerprint = currentFingerprint,
                    DeviceId = license == null ? string.Empty : license.DeviceId ?? string.Empty,
                    EnableServerValidation = enableServerValidation,
                    DiscardLocalLicenseWhenServerInvalid = discardLocalLicenseWhenServerInvalid,
                    ServerValidationTimeoutMilliseconds = 3000
                }).GetAwaiter().GetResult();
        }
    }

    public sealed class LicenseHubDeviceFingerprintInfo
    {
        public string Fingerprint { get; set; }
        public string Source { get; set; }

        public LicenseHubDeviceFingerprintInfo()
        {
            Fingerprint = string.Empty;
            Source = string.Empty;
        }
    }

    public static class LicenseHubDeviceFingerprint
    {
        private static readonly HashSet<string> DummyValues = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "", "0", "00", "000", "0000", "00000000", "unknown", "none", "default", "n/a",
            "android", "alps", "generic", "goldfish", "default string"
        };

        private static readonly object CurrentLock = new object();
        private static string currentFingerprint = string.Empty;

        // 현재 기기 지문(생성 실패 시 빈 값). WMI 조회 비용 때문에 성공한 값만 프로세스 단위로 캐시한다.
        public static string Current
        {
            get
            {
                lock (CurrentLock)
                {
                    if (string.IsNullOrWhiteSpace(currentFingerprint))
                    {
                        try
                        {
                            currentFingerprint = Generate().Fingerprint ?? string.Empty;
                        }
                        catch
                        {
                            currentFingerprint = string.Empty;
                        }
                    }

                    return currentFingerprint;
                }
            }
        }

        // 현재 지문 생성 성공: 저장 지문과 비교해서 다르면 false, 같거나 저장 지문이 없으면 현재 지문을 사용한다.
        // 현재 지문 생성 실패: 저장 지문을 사용한다.
        public static bool TryResolveForValidation(string storedFingerprint, out string fingerprint)
        {
            string normalizedStoredFingerprint = (storedFingerprint ?? string.Empty).Trim();
            string current = Current;
            if (string.IsNullOrWhiteSpace(current))
            {
                fingerprint = normalizedStoredFingerprint;
                return true;
            }

            fingerprint = current;
            return string.IsNullOrWhiteSpace(normalizedStoredFingerprint) ||
                string.Equals(normalizedStoredFingerprint, current, StringComparison.OrdinalIgnoreCase);
        }

        public static LicenseHubDeviceFingerprintInfo Generate()
        {
            List<string> raw = new List<string>
            {
                QueryWmi("Win32_Processor", "ProcessorId"),
                QueryWmi("Win32_BaseBoard", "SerialNumber"),
                QueryWmi("Win32_BIOS", "SerialNumber"),
                QueryWmi("Win32_DiskDrive", "SerialNumber"),
                QueryWmi("Win32_ComputerSystemProduct", "UUID")
            };

            string[] normalized = raw
                .Select(Normalize)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.Ordinal)
                .OrderBy(value => value, StringComparer.Ordinal)
                .ToArray();

            if (normalized.Length == 0)
            {
                normalized = new[]
                    {
                        ReadMachineGuid(),
                        Environment.MachineName
                    }
                    .Select(Normalize)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Distinct(StringComparer.Ordinal)
                    .OrderBy(value => value, StringComparer.Ordinal)
                    .ToArray();

                if (normalized.Length == 0)
                {
                    throw new InvalidOperationException("유효한 Windows 하드웨어 또는 머신 식별 소스를 찾을 수 없습니다.");
                }
            }

            string source = string.Join("|", normalized);
            return new LicenseHubDeviceFingerprintInfo
            {
                Source = source,
                Fingerprint = ToHexUpper(Sha256(source))
            };
        }

        private static string Normalize(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return string.Empty;
            }

            string normalized = value.Trim().ToLowerInvariant();
            if (DummyValues.Contains(normalized) || normalized.All(ch => ch == '0'))
            {
                return string.Empty;
            }

            return normalized;
        }

        private static string QueryWmi(string className, string property)
        {
            try
            {
                using (ManagementObjectSearcher searcher = new ManagementObjectSearcher("SELECT " + property + " FROM " + className))
                {
                    foreach (ManagementBaseObject item in searcher.Get())
                    {
                        object value = item[property];
                        return value == null ? string.Empty : value.ToString();
                    }
                }
            }
            catch
            {
            }

            return string.Empty;
        }

        private static string ReadMachineGuid()
        {
            try
            {
                object value = Registry.GetValue(
                    @"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Cryptography",
                    "MachineGuid",
                    string.Empty);
                return value == null ? string.Empty : value.ToString() ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private static byte[] Sha256(string value)
        {
            using (SHA256 sha = SHA256.Create())
            {
                return sha.ComputeHash(Encoding.UTF8.GetBytes(value ?? string.Empty));
            }
        }

        private static string ToHexUpper(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0)
            {
                return string.Empty;
            }

            StringBuilder builder = new StringBuilder(bytes.Length * 2);
            foreach (byte value in bytes)
            {
                builder.Append(value.ToString("X2"));
            }

            return builder.ToString();
        }
    }
}
