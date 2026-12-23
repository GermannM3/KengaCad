using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace KengaCAD.Core;

/// <summary>Редакция лицензии.</summary>
public enum LicenseEdition
{
    Community,
    Professional,
    Enterprise
}

/// <summary>Полезная нагрузка лицензии (подписывается вендором).</summary>
public sealed class LicensePayload
{
    /// <summary>Уникальный идентификатор лицензии.</summary>
    public string Id { get; set; } = "";

    /// <summary>Кому выдана (организация / пользователь).</summary>
    public string IssuedTo { get; set; } = "";

    /// <summary>Редакция.</summary>
    public LicenseEdition Edition { get; set; } = LicenseEdition.Community;

    /// <summary>Дата выдачи (UTC).</summary>
    public DateTime IssuedUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Срок действия (UTC). Null — бессрочная.</summary>
    public DateTime? ExpiresUtc { get; set; }

    /// <summary>Включённые модули/фичи.</summary>
    public List<string> Features { get; set; } = new();
}

/// <summary>Результат проверки лицензии.</summary>
public sealed class LicenseValidationResult
{
    public bool IsValid { get; init; }
    public LicenseEdition Edition { get; init; }
    public string? IssuedTo { get; init; }
    public DateTime? ExpiresUtc { get; init; }
    public IReadOnlyList<string> Features { get; init; } = Array.Empty<string>();
    public string? Error { get; init; }
}

/// <summary>
/// Офлайн-лицензирование: ключ = base64url(payload JSON) + "." + base64url(подпись).
/// Подпись — ECDSA P-256 (ES256): приватный ключ только у вендора, публичный
/// вшивается в приложение. Без сети: срок проверяется по локальным часам.
/// </summary>
public static class LicenseValidator
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>Проверить ключ по публичному ключу PEM (ECDSA P-256).</summary>
    public static LicenseValidationResult Validate(string? licenseKey, string publicKeyPem, DateTime? nowUtc = null)
    {
        if (string.IsNullOrWhiteSpace(licenseKey))
            return Invalid("Лицензионный ключ не задан");

        var parts = licenseKey.Trim().Split('.');
        if (parts.Length != 2)
            return Invalid("Неверный формат лицензионного ключа");

        byte[] payloadBytes, signature;
        try
        {
            payloadBytes = Base64Url.Decode(parts[0]);
            signature = Base64Url.Decode(parts[1]);
        }
        catch (Exception ex)
        {
            return Invalid($"Не удалось декодировать ключ: {ex.Message}");
        }

        try
        {
            using var ecdsa = ECDsa.Create();
            ecdsa.ImportFromPem(publicKeyPem);
            if (!ecdsa.VerifyData(payloadBytes, signature, HashAlgorithmName.SHA256))
                return Invalid("Подпись лицензии недействительна");
        }
        catch (Exception ex)
        {
            return Invalid($"Ошибка проверки подписи: {ex.Message}");
        }

        LicensePayload? payload;
        try
        {
            payload = JsonSerializer.Deserialize<LicensePayload>(payloadBytes, JsonOptions);
        }
        catch (Exception ex)
        {
            return Invalid($"Повреждённая полезная нагрузка лицензии: {ex.Message}");
        }

        if (payload == null)
            return Invalid("Пустая полезная нагрузка лицензии");

        var now = nowUtc ?? DateTime.UtcNow;
        if (payload.ExpiresUtc.HasValue && payload.ExpiresUtc.Value < now)
        {
            return new LicenseValidationResult
            {
                IsValid = false,
                Edition = payload.Edition,
                IssuedTo = payload.IssuedTo,
                ExpiresUtc = payload.ExpiresUtc,
                Features = payload.Features,
                Error = $"Лицензия истекла {payload.ExpiresUtc.Value:yyyy-MM-dd}"
            };
        }

        return new LicenseValidationResult
        {
            IsValid = true,
            Edition = payload.Edition,
            IssuedTo = payload.IssuedTo,
            ExpiresUtc = payload.ExpiresUtc,
            Features = payload.Features
        };
    }

    private static LicenseValidationResult Invalid(string error) =>
        new() { IsValid = false, Error = error };
}

/// <summary>Base64url без паддинга (RFC 4648 §5).</summary>
internal static class Base64Url
{
    public static string Encode(byte[] bytes) =>
        Convert.ToBase64String(bytes).Replace('+', '-').Replace('/', '_').TrimEnd('=');

    public static byte[] Decode(string text)
    {
        string padded = text.Replace('-', '+').Replace('_', '/');
        switch (padded.Length % 4)
        {
            case 2: padded += "=="; break;
            case 3: padded += "="; break;
        }
        return Convert.FromBase64String(padded);
    }
}

/// <summary>Генератор лицензионных ключей (сторона вендора).</summary>
public static class LicenseGenerator
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>Создать подписанный ключ. Приватный ключ — PEM (ECDSA P-256).</summary>
    public static string Create(LicensePayload payload, string privateKeyPem)
    {
        if (payload == null) throw new ArgumentNullException(nameof(payload));

        var payloadBytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
        using var ecdsa = ECDsa.Create();
        ecdsa.ImportFromPem(privateKeyPem);
        var signature = ecdsa.SignData(payloadBytes, HashAlgorithmName.SHA256);
        return Base64Url.Encode(payloadBytes) + "." + Base64Url.Encode(signature);
    }

    /// <summary>Сгенерировать пару ключей PEM (для тестов/демо): (privatePem, publicPem).</summary>
    public static (string PrivatePem, string PublicPem) GenerateKeyPair()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        return (ecdsa.ExportPkcs8PrivateKeyPem(), ecdsa.ExportSubjectPublicKeyInfoPem());
    }
}

/// <summary>
/// Сервис лицензии в приложении: хранит текущий результат проверки.
/// По умолчанию — редакция Community (без ключа).
/// </summary>
public sealed class LicenseService
{
    private readonly string _publicKeyPem;

    /// <summary>Текущее состояние лицензии.</summary>
    public LicenseValidationResult Current { get; private set; }

    /// <summary>Редакция сейчас.</summary>
    public LicenseEdition Edition => Current.Edition;

    /// <summary>Активна ли корпоративная (Enterprise) редакция.</summary>
    public bool IsEnterprise => Current.IsValid && Current.Edition == LicenseEdition.Enterprise;

    public LicenseService(string publicKeyPem)
    {
        _publicKeyPem = publicKeyPem ?? "";
        Current = new LicenseValidationResult
        {
            IsValid = false,
            Edition = LicenseEdition.Community,
            Error = "Лицензия не активирована"
        };
    }

    /// <summary>Активировать ключ. Возвращает результат проверки.</summary>
    public LicenseValidationResult Apply(string? licenseKey, DateTime? nowUtc = null)
    {
        Current = LicenseValidator.Validate(licenseKey, _publicKeyPem, nowUtc);
        return Current;
    }

    /// <summary>Есть ли указанная фича (или редакция Enterprise даёт все фичи).</summary>
    public bool HasFeature(string feature)
    {
        if (!Current.IsValid) return false;
        if (Current.Edition == LicenseEdition.Enterprise) return true;
        return Current.Features.Any(f => string.Equals(f, feature, StringComparison.OrdinalIgnoreCase));
    }
}