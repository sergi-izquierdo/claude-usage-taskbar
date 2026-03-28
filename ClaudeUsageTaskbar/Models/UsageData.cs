using System;
using System.Text.Json.Serialization;

namespace ClaudeUsageTaskbar.Models;

public enum UsageLevel { Green, Yellow, Red }

public enum DisplayMode { Minimal, CompactBars, Rich }

public enum TaskbarPosition { Left, Right }

public enum ThemeMode { FollowSystem, Dark, Light }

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
    [JsonPropertyName("sessionUtilization")]
    public double SessionUtilization { get; set; }

    [JsonPropertyName("dailyUtilization")]
    public double DailyUtilization { get; set; }

    [JsonPropertyName("sessionResetAt")]
    public string? SessionResetAt { get; set; }

    [JsonPropertyName("dailyResetAt")]
    public string? DailyResetAt { get; set; }

    [JsonPropertyName("tierName")]
    public string? TierName { get; set; }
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
