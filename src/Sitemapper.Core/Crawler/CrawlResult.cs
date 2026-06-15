namespace Sitemapper.Core.Crawler;

/// <summary>
/// Represents the result of crawling a single URL.
/// </summary>
public class CrawlResult
{
    public string Url { get; set; } = string.Empty;
    public int StatusCode { get; set; }
    public string? ContentType { get; set; }
    public long ContentLength { get; set; }
    public DateTime CrawlTime { get; set; } = DateTime.UtcNow;
    public string? Error { get; set; }
    public List<string> RedirectChain { get; set; } = new();
    public int Depth { get; set; }
    public bool IsExternal { get; set; }
    public string? ParentUrl { get; set; }
    public string? Title { get; set; }
    public string? RobotsTxtDirective { get; set; }
    public bool IsSitemapExcluded { get; set; }

    public bool IsSuccess => Error == null && StatusCode >= 200 && StatusCode < 300;
    public bool IsBroken => Error == null && StatusCode >= 400;
    public bool IsRedirect => StatusCode >= 300 && StatusCode < 400;
    public bool HasError => Error != null;
}
