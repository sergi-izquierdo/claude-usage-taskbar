using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using ClaudeUsageTaskbar.Models;

namespace ClaudeUsageTaskbar.Services;

public class UsageFetchResult
{
    public bool IsSuccess { get; init; }
    public bool SessionExpired { get; init; }
    public UsageSnapshot? Snapshot { get; init; }
    public string? Error { get; init; }
}

public class ClaudeApiService
{
    private const string BaseUrl = "https://claude.ai";
    private const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/130.0.0.0 Safari/537.36";

    private readonly HttpClient _http;

    public ClaudeApiService(HttpClient? httpClient = null)
    {
        _http = httpClient ?? new HttpClient();
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(UserAgent);
    }

    public async Task<UsageFetchResult> FetchUsageAsync(string orgId, string sessionCookie, string? allCookies = null)
    {
        try
        {
            var url = $"{BaseUrl}/api/organizations/{orgId}/usage";
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("Cookie", allCookies ?? $"sessionKey={sessionCookie}");
            request.Headers.Add("Accept", "application/json");
            request.Headers.Add("Referer", $"{BaseUrl}/");
            request.Headers.Add("Origin", BaseUrl);

            var response = await _http.SendAsync(request);

            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
                return new UsageFetchResult { SessionExpired = true };

            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            var data = JsonSerializer.Deserialize<ClaudeUsageResponse>(json);

            if (data == null)
                return new UsageFetchResult { Error = "Empty response" };

            var snapshot = new UsageSnapshot
            {
                SessionUtilization = (data.FiveHour?.Utilization ?? 0) / 100.0,
                DailyUtilization = (data.SevenDay?.Utilization ?? 0) / 100.0,
                SessionResetAt = ParseTimestamp(data.FiveHour?.ResetsAt),
                DailyResetAt = ParseTimestamp(data.SevenDay?.ResetsAt),
                TierName = data.TierName,
                Timestamp = DateTimeOffset.UtcNow,
            };

            return new UsageFetchResult { IsSuccess = true, Snapshot = snapshot };
        }
        catch (HttpRequestException ex)
        {
            return new UsageFetchResult { Error = ex.Message };
        }
        catch (Exception ex)
        {
            return new UsageFetchResult { Error = ex.Message };
        }
    }

    public async Task<List<ClaudeOrganization>?> FetchOrganizationsAsync(string sessionCookie, string? allCookies = null)
    {
        try
        {
            var request = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}/api/organizations");
            request.Headers.Add("Cookie", allCookies ?? $"sessionKey={sessionCookie}");
            request.Headers.Add("Accept", "application/json");
            request.Headers.Add("Referer", $"{BaseUrl}/");
            request.Headers.Add("Origin", BaseUrl);

            var response = await _http.SendAsync(request);
            var json = await response.Content.ReadAsStringAsync();
            System.Diagnostics.Debug.WriteLine($"[API] /api/organizations status={response.StatusCode} body={json[..Math.Min(500, json.Length)]}");
            LogToFile($"/api/organizations status={response.StatusCode} body={json[..Math.Min(500, json.Length)]}");

            response.EnsureSuccessStatusCode();
            return JsonSerializer.Deserialize<List<ClaudeOrganization>>(json);
        }
        catch (Exception ex)
        {
            LogToFile($"/api/organizations EXCEPTION: {ex.Message}");
            return null;
        }
    }

    private static void LogToFile(string msg)
    {
        try
        {
            var path = System.IO.Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "claude-usage-taskbar", "debug.log");
            System.IO.File.AppendAllText(path, $"[{DateTime.Now:HH:mm:ss.fff}] [API] {msg}\n");
        }
        catch { }
    }

    private static DateTimeOffset? ParseTimestamp(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        return DateTimeOffset.TryParse(value, out var result) ? result : null;
    }
}
