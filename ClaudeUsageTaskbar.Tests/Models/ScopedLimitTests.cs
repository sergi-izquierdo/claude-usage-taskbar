using System;
using System.Linq;
using System.Text.Json;
using ClaudeUsageTaskbar.Helpers;
using ClaudeUsageTaskbar.Models;
using ClaudeUsageTaskbar.ViewModels;

namespace ClaudeUsageTaskbar.Tests.Models;

public class ScopedLimitTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 15, 16, 23, 0, TimeSpan.Zero);

    // Trimmed from a real /usage response (2026-11-15).
    private const string RealResponse = """
        {"five_hour":null,
         "seven_day":{"utilization":63.0,"resets_at":"2026-11-18T19:59:59.687863+00:00","limit_dollars":null},
         "seven_day_opus":null,"seven_day_sonnet":null,"pace":null,"indicator":null,
         "limits":[
           {"kind":"weekly_all","group":"weekly","percent":63,"severity":"normal","resets_at":"2026-11-18T19:59:59.687863+00:00","scope":null,"is_active":true},
           {"kind":"weekly_scoped","group":"weekly","percent":36,"severity":"normal","resets_at":"2026-11-18T19:59:59.687984+00:00","scope":{"model":{"id":null,"display_name":"Fable"},"surface":null},"is_active":false}],
         "weekly_scoped_shares":[{"limit_index":1,"used_percent_of_weekly":18,"allowance_percent_of_weekly":50}]}
        """;

    private static UsageSnapshot FromJson(string json) =>
        UsageSnapshot.FromResponse(JsonSerializer.Deserialize<ClaudeUsageResponse>(json)!, Now);

    [Fact]
    public void RealResponse_YieldsOneFableLimitWithShares()
    {
        var snap = FromJson(RealResponse);

        var fable = Assert.Single(snap.ScopedLimits);
        Assert.Equal("Fable", fable.Name);
        Assert.Equal(0.36, fable.Utilization, 6);
        Assert.True(fable.IsWeekly);
        Assert.False(fable.IsActive);
        Assert.NotNull(fable.ResetAt);
        Assert.Equal(0.18, fable.ShareOfWeekly!.Value, 6);
        Assert.Equal(0.50, fable.AllowanceOfWeekly!.Value, 6);
    }

    [Fact]
    public void MissingLimitsList_MeansNoScopedLimits()
    {
        var snap = FromJson("""{"five_hour":null,"seven_day":{"utilization":1.0}}""");
        Assert.Empty(snap.ScopedLimits);
    }

    [Theory]
    [InlineData("""{"limits":null}""")]
    [InlineData("""{"limits":"oops"}""")]
    [InlineData("""{"limits":[1,"x",null,{"percent":"high","scope":{"model":{"display_name":"Fable"}}}]}""")]
    [InlineData("""{"limits":[{"scope":{"model":{"display_name":"Fable"}}}]}""")]
    public void MalformedEntries_AreSkippedWithoutFailingThePoll(string json)
    {
        var snap = FromJson(json);
        Assert.Empty(snap.ScopedLimits);
    }

    [Fact]
    public void SurfaceScopeAsString_IsAccepted()
    {
        var snap = FromJson("""{"limits":[{"group":"weekly","percent":12,"scope":{"model":null,"surface":"Claude Code"}}]}""");
        Assert.Equal("Claude Code", Assert.Single(snap.ScopedLimits).Name);
    }

    [Fact]
    public void ScopedLimitChange_IsNotMergedInHistory()
    {
        var a = FromJson(RealResponse);
        var b = FromJson(RealResponse.Replace("\"percent\":36", "\"percent\":37"));
        Assert.False(a.HasSameValuesAs(b));
        Assert.True(a.HasSameValuesAs(FromJson(RealResponse)));
    }

    [Fact]
    public void CachedSnapshot_RoundTripsScopedLimits_AndLegacyNullBecomesEmpty()
    {
        var json = JsonSerializer.Serialize(FromJson(RealResponse));
        Assert.Equal("Fable", JsonSerializer.Deserialize<UsageSnapshot>(json)!.ScopedLimits[0].Name);

        var legacy = JsonSerializer.Deserialize<UsageSnapshot>("""{"DailyUtilization":0.3,"ScopedLimits":null}""")!;
        Assert.NotNull(legacy.ScopedLimits);
        Assert.Empty(legacy.ScopedLimits);
    }

    [Fact]
    public void TrayTooltip_ShowsFableOnHover()
    {
        var text = TrayIconManager.BuildTooltip(FromJson(RealResponse), Now, stale: false, lastSuccess: Now);

        Assert.Equal(
            "Claude Usage\nWeekly: 63% (resets in 3d 3h)\nFable: 36%\nNo 5-hour limit on this plan",
            text);
    }

    [Fact]
    public void TrayTooltip_FableWithDifferentReset_ShowsItsOwnCountdown()
    {
        var snap = FromJson(RealResponse);
        snap.ScopedLimits[0].ResetAt = Now.AddHours(5);

        var text = TrayIconManager.BuildTooltip(snap, Now, stale: false, lastSuccess: Now);

        Assert.Contains("Fable: 36% (resets in 5h 0m)", text);
    }

    [Fact]
    public void TrayTooltip_WhenTight_DropsTheNoteBeforeTruncating()
    {
        var snap = FromJson(RealResponse);
        snap.ScopedLimits.Add(new ScopedLimit { Name = "Some Very Long Model Name", Utilization = 0.5, Group = "weekly" });
        snap.ScopedLimits.Add(new ScopedLimit { Name = "Another Long Model Name", Utilization = 0.5, Group = "weekly" });

        var text = TrayIconManager.BuildTooltip(snap, Now, stale: true, lastSuccess: Now.AddMinutes(-30));

        Assert.True(text.Length <= 127, $"{text.Length} chars");
        Assert.DoesNotContain("No 5-hour limit", text);
        Assert.Contains("Fable: 36%", text);
        Assert.EndsWith("Offline, updated 30m ago", text);
    }

    [Fact]
    public void Flyout_ShowsFableAsASecondBarWithExplanatoryTooltip()
    {
        var vm = new FlyoutViewModel();
        vm.Update(FromJson(RealResponse), Now);

        Assert.True(vm.HasScopedLimits);
        var row = Assert.Single(vm.ScopedLimits);
        Assert.Equal("FABLE", row.Label);
        Assert.Equal(36, row.Percent);
        Assert.True(row.HasPace);
        Assert.Contains("36% of the Fable allowance used", row.Tooltip);
        Assert.Contains("Fable has used 18% of your weekly limit (it can use up to 50%)", row.Tooltip);
        Assert.Contains("of the week elapsed", row.Tooltip);
        Assert.StartsWith("Fable: at this pace", row.Projection);
        Assert.Equal("3d 3h", row.ResetText);
    }

    [Fact]
    public void Flyout_UpdatesRowsInPlace_SoOpenTooltipsSurvive()
    {
        var vm = new FlyoutViewModel();
        vm.Update(FromJson(RealResponse), Now);
        var row = vm.ScopedLimits[0];

        vm.Update(FromJson(RealResponse.Replace("\"percent\":36", "\"percent\":40")), Now.AddMinutes(1));

        Assert.Same(row, vm.ScopedLimits[0]);
        Assert.Equal(40, row.Percent);
    }

    [Fact]
    public void Flyout_LimitDisappearing_RemovesTheRow()
    {
        var vm = new FlyoutViewModel();
        vm.Update(FromJson(RealResponse), Now);
        vm.Update(FromJson("""{"five_hour":null,"seven_day":{"utilization":63.0}}"""), Now);

        Assert.Empty(vm.ScopedLimits);
        Assert.False(vm.HasScopedLimits);
    }
}
