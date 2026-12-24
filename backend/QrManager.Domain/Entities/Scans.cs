using QrManager.Domain.Common;

namespace QrManager.Domain.Entities;

/// <summary>
/// One request to a dynamic code's short link. Holds categories only: no IP address, no full user agent, no precise
/// location, so it can't identify a person.
/// </summary>
public sealed class ScanEvent : Entity, ITenantOwned
{
    private ScanEvent() { }

    public long OrganizationId { get; private set; }
    public long QrCodeId { get; private set; }
    public DateTime ScannedAt { get; private set; }
    public string? DeviceType { get; private set; }
    public string? BrowserName { get; private set; }
    public string? OperatingSystem { get; private set; }
    public string? CountryCode { get; private set; }
    public string? ReferrerDomain { get; private set; }
    public bool IsBot { get; private set; }
    /// <summary>Counted in reports. Known bots and link previews are stored but not counted.</summary>
    public bool IsEligible { get; private set; }

    public static ScanEvent Create(long organizationId, long qrCodeId, DateTime scannedAt, string? device, string? browser, string? os,
        string? country, string? referrer, bool isBot) => new()
    {
        OrganizationId = organizationId, QrCodeId = qrCodeId, ScannedAt = scannedAt, DeviceType = device, BrowserName = browser,
        OperatingSystem = os, CountryCode = country, ReferrerDomain = referrer, IsBot = isBot, IsEligible = !isBot,
    };
}

public sealed class ScanDailyAggregate : Entity, ITenantOwned
{
    private ScanDailyAggregate() { }

    public long OrganizationId { get; private set; }
    public long QrCodeId { get; private set; }
    /// <summary>Calendar day in the organization's time zone.</summary>
    public DateOnly ScanDate { get; private set; }
    public long TotalScans { get; private set; }
    public long EligibleScans { get; private set; }
    public long BotScans { get; private set; }
    public DateTime UpdatedAt { get; private set; }

    public static ScanDailyAggregate Create(long organizationId, long qrCodeId, DateOnly date) =>
        new() { OrganizationId = organizationId, QrCodeId = qrCodeId, ScanDate = date };

    public void Add(long eligible, long bots, DateTime utcNow)
    {
        EligibleScans += eligible;
        BotScans += bots;
        TotalScans += eligible + bots;
        UpdatedAt = utcNow;
    }
}
