using System.Collections.Concurrent;
using System.Net;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace Sitemapper.Core.Crawler;

/// <summary>
/// Configuration for the web crawler.
/// </summary>
public class CrawlerSettings
{
    public string StartUrl { get; set; } = string.Empty;
    public int MaxDepth { get; set; } = 3;
    public int Concurrency { get; set; } = 5;
    public string UserAgent { get; set; } = "Sitemapper/1.0";
    public int RequestTimeoutSeconds { get; set; } = 30;
    public int MaxRedirects { get; set; } = 5;
    public List<string> ExcludePatterns { get; set; } = new();
    public List<string> DomainWhitelist { get; set; } = new();
    public bool GenerateSitemap { get; set; } = true;
    public bool FollowExternalLinks { get; set; }
    public int MaxUrls { get; set; } = 10000;
}

/// <summary>
/// Async HTTP web crawler with configurable depth, concurrency, and error handling.
/// </summary>
public class WebCrawler
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly CrawlerSettings _settings;
    private readonly ConcurrentDictionary<string, CrawlResult> _results = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentQueue<(string Url, int Depth, string? Parent)> _queue = new();
    private readonly SemaphoreSlim _semaphore;
    private readonly CancellationTokenSource _cts;
    private readonly HashSet<string> _discovered = new(StringComparer.OrdinalIgnoreCase);
    private int _totalProcessed;
    private int _inFlight;
    private DateTime _startTime;
    private string? _robotsTxtContent;

    public IReadOnlyDictionary<string, CrawlResult> Results => _results;
    public int TotalProcessed => _totalProcessed;
    public TimeSpan Elapsed => DateTime.UtcNow - _startTime;

    public event Action<CrawlResult>? OnUrlCrawled;
    public event Action<string, Exception>? OnError;

    public WebCrawler(IHttpClientFactory httpClientFactory, CrawlerSettings settings)
    {
        _httpClientFactory = httpClientFactory ?? throw new ArgumentNullException(nameof(httpClientFactory));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _semaphore = new SemaphoreSlim(settings.Concurrency, settings.Concurrency);
        _cts = new CancellationTokenSource();
    }

    /// <summary>
    /// Runs the crawl operation.
    /// </summary>
    public async Task<CrawlSummary> CrawlAsync()
    {
        _startTime = DateTime.UtcNow;
        _results.Clear();
        _queue.Clear();
        _discovered.Clear();
        _totalProcessed = 0;

        // Normalize the start URL
        var startUrl = UrlNormalizer.Normalize(_settings.StartUrl);
        if (string.IsNullOrEmpty(startUrl))
            throw new ArgumentException("Invalid start URL");

        _discovered.Add(startUrl);
        _queue.Enqueue((startUrl, 0, null));

        // Fetch robots.txt
        await FetchRobotsTxtAsync(startUrl);

        // Start the concurrent crawling
        var tasks = new List<Task>();
        for (int i = 0; i < _settings.Concurrency; i++)
        {
            tasks.Add(ProcessQueueAsync());
        }

        await Task.WhenAll(tasks);

        var summary = BuildSummary();
        return summary;
    }

    private async Task ProcessQueueAsync()
    {
        while (!_cts.Token.IsCancellationRequested)
        {
            if (!_queue.TryDequeue(out var item))
            {
                // Queue temporarily empty — wait for new items or completion signal
                try { await Task.Delay(200, _cts.Token); }
                catch { break; }
                continue;
            }

            Interlocked.Increment(ref _inFlight);
            await _semaphore.WaitAsync(_cts.Token);
            try
            {
                var result = await CrawlUrlAsync(item.Url, item.Depth, item.Parent);
                Interlocked.Increment(ref _totalProcessed);
                _results.TryAdd(item.Url, result);
                OnUrlCrawled?.Invoke(result);

                // If success and not at max depth, discover more links
                if (result.IsSuccess && item.Depth < _settings.MaxDepth && _results.Count < _settings.MaxUrls)
                {
                    var content = await FetchContentAsync(item.Url);
                    var links = UrlNormalizer.ExtractLinks(content, item.Url);

                    foreach (var link in links)
                    {
                        if (_results.Count >= _settings.MaxUrls)
                            break;

                        var normalized = UrlNormalizer.Normalize(link);
                        if (string.IsNullOrEmpty(normalized))
                            continue;

                        // Check exclude patterns
                        if (UrlNormalizer.MatchesExcludePattern(normalized, _settings.ExcludePatterns))
                            continue;

                        // Check domain whitelist
                        if (_settings.DomainWhitelist.Count > 0)
                        {
                            var domain = UrlNormalizer.GetDomain(normalized);
                            if (!_settings.DomainWhitelist.Contains(domain, StringComparer.OrdinalIgnoreCase))
                                continue;
                        }

                        // Check robots.txt
                        if (_robotsTxtContent != null)
                        {
                            var (allowed, _) = UrlNormalizer.CheckRobotsTxt(normalized, _robotsTxtContent, _settings.UserAgent);
                            if (!allowed)
                                continue;
                        }

                        // Add to queue if not already discovered
                        if (_discovered.Add(normalized))
                        {
                            var isExternal = !UrlNormalizer.IsSameDomain(normalized, _settings.StartUrl);
                            if (!isExternal || _settings.FollowExternalLinks)
                            {
                                _queue.Enqueue((normalized, item.Depth + 1, item.Url));
                            }
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                OnError?.Invoke($"Error processing {item.Url}", ex);
            }
            finally
            {
                _semaphore.Release();
                // New URLs are enqueued above (inside the try block) before we reach here.
                // If queue is empty AND no workers remain in-flight, the crawl is complete.
                if (Interlocked.Decrement(ref _inFlight) == 0 && _queue.IsEmpty)
                {
                    _cts.Cancel();
                }
            }
        }
    }

    private async Task<CrawlResult> CrawlUrlAsync(string url, int depth, string? parent)
    {
        var result = new CrawlResult
        {
            Url = url,
            Depth = depth,
            ParentUrl = parent,
            CrawlTime = DateTime.UtcNow,
            IsExternal = !UrlNormalizer.IsSameDomain(url, _settings.StartUrl)
        };

        var client = _httpClientFactory.CreateClient("Sitemapper");
        var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(_settings.RequestTimeoutSeconds));
        var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(_cts.Token, timeoutCts.Token);
        var redirectCount = 0;

        try
        {
            var currentUrl = url;
            var redirectChain = new List<string>();

            // Follow redirects manually (up to MaxRedirects)
            while (redirectCount <= _settings.MaxRedirects)
            {
                var request = new HttpRequestMessage(HttpMethod.Head, currentUrl);
                request.Headers.UserAgent.ParseAdd(_settings.UserAgent);

                var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linkedCts.Token);

                if ((int)response.StatusCode >= 300 && (int)response.StatusCode < 400)
                {
                    var redirectLocation = response.Headers.Location?.ToString();
                    if (string.IsNullOrEmpty(redirectLocation))
                        break;

                    // Handle relative redirect
                    if (!Uri.TryCreate(redirectLocation, UriKind.Absolute, out _))
                    {
                        if (Uri.TryCreate(new Uri(currentUrl), redirectLocation, out var absoluteRedirect))
                            redirectLocation = absoluteRedirect.ToString();
                    }

                    redirectChain.Add(redirectLocation);
                    currentUrl = redirectLocation;
                    redirectCount++;
                    response.Dispose();

                    // Check domain after redirects
                    if (!UrlNormalizer.IsSameDomain(currentUrl, _settings.StartUrl) && !_settings.FollowExternalLinks)
                    {
                        result.RedirectChain = redirectChain;
                        result.StatusCode = 200;
                        return result;
                    }

                    continue;
                }

                result.RedirectChain = redirectChain;
                result.StatusCode = (int)response.StatusCode;
                result.ContentType = response.Content.Headers.ContentType?.ToString();
                result.ContentLength = response.Content.Headers.ContentLength ?? -1;

                // Extract page title from content
                if (response.Content.Headers.ContentType?.MediaType?.Contains("text/html") == true)
                {
                    var content = await response.Content.ReadAsStringAsync(linkedCts.Token);
                    var titleMatch = Regex.Match(content, @"<title[^>]*>(.*?)</title>", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
                    if (titleMatch.Success)
                        result.Title = titleMatch.Groups[1].Value.Trim();
                }

                response.Dispose();
                break;
            }
        }
        catch (OperationCanceledException)
        {
            result.StatusCode = 0;
            result.Error = "Timeout or cancelled";
        }
        catch (HttpRequestException ex)
        {
            result.StatusCode = ex.StatusCode.HasValue ? (int)ex.StatusCode.Value : 0;
            result.Error = ex.Message;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            result.StatusCode = 0;
            result.Error = ex.Message;
        }

        return result;
    }

    private async Task<string> FetchContentAsync(string url)
    {
        var client = _httpClientFactory.CreateClient("Sitemapper");
        var timeoutCts = new CancellationTokenSource(TimeSpan.FromSeconds(_settings.RequestTimeoutSeconds));

        try
        {
            var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd(_settings.UserAgent);
            var response = await client.SendAsync(request, timeoutCts.Token);
            if (response.IsSuccessStatusCode)
            {
                return await response.Content.ReadAsStringAsync(timeoutCts.Token);
            }
        }
        catch
        {
            // Silently handle fetch errors for content extraction
        }

        return string.Empty;
    }

    private async Task FetchRobotsTxtAsync(string baseUrl)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri))
            return;

        var robotsUrl = $"{uri.Scheme}://{uri.Host}:{uri.Port}/robots.txt";
        var client = _httpClientFactory.CreateClient("Sitemapper");

        try
        {
            var request = new HttpRequestMessage(HttpMethod.Get, robotsUrl);
            request.Headers.UserAgent.ParseAdd(_settings.UserAgent);
            var response = await client.SendAsync(request);
            if (response.IsSuccessStatusCode)
            {
                _robotsTxtContent = await response.Content.ReadAsStringAsync();
            }
        }
        catch
        {
            // robots.txt is optional, continue without it
        }
    }

    private CrawlSummary BuildSummary()
    {
        var results = _results.Values.ToList();
        var successCount = results.Count(r => r.IsSuccess);
        var brokenCount = results.Count(r => r.IsBroken);
        var errorCount = results.Count(r => r.HasError);
        var redirectCount = results.Count(r => r.IsRedirect);

        var brokenByStatus = results
            .Where(r => r.IsBroken)
            .GroupBy(r => r.StatusCode)
            .ToDictionary(g => g.Key, g => g.Select(r => r.Url).ToList());

        var errorsByType = results
            .Where(r => r.HasError)
            .GroupBy(r => r.Error ?? "Unknown")
            .ToDictionary(g => g.Key, g => g.Select(r => r.Url).ToList());

        return new CrawlSummary
        {
            StartUrl = _settings.StartUrl,
            TotalUrls = results.Count,
            SuccessCount = successCount,
            BrokenCount = brokenCount,
            ErrorCount = errorCount,
            RedirectCount = redirectCount,
            BrokenPercent = results.Count > 0 ? Math.Round((double)brokenCount / results.Count * 100, 2) : 0,
            TimeTaken = Elapsed,
            BrokenByStatus = brokenByStatus,
            ErrorsByType = errorsByType,
            MaxDepth = _settings.MaxDepth,
            Concurrency = _settings.Concurrency,
            CrawledAt = _startTime
        };
    }
}

/// <summary>
/// Summary of the crawl operation.
/// </summary>
public class CrawlSummary
{
    public string StartUrl { get; set; } = string.Empty;
    public int TotalUrls { get; set; }
    public int SuccessCount { get; set; }
    public int BrokenCount { get; set; }
    public int ErrorCount { get; set; }
    public int RedirectCount { get; set; }
    public double BrokenPercent { get; set; }
    public TimeSpan TimeTaken { get; set; }
    public Dictionary<int, List<string>> BrokenByStatus { get; set; } = new();
    public Dictionary<string, List<string>> ErrorsByType { get; set; } = new();
    public int MaxDepth { get; set; }
    public int Concurrency { get; set; }
    public DateTime CrawledAt { get; set; }
}
