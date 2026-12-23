using System;
using KengaCAD.Core;
using Xunit;

namespace KengaCAD.Tests;

/// <summary>
/// Офлайн-лицензирование: ECDSA P-256 подпись ключа, срок действия,
/// подделка, неверный ключ, сервис лицензии (Community по умолчанию).
/// </summary>
public class LicensingTests
{
    private static (string PrivatePem, string PublicPem) Keys => LicenseGenerator.GenerateKeyPair();

    private static LicensePayload EnterprisePayload(DateTime? expires = null) => new()
    {
        Id = "LIC-001",
        IssuedTo = "ООО Ромашка",
        Edition = LicenseEdition.Enterprise,
        IssuedUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        ExpiresUtc = expires,
        Features = new() { "plugins", "sdk" }
    };

    [Fact]
    public void ValidLicensePasses()
    {
        var (priv, pub) = Keys;
        var key = LicenseGenerator.Create(EnterprisePayload(new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc)), priv);

        var result = LicenseValidator.Validate(key, pub, new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.True(result.IsValid, result.Error);
        Assert.Equal(LicenseEdition.Enterprise, result.Edition);
        Assert.Equal("ООО Ромашка", result.IssuedTo);
        Assert.Equal(new DateTime(2030, 1, 1, 0, 0, 0, DateTimeKind.Utc), result.ExpiresUtc);
    }

    [Fact]
    public void PermanentLicenseNeverExpires()
    {
        var (priv, pub) = Keys;
        var key = LicenseGenerator.Create(EnterprisePayload(null), priv);

        var result = LicenseValidator.Validate(key, pub, new DateTime(2099, 1, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.True(result.IsValid, result.Error);
        Assert.Null(result.ExpiresUtc);
    }

    [Fact]
    public void ExpiredLicenseFails()
    {
        var (priv, pub) = Keys;
        var key = LicenseGenerator.Create(EnterprisePayload(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)), priv);

        var result = LicenseValidator.Validate(key, pub, new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.False(result.IsValid);
        Assert.Contains("истекла", result.Error ?? "");
    }

    [Fact]
    public void TamperedPayloadFails()
    {
        var (priv, pub) = Keys;
        var key = LicenseGenerator.Create(EnterprisePayload(null), priv);

        // Подменяем payload (base64url) на другой, подпись оставляем старую
        var parts = key.Split('.');
        var forgedPayload = Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes("{\"edition\":\"Enterprise\"}"))
            .Replace('+', '-').Replace('/', '_').TrimEnd('=');
        var forged = forgedPayload + "." + parts[1];

        var result = LicenseValidator.Validate(forged, pub, new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.False(result.IsValid);
        Assert.Contains("Подпись", result.Error ?? "");
    }

    [Fact]
    public void WrongPublicKeyFails()
    {
        var (priv, _) = Keys;
        var (_, otherPub) = Keys;
        var key = LicenseGenerator.Create(EnterprisePayload(null), priv);

        var result = LicenseValidator.Validate(key, otherPub, new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.False(result.IsValid);
    }

    [Fact]
    public void GarbageKeyFailsWithoutException()
    {
        var (_, pub) = Keys;
        var result = LicenseValidator.Validate("не-ключ-вообще", pub);
        Assert.False(result.IsValid);
        Assert.NotNull(result.Error);
    }

    [Fact]
    public void EmptyKeyFails()
    {
        var (_, pub) = Keys;
        Assert.False(LicenseValidator.Validate(null, pub).IsValid);
        Assert.False(LicenseValidator.Validate("   ", pub).IsValid);
    }

    [Fact]
    public void ServiceDefaultsToCommunity()
    {
        var (_, pub) = Keys;
        var service = new LicenseService(pub);

        Assert.False(service.Current.IsValid);
        Assert.Equal(LicenseEdition.Community, service.Edition);
        Assert.False(service.IsEnterprise);
    }

    [Fact]
    public void ServiceApplyEnterpriseActivates()
    {
        var (priv, pub) = Keys;
        var service = new LicenseService(pub);
        var key = LicenseGenerator.Create(EnterprisePayload(null), priv);

        var result = service.Apply(key, new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.True(result.IsValid, result.Error);
        Assert.True(service.IsEnterprise);
        Assert.True(service.HasFeature("любая-фича")); // Enterprise даёт все
    }

    [Fact]
    public void ServiceProfessionalHasOnlyListedFeatures()
    {
        var (priv, pub) = Keys;
        var service = new LicenseService(pub);
        var payload = new LicensePayload
        {
            Id = "LIC-002",
            IssuedTo = "ИП Иванов",
            Edition = LicenseEdition.Professional,
            Features = new() { "plugins" }
        };
        var key = LicenseGenerator.Create(payload, priv);

        service.Apply(key, new DateTime(2026, 6, 1, 0, 0, 0, DateTimeKind.Utc));

        Assert.True(service.Current.IsValid);
        Assert.Equal(LicenseEdition.Professional, service.Edition);
        Assert.False(service.IsEnterprise);
        Assert.True(service.HasFeature("plugins"));
        Assert.False(service.HasFeature("sdk"));
    }
}