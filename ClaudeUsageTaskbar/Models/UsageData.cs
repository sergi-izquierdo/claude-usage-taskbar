using System;
using System.Text.Json.Serialization;

namespace ClaudeUsageTaskbar.Models;

public enum UsageLevel { Green, Yellow, Red }

public enum ThemeMode { FollowSystem, Dark, Light }

public enum ChartRange { Session, Day, Week }

public class UsageSnapshot
{
    public double SessionUtilization { get; set; }
    public double DailyUtilization { get; set; }
    public DateTimeOffset? SessionResetAt { get; set; }
    public DateTimeOffset? DailyResetAt { get; set; }
    public string? TierName { get; set; }
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;

    public static UsageLevel GetUsageLevel(double utilization) => utilization switch
    {
        < 0.60 => UsageLevel.Green,
        < 0.85 => UsageLevel.Yellow,
        _ => UsageLevel.Red,
    };
}

/// <summary>Raw JSON response from claude.ai/api/organizations/{orgId}/usage</summary>
public class ClaudeUsageResponse
{
    [JsonPropertyName("five_hour")]
    public UsageBucket? FiveHour { get; set; }

    [JsonPropertyName("seven_day")]
    public UsageBucket? SevenDay { get; set; }

    [JsonPropertyName("seven_day_sonnet")]
    public UsageBucket? SevenDaySonnet { get; set; }

    [JsonPropertyName("seven_day_opus")]
    public UsageBucket? SevenDayOpus { get; set; }

    [JsonPropertyName("tierName")]
    public string? TierName { get; set; }
}

public class UsageBucket
{
    [JsonPropertyName("utilization")]
    public double Utilization { get; set; }

    [JsonPropertyName("resets_at")]
    public string? ResetsAt { get; set; }
}

/// <summary>Raw JSON response from claude.ai/api/organizations</summary>
public class ClaudeOrganization
{
    [JsonPropertyName("uuid")]
    public string Id { get; set; } = "";

    [JsonPropertyName("name")]
    public string Name { get; set; } = "";
}

/// <summary>Stored session credentials</summary>
public class StoredSession
{
    public string OrganizationId { get; set; } = "";
    public string OrganizationName { get; set; } = "";
    public string Email { get; set; } = "";
    public string SessionCookie { get; set; } = "";
    public DateTimeOffset SavedAt { get; set; }
}
