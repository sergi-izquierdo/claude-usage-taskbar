using System;
using ClaudeUsageTaskbar.Services;

namespace ClaudeUsageTaskbar.Tests.Services;

public class BrowserApiServiceTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public void Interpret_ValidBody_Succeeds()
    {
        var r = BrowserApiService.InterpretUsageResponse(200,
            """{"five_hour":null,"seven_day":{"utilization":63.0,"resets_at":"2026-11-18T20:00:00+00:00"}}""", Now);

        Assert.True(r.IsSuccess);
        Assert.False(r.Snapshot!.HasSessionLimit);
        Assert.Equal(0.63, r.Snapshot.DailyUtilization, 6);
    }

    [Fact]
    public void Interpret_401_IsSessionExpired()
    {
        var r = BrowserApiService.InterpretUsageResponse(401, """{"type":"error"}""", Now);
        Assert.True(r.SessionExpired);
        Assert.False(r.IsSuccess);
    }

    [Fact]
    public void Interpret_403WithJson_IsSessionExpired()
    {
        var r = BrowserApiService.InterpretUsageResponse(403,
            """{"type":"error","error":{"type":"permission_error"}}""", Now);
        Assert.True(r.SessionExpired);
    }

    [Fact]
    public void Interpret_403WithHtml_IsCloudflareNotExpiry()
    {
        var r = BrowserApiService.InterpretUsageResponse(403, "<!DOCTYPE html><title>Just a moment...</title>", Now);
        Assert.False(r.SessionExpired);
        Assert.False(r.IsSuccess);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(500)]
    [InlineData(429)]
    public void Interpret_TransientFailures_AreErrorsNotExpiry(int status)
    {
        var r = BrowserApiService.InterpretUsageResponse(status, null, Now);
        Assert.False(r.IsSuccess);
        Assert.False(r.SessionExpired);
        Assert.NotNull(r.Error);
    }

    [Fact]
    public void Interpret_GarbageBody_IsError()
    {
        var r = BrowserApiService.InterpretUsageResponse(200, "not json", Now);
        Assert.False(r.IsSuccess);
        Assert.NotNull(r.Error);
    }

    [Fact]
    public void ResponseShape_MarksNullBuckets()
    {
        var shape = BrowserApiService.ResponseShape("""{"five_hour":null,"seven_day":{"utilization":1},"tangelo":null}""");
        Assert.Equal("five_hour=null,seven_day,tangelo=null", shape);
    }

    [Fact]
    public void ResponseShape_IgnoresValues()
    {
        Assert.Equal(
            BrowserApiService.ResponseShape("""{"seven_day":{"utilization":1}}"""),
            BrowserApiService.ResponseShape("""{"seven_day":{"utilization":99}}"""));
    }
}
