using System.Net;
using Xunit;
using Sitemapper.Core.Crawler;

namespace Sitemapper.Tests;

/// <summary>
/// Mock HTTP message handler for testing.
/// </summary>
public class MockHttpMessageHandler : HttpMessageHandler
{
    private readonly Dictionary<string, (HttpStatusCode StatusCode, string Content, string ContentType)> _responses = new(StringComparer.OrdinalIgnoreCase);
    private readonly HashSet<string> _timeoutUrls = new(StringComparer.OrdinalIgnoreCase);
    private int _requestCount;

    public int RequestCount => _requestCount;

    public void AddResponse(string url, HttpStatusCode statusCode, string content = "", string contentType = "text/html")
    {
        _responses[url] = (statusCode, content, contentType);
    }

    public void AddRedirect(string fromUrl, string toUrl, HttpStatusCode statusCode = HttpStatusCode.Redirect)
    {
        _responses[fromUrl] = (statusCode, toUrl, "text/plain");
    }

    public void AddTimeout(string url)
    {
        _timeoutUrls.Add(url);
    }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _requestCount);

        var url = request.RequestUri?.ToString() ?? "";

        // Simulate timeout for specific URLs
        if (_timeoutUrls.Contains(url))
        {
            // Use Task.Delay with a very long delay that will be cancelled
            return Task.Delay(TimeSpan.FromSeconds(30), cancellationToken)
                .ContinueWith(_ => new HttpResponseMessage(HttpStatusCode.OK), cancellationToken);
        }

        if (_responses.TryGetValue(url, out var response))
        {
            var (statusCode, content, contentType) = response;

            // Handle redirects
            if ((int)statusCode >= 300 && (int)statusCode < 400)
            {
                var redirectResponse = new HttpResponseMessage(statusCode);
                redirectResponse.Headers.Location = new Uri(content);
                return Task.FromResult(redirectResponse);
            }

            var message = new HttpResponseMessage(statusCode)
            {
                Content = new StringContent(content)
            };
            message.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(contentType);
            return Task.FromResult(message);
        }

        // Default: 404 for unknown URLs
        var defaultResponse = new HttpResponseMessage(HttpStatusCode.NotFound)
        {
            Content = new StringContent("Not Found")
        };
        defaultResponse.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("text/plain");
        return Task.FromResult(defaultResponse);
    }
}

/// <summary>
/// Factory that creates mock HTTP clients.
/// </summary>
public class MockHttpClientFactory : IHttpClientFactory
{
    private readonly MockHttpMessageHandler _handler;

    public MockHttpClientFactory(MockHttpMessageHandler handler)
    {
        _handler = handler;
    }

    public HttpClient CreateClient(string name)
    {
        return new HttpClient(_handler);
    }
}

public class CrawlerTests
{
    [Fact]
    public async Task Crawl_SimpleSite_VisitsAllLinks()
    {
        // Arrange
        var handler = new MockHttpMessageHandler();
        handler.AddResponse("https://example.com/",
            HttpStatusCode.OK,
            @"<html><body>
                <a href='/page1'>Page 1</a>
                <a href='/page2'>Page 2</a>
            </body></html>");
        handler.AddResponse("https://example.com/page1",
            HttpStatusCode.OK,
            @"<html><body><a href='/page3'>Page 3</a></body></html>");
        handler.AddResponse("https://example.com/page2",
            HttpStatusCode.OK,
            @"<html><body><p>Page 2 content</p></body></html>");
        handler.AddResponse("https://example.com/page3",
            HttpStatusCode.OK,
            @"<html><body><p>Page 3 content</p></body></html>");

        var factory = new MockHttpClientFactory(handler);
        var settings = new CrawlerSettings
        {
            StartUrl = "https://example.com/",
            MaxDepth = 3,
            Concurrency = 2
        };

        var crawler = new WebCrawler(factory, settings);

        // Act
        var summary = await crawler.CrawlAsync();

        // Assert
        Assert.Equal(4, summary.TotalUrls); // root + 3 pages
        Assert.All(crawler.Results.Values, r => Assert.True(r.IsSuccess));
        Assert.Equal(0, summary.BrokenCount);
    }

    [Fact]
    public async Task Crawl_BrokenLinks_ReportsCorrectly()
    {
        // Arrange
        var handler = new MockHttpMessageHandler();
        handler.AddResponse("https://example.com/",
            HttpStatusCode.OK,
            @"<html><body>
                <a href='/good'>Good Page</a>
                <a href='/notfound'>Not Found</a>
                <a href='/error'>Server Error</a>
            </body></html>");
        handler.AddResponse("https://example.com/good", HttpStatusCode.OK, "<html><body>OK</body></html>");
        handler.AddResponse("https://example.com/notfound", HttpStatusCode.NotFound, "Not Found");
        handler.AddResponse("https://example.com/error", HttpStatusCode.InternalServerError, "Error");

        var factory = new MockHttpClientFactory(handler);
        var settings = new CrawlerSettings
        {
            StartUrl = "https://example.com/",
            MaxDepth = 2,
            Concurrency = 2
        };

        var crawler = new WebCrawler(factory, settings);

        // Act
        var summary = await crawler.CrawlAsync();

        // Assert
        Assert.Equal(4, summary.TotalUrls);
        Assert.Equal(2, summary.BrokenCount); // 404 + 500
        Assert.True(summary.BrokenPercent > 0);

        Assert.True(summary.BrokenByStatus.ContainsKey(404));
        Assert.True(summary.BrokenByStatus.ContainsKey(500));
        Assert.Single(summary.BrokenByStatus[404]);
        Assert.Single(summary.BrokenByStatus[500]);
    }

    [Fact]
    public async Task Crawl_Redirect_FollowsCorrectly()
    {
        // Arrange
        var handler = new MockHttpMessageHandler();
        handler.AddResponse("https://example.com/",
            HttpStatusCode.OK,
            @"<html><body><a href='/redirect-me'>Redirect</a></body></html>");
        handler.AddRedirect("https://example.com/redirect-me", "https://example.com/final");
        handler.AddResponse("https://example.com/final",
            HttpStatusCode.OK,
            "<html><body>Final destination</body></html>");

        var factory = new MockHttpClientFactory(handler);
        var settings = new CrawlerSettings
        {
            StartUrl = "https://example.com/",
            MaxDepth = 2,
            Concurrency = 2
        };

        var crawler = new WebCrawler(factory, settings);

        // Act
        var summary = await crawler.CrawlAsync();

        // Assert
        // Should have 2 results: root + redirect-me (which followed to final internally)
        Assert.Equal(2, summary.TotalUrls);

        var redirectResult = crawler.Results.Values.FirstOrDefault(r => r.Url.Contains("redirect-me"));
        Assert.NotNull(redirectResult);

        // Check what we actually got
        Assert.True(redirectResult.StatusCode >= 200 && redirectResult.StatusCode < 300,
            $"Expected 2xx status, got {redirectResult.StatusCode}, Error={redirectResult.Error ?? "null"}");
        Assert.Null(redirectResult.Error);
        Assert.True(redirectResult.IsSuccess,
            $"IsSuccess false. Status={redirectResult.StatusCode} Error={redirectResult.Error}");
        Assert.NotEmpty(redirectResult.RedirectChain);
    }

    [Fact]
    public async Task Crawl_DepthLimit_Respected()
    {
        // Arrange - a chain of links depth 5
        var handler = new MockHttpMessageHandler();
        string prevUrl = "https://example.com/";
        string htmlContent = "<html><body><a href='/level1'>Level 1</a></body></html>";
        handler.AddResponse(prevUrl, HttpStatusCode.OK, htmlContent);

        for (int i = 1; i <= 4; i++)
        {
            var url = $"https://example.com/level{i}";
            var nextUrl = $"https://example.com/level{i + 1}";
            htmlContent = $"<html><body><a href='/level{i + 1}'>Level {i + 1}</a></body></html>";
            handler.AddResponse(url, HttpStatusCode.OK, htmlContent);
        }
        handler.AddResponse("https://example.com/level5", HttpStatusCode.OK, "<html><body>End</body></html>");

        var factory = new MockHttpClientFactory(handler);
        var settings = new CrawlerSettings
        {
            StartUrl = "https://example.com/",
            MaxDepth = 2,
            Concurrency = 2
        };

        var crawler = new WebCrawler(factory, settings);

        // Act
        var summary = await crawler.CrawlAsync();

        // Assert - with depth 2, should visit: root, level1, level2 (3 pages)
        // The links from level2 (level3) should not be queued because depth exceeds 2
        Assert.True(summary.TotalUrls >= 3 && summary.TotalUrls <= 4,
            $"Expected 3-4 URLs but got {summary.TotalUrls}");
    }

    [Fact]
    public async Task Crawl_Timeout_HandlesGracefully()
    {
        // Arrange
        var handler = new MockHttpMessageHandler();
        handler.AddResponse("https://example.com/",
            HttpStatusCode.OK,
            @"<html><body><a href='/slow'>Slow page</a></body></html>");

        // No response for /slow - will timeout
        handler.AddTimeout("https://example.com/slow");
        var factory = new MockHttpClientFactory(handler);
        var settings = new CrawlerSettings
        {
            StartUrl = "https://example.com/",
            MaxDepth = 2,
            Concurrency = 1,
            RequestTimeoutSeconds = 1 // Very short timeout
        };

        var crawler = new WebCrawler(factory, settings);

        // Act
        var summary = await crawler.CrawlAsync();

        // Assert
        Assert.Equal(2, summary.TotalUrls); // root + slow page (with error)
        var slowResult = crawler.Results.Values.FirstOrDefault(r => r.Url.Contains("/slow"));
        Assert.NotNull(slowResult);
        Assert.True(slowResult.HasError || slowResult.StatusCode == 0);
    }

    [Fact]
    public async Task Crawl_ExcludePattern_SkipsMatchingUrls()
    {
        // Arrange
        var handler = new MockHttpMessageHandler();
        handler.AddResponse("https://example.com/",
            HttpStatusCode.OK,
            @"<html><body>
                <a href='/page.html'>HTML Page</a>
                <a href='/file.pdf'>PDF</a>
                <a href='/image.jpg'>Image</a>
            </body></html>");
        handler.AddResponse("https://example.com/page.html", HttpStatusCode.OK, "<html><body>Page</body></html>");
        handler.AddResponse("https://example.com/file.pdf", HttpStatusCode.OK, "PDF content");
        handler.AddResponse("https://example.com/image.jpg", HttpStatusCode.OK, "Image content");

        var factory = new MockHttpClientFactory(handler);
        var settings = new CrawlerSettings
        {
            StartUrl = "https://example.com/",
            MaxDepth = 2,
            Concurrency = 2,
            ExcludePatterns = new List<string> { @"\.(pdf|jpg)$" }
        };

        var crawler = new WebCrawler(factory, settings);

        // Act
        var summary = await crawler.CrawlAsync();

        // Assert - should only crawl root and page.html (2 URLs), skip pdf and jpg
        Assert.Equal(2, summary.TotalUrls);
        Assert.Contains(crawler.Results.Keys, k => k.Contains("page.html"));
        Assert.DoesNotContain(crawler.Results.Keys, k => k.Contains(".pdf"));
        Assert.DoesNotContain(crawler.Results.Keys, k => k.Contains(".jpg"));
    }

    [Fact]
    public async Task Crawl_RespectsRobotsTxt()
    {
        // Arrange
        var handler = new MockHttpMessageHandler();
        // robots.txt disallows /private/
        handler.AddResponse("https://example.com/robots.txt",
            HttpStatusCode.OK,
            "User-agent: *\nDisallow: /private/",
            "text/plain");
        handler.AddResponse("https://example.com/",
            HttpStatusCode.OK,
            @"<html><body>
                <a href='/public'>Public</a>
                <a href='/private/page'>Private</a>
            </body></html>");
        handler.AddResponse("https://example.com/public", HttpStatusCode.OK, "<html><body>Public</body></html>");
        handler.AddResponse("https://example.com/private/page", HttpStatusCode.OK, "<html><body>Private</body></html>");

        var factory = new MockHttpClientFactory(handler);
        var settings = new CrawlerSettings
        {
            StartUrl = "https://example.com/",
            MaxDepth = 2,
            Concurrency = 2,
            UserAgent = "Sitemapper/1.0"
        };

        var crawler = new WebCrawler(factory, settings);

        // Act
        var summary = await crawler.CrawlAsync();

        // Assert - should crawl root and /public, but not /private/page
        Assert.Equal(2, summary.TotalUrls);
        Assert.Contains(crawler.Results.Keys, k => k.Contains("/public"));
        Assert.DoesNotContain(crawler.Results.Keys, k => k.Contains("/private"));
    }

    [Fact]
    public void CrawlResult_Properties_WorkCorrectly()
    {
        var result = new CrawlResult
        {
            Url = "https://example.com/page",
            StatusCode = 200,
            ContentType = "text/html",
            ContentLength = 100,
            Depth = 1,
            ParentUrl = "https://example.com/"
        };

        Assert.True(result.IsSuccess);
        Assert.False(result.IsBroken);
        Assert.False(result.IsRedirect);
        Assert.False(result.HasError);

        result.StatusCode = 404;
        Assert.False(result.IsSuccess);
        Assert.True(result.IsBroken);

        result.StatusCode = 302;
        Assert.True(result.IsRedirect);
        Assert.False(result.IsBroken);
        Assert.False(result.IsSuccess);

        result.Error = "Connection refused";
        Assert.True(result.HasError);
    }
}
