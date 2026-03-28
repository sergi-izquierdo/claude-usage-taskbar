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

    public async Task<UsageFetchResult> FetchUsageAsync(string orgId, string sessionCookie)
    {
        try
        {
            var url = $"{BaseUrl}/api/organizations/{orgId}/usage";
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.Add("Cookie", $"sessionKey={sessionCookie}");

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
                SessionUtilization = data.SessionUtilization,
                DailyUtilization = data.DailyUtilization,
                SessionResetAt = ParseTimestamp(data.SessionResetAt),
                DailyResetAt = ParseTimestamp(data.DailyResetAt),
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

    public async Task<List<ClaudeOrganization>?> FetchOrganizationsAsync(string sessionCookie)
    {
        try
        {
            var request = new HttpRequestMessage(HttpMethod.Get, $"{BaseUrl}/api/organizations");
            request.Headers.Add("Cookie", $"sessionKey={sessionCookie}");

            var response = await _http.SendAsync(request);
            response.EnsureSuccessStatusCode();

            var json = await response.Content.ReadAsStringAsync();
            return JsonSerializer.Deserialize<List<ClaudeOrganization>>(json);
        }
        catch
        {
            return null;
        }
    }

    private static DateTimeOffset? ParseTimestamp(string? value)
    {
        if (string.IsNullOrEmpty(value)) return null;
        return DateTimeOffset.TryParse(value, out var result) ? result : null;
    }
}
