using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace ClaudeUsageTaskbar.Models;

public enum UsageLevel { Green, Yellow, Red }

public enum ThemeMode { FollowSystem, Dark, Light }

public enum ChartRange { Session, Day, Week }

public enum LimitKind { Session, Weekly }

public class UsageSnapshot
{
    public static readonly TimeSpan SessionWindow = TimeSpan.FromHours(5);
    public static readonly TimeSpan WeeklyWindow = TimeSpan.FromDays(7);

    public double SessionUtilization { get; set; }

    /// <summary>
    /// Weekly (seven_day) utilization. The "Daily" name is historical and kept
    /// so usage-history.json files written by older versions still load.
    /// </summary>
    public double DailyUtilization { get; set; }

    public DateTimeOffset? SessionResetAt { get; set; }
    public DateTimeOffset? DailyResetAt { get; set; }
    public string? TierName { get; set; }
    public DateTimeOffset Timestamp { get; set; } = DateTimeOffset.UtcNow;

    /// <summary>
    /// False when the API reports no five_hour bucket at all, i.e. the plan has
    /// no 5-hour session limit. Defaults to true so history cached by older
    /// versions (which lack this field) keeps its previous meaning.
    /// </summary>
    public bool HasSessionLimit { get; set; } = true;

    /// <summary>False when the API reports no seven_day bucket (plan without a weekly limit).</summary>
    public bool HasWeeklyLimit { get; set; } = true;

    private List<ScopedLimit> _scopedLimits = new();

    /// <summary>
    /// Limits scoped to one model or surface (e.g. a weekly "Fable" allowance),
    /// from the API's limits[] list. Never null: older cached snapshots lack it.
    /// </summary>
    public List<ScopedLimit> ScopedLimits
    {
        get => _scopedLimits;
        set => _scopedLimits = value ?? new();
    }

    /// <summary>
    /// The limit the tray icon shows: the session limit when the plan has one,
    /// otherwise the weekly limit. Null when no limit applies.
    /// </summary>
    [JsonIgnore]
    public LimitKind? PrimaryLimit =>
        HasSessionLimit ? LimitKind.Session
        : HasWeeklyLimit ? LimitKind.Weekly
        : null;

    [JsonIgnore]
    public double PrimaryUtilization => PrimaryLimit switch
    {
        LimitKind.Session => SessionUtilization,
        LimitKind.Weekly => DailyUtilization,
        _ => 0,
    };

    /// <summary>
    /// Utilization (0..1) to a whole percent. Rounds instead of truncating:
    /// 29 / 100.0 * 100 is 28.999..., which a plain (int) cast shows as 28%.
    /// </summary>
    public static int ToPercent(double utilization) => (int)Math.Round(utilization * 100);

    public static UsageLevel GetUsageLevel(double utilization) => utilization switch
    {
        < 0.60 => UsageLevel.Green,
        < 0.85 => UsageLevel.Yellow,
        _ => UsageLevel.Red,
    };

    /// <summary>
    /// Maps the raw /usage response. A bucket that is null (as opposed to present
    /// with 0% and no reset time, which just means no window has started yet)
    /// means that limit does not apply to the account's plan.
    /// </summary>
    public static UsageSnapshot FromResponse(ClaudeUsageResponse data, DateTimeOffset now) => new()
    {
        HasSessionLimit = data.FiveHour != null,
        HasWeeklyLimit = data.SevenDay != null,
        SessionUtilization = (data.FiveHour?.Utilization ?? 0) / 100.0,
        DailyUtilization = (data.SevenDay?.Utilization ?? 0) / 100.0,
        SessionResetAt = ParseTimestamp(data.FiveHour?.ResetsAt),
        DailyResetAt = ParseTimestamp(data.SevenDay?.ResetsAt),
        TierName = data.TierName,
        Timestamp = now,
        ScopedLimits = ParseScopedLimits(data.Limits, data.WeeklyScopedShares),
    };

    /// <summary>
    /// Reads the scoped entries of the API's limits[] list. The format is
    /// undocumented, so every field is optional and an entry with an unexpected
    /// shape is skipped instead of failing the whole poll. Unscoped entries
    /// (weekly_all) are skipped too: seven_day already covers them.
    /// </summary>
    public static List<ScopedLimit> ParseScopedLimits(JsonElement? limits, JsonElement? shares)
    {
        var result = new List<ScopedLimit>();
        if (limits is not { ValueKind: JsonValueKind.Array } list) return result;

        var index = -1;
        foreach (var item in list.EnumerateArray())
        {
            index++;
            try
            {
                if (item.ValueKind != JsonValueKind.Object) continue;
                var name = ScopeName(item);
                var percent = GetDouble(item, "percent");
                if (name == null || percent == null) continue;

                var limit = new ScopedLimit
                {
                    Name = name,
                    Group = GetString(item, "group") ?? "",
                    Utilization = percent.Value / 100.0,
                    ResetAt = ParseTimestamp(GetString(item, "resets_at")),
                    IsActive = item.TryGetProperty("is_active", out var active) && active.ValueKind == JsonValueKind.True,
                };

                // weekly_scoped_shares links back by index: how much of the overall
                // weekly limit this model has used, and how much it may use at most.
                if (shares is { ValueKind: JsonValueKind.Array } shareList)
                {
                    foreach (var share in shareList.EnumerateArray())
                    {
                        if (share.ValueKind != JsonValueKind.Object || GetDouble(share, "limit_index") != index) continue;
                        limit.ShareOfWeekly = GetDouble(share, "used_percent_of_weekly") / 100.0;
                        limit.AllowanceOfWeekly = GetDouble(share, "allowance_percent_of_weekly") / 100.0;
                        break;
                    }
                }

                result.Add(limit);
            }
            catch
            {
                // Unexpected shape for this one entry: skip it, keep the rest.
            }
        }
        return result;
    }

    private static string? ScopeName(JsonElement limit)
    {
        if (!limit.TryGetProperty("scope", out var scope) || scope.ValueKind != JsonValueKind.Object)
            return null;

        foreach (var key in new[] { "model", "surface" })
        {
            if (!scope.TryGetProperty(key, out var target)) continue;
            var name = target.ValueKind switch
            {
                JsonValueKind.String => target.GetString(),
                JsonValueKind.Object => GetString(target, "display_name") ?? GetString(target, "id"),
                _ => null,
            };
            if (!string.IsNullOrWhiteSpace(name)) return name.Trim();
        }
        return null;
    }

    private static string? GetString(JsonElement obj, string property) =>
        obj.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static double? GetDouble(JsonElement obj, string property) =>
        obj.TryGetProperty(property, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetDouble() : null;

    /// <summary>True when both snapshots would plot identically on the chart.</summary>
    public bool HasSameValuesAs(UsageSnapshot other) =>
        SessionUtilization.Equals(other.SessionUtilization)
        && DailyUtilization.Equals(other.DailyUtilization)
        && HasSessionLimit == other.HasSessionLimit
        && HasWeeklyLimit == other.HasWeeklyLimit
        && ScopedLimits.Count == other.ScopedLimits.Count
        && ScopedLimits.Zip(other.ScopedLimits).All(p =>
            p.First.Name == p.Second.Name && p.First.Utilization.Equals(p.Second.Utilization));

    private static DateTimeOffset? ParseTimestamp(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        return DateTimeOffset.TryParse(value, out var result) ? result : null;
    }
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

    /// <summary>Newer list of all limits, including model-scoped ones. Kept raw: the format is undocumented.</summary>
    [JsonPropertyName("limits")]
    public JsonElement? Limits { get; set; }

    [JsonPropertyName("weekly_scoped_shares")]
    public JsonElement? WeeklyScopedShares { get; set; }
}

/// <summary>A limit that applies to one model or surface only, e.g. the weekly Fable allowance.</summary>
public class ScopedLimit
{
    /// <summary>Display name from the API, e.g. "Fable".</summary>
    public string Name { get; set; } = "";

    /// <summary>API group, e.g. "weekly". Decides which window the pace is measured against.</summary>
    public string Group { get; set; } = "";

    /// <summary>Used share of this limit's own allowance (0..1).</summary>
    public double Utilization { get; set; }

    public DateTimeOffset? ResetAt { get; set; }

    /// <summary>Raw is_active flag from the API (meaning not documented).</summary>
    public bool IsActive { get; set; }

    /// <summary>How much of the overall weekly limit this scope has used (0..1), when reported.</summary>
    public double? ShareOfWeekly { get; set; }

    /// <summary>How much of the overall weekly limit this scope may use at most (0..1), when reported.</summary>
    public double? AllowanceOfWeekly { get; set; }

    [JsonIgnore]
    public bool IsWeekly => Group.Equals("weekly", StringComparison.OrdinalIgnoreCase);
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
