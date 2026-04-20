using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ClaudeUsageTaskbar.Models;
using ClaudeUsageTaskbar.Services;

namespace ClaudeUsageTaskbar.Tests.Services;

public class ClaudeApiServiceTests
{
    private static ClaudeApiService CreateService(HttpMessageHandler handler)
    {
        var client = new HttpClient(handler);
        return new ClaudeApiService(client);
    }

    [Fact]
    public async Task FetchUsageAsync_ParsesValidResponse()
    {
        var response = new ClaudeUsageResponse
        {
            FiveHour = new UsageBucket { Utilization = 72.0, ResetsAt = "2026-03-28T16:00:00Z" },
            SevenDay = new UsageBucket { Utilization = 45.0, ResetsAt = "2026-03-29T00:00:00Z" },
            TierName = "Pro",
        };

        var handler = new FakeHandler(JsonSerializer.Serialize(response), HttpStatusCode.OK);
        var service = CreateService(handler);

        var result = await service.FetchUsageAsync("org-123", "session-cookie");

        Assert.True(result.IsSuccess);
        Assert.Equal(0.72, result.Snapshot!.SessionUtilization);
        Assert.Equal(0.45, result.Snapshot.DailyUtilization);
        Assert.Equal("Pro", result.Snapshot.TierName);
    }

    [Fact]
    public async Task FetchUsageAsync_Returns401_SignalsSessionExpired()
    {
        var handler = new FakeHandler("Unauthorized", HttpStatusCode.Unauthorized);
        var service = CreateService(handler);

        var result = await service.FetchUsageAsync("org-123", "bad-cookie");

        Assert.False(result.IsSuccess);
        Assert.True(result.SessionExpired);
    }

    [Fact]
    public async Task FetchUsageAsync_NetworkError_ReturnsFailure()
    {
        var handler = new FakeHandler(throwException: new HttpRequestException("DNS failed"));
        var service = CreateService(handler);

        var result = await service.FetchUsageAsync("org-123", "cookie");

        Assert.False(result.IsSuccess);
        Assert.False(result.SessionExpired);
    }

    [Fact]
    public async Task FetchOrganizationsAsync_ParsesResponse()
    {
        var orgs = new[] { new ClaudeOrganization { Id = "org-abc", Name = "My Org" } };
        var handler = new FakeHandler(JsonSerializer.Serialize(orgs), HttpStatusCode.OK);
        var service = CreateService(handler);

        var result = await service.FetchOrganizationsAsync("session-cookie");

        Assert.NotNull(result);
        Assert.Single(result!);
        Assert.Equal("org-abc", result[0].Id);
    }

    private class FakeHandler : HttpMessageHandler
    {
        private readonly string? _content;
        private readonly HttpStatusCode _status;
        private readonly HttpRequestException? _exception;

        public FakeHandler(string content, HttpStatusCode status)
        {
            _content = content;
            _status = status;
        }

        public FakeHandler(HttpRequestException throwException)
        {
            _exception = throwException;
            _status = HttpStatusCode.OK;
        }

        protected override Task<HttpResponseMessage> SendAsync(
            HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (_exception != null) throw _exception;
            return Task.FromResult(new HttpResponseMessage(_status)
            {
                Content = new StringContent(_content ?? ""),
            });
        }
    }
}
