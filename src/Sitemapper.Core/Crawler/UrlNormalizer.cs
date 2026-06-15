using System.Text.RegularExpressions;

namespace Sitemapper.Core.Crawler;

/// <summary>
/// Normalizes URLs and provides robots.txt parsing logic.
/// </summary>
public static class UrlNormalizer
{
    /// <summary>
    /// Normalizes a URL by removing fragments, standardizing scheme, and trimming trailing slashes.
    /// </summary>
    public static string Normalize(string url, Uri? baseUri = null)
    {
        if (string.IsNullOrWhiteSpace(url))
            return string.Empty;

        url = url.Trim();

        // Handle relative URLs
        if (baseUri != null && Uri.TryCreate(url, UriKind.Relative, out var relative))
        {
            if (Uri.TryCreate(baseUri, relative, out var absolute))
                url = absolute.ToString();
        }

        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return string.Empty;

        // Normalize scheme to lowercase
        var scheme = uri.Scheme.ToLowerInvariant();

        // Only handle http/https
        if (scheme != "http" && scheme != "https")
            return string.Empty;

        // Build normalized URL
        var host = uri.Host.ToLowerInvariant();

        // Remove default ports
        var port = uri.IsDefaultPort ? "" : $":{uri.Port}";

        var path = uri.AbsolutePath;
        if (path == "/")
            path = "";
        else if (path.EndsWith('/'))
            path = path.TrimEnd('/');

        var query = uri.Query; // Keep query string
        // Don't include fragment

        var normalized = $"{scheme}://{host}{port}{path}{query}";

        return normalized;
    }

    /// <summary>
    /// Determines if a URL is allowed by robots.txt rules (simplified parsing).
    /// </summary>
    public static (bool Allowed, string? Directive) CheckRobotsTxt(string url, string robotsTxtContent, string userAgent = "*")
    {
        if (string.IsNullOrWhiteSpace(robotsTxtContent))
            return (true, null);

        var lines = robotsTxtContent.Split('\n', StringSplitOptions.RemoveEmptyEntries);
        var currentAgent = "*";
        var disallowedPaths = new List<string>();
        var allowedPaths = new List<string>();
        var crawlDelay = 0;

        foreach (var rawLine in lines)
        {
            var line = rawLine.Trim();
            if (string.IsNullOrEmpty(line) || line.StartsWith('#'))
                continue;

            if (line.StartsWith("User-agent:", StringComparison.OrdinalIgnoreCase))
            {
                currentAgent = line["User-agent:".Length..].Trim();
            }
            else if (line.StartsWith("Disallow:", StringComparison.OrdinalIgnoreCase))
            {
                var path = line["Disallow:".Length..].Trim();
                if (currentAgent == "*" || currentAgent == userAgent || userAgent == "*")
                {
                    if (!string.IsNullOrEmpty(path))
                        disallowedPaths.Add(path);
                    else
                        // Empty Disallow means allow all
                        disallowedPaths.Clear();
                }
            }
            else if (line.StartsWith("Allow:", StringComparison.OrdinalIgnoreCase))
            {
                var path = line["Allow:".Length..].Trim();
                if (currentAgent == "*" || currentAgent == userAgent || userAgent == "*")
                {
                    if (!string.IsNullOrEmpty(path))
                        allowedPaths.Add(path);
                }
            }
            else if (line.StartsWith("Crawl-Delay:", StringComparison.OrdinalIgnoreCase))
            {
                if (int.TryParse(line["Crawl-Delay:".Length..].Trim(), out var delay))
                    crawlDelay = delay;
            }
        }

        // Check allowed paths first (they take precedence)
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return (true, null);

        var urlPath = uri.AbsolutePath;

        foreach (var allowed in allowedPaths)
        {
            if (urlPath.StartsWith(allowed, StringComparison.OrdinalIgnoreCase))
                return (true, $"Allow: {allowed}");
        }

        foreach (var disallowed in disallowedPaths)
        {
            if (urlPath.StartsWith(disallowed, StringComparison.OrdinalIgnoreCase))
                return (false, $"Disallow: {disallowed}");
        }

        return (true, null);
    }

    /// <summary>
    /// Determines if a URL matches an exclude pattern.
    /// </summary>
    public static bool MatchesExcludePattern(string url, IEnumerable<string> excludePatterns)
    {
        foreach (var pattern in excludePatterns)
        {
            try
            {
                if (Regex.IsMatch(url, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
                    return true;
            }
            catch (RegexParseException)
            {
                // Invalid regex pattern - skip
            }
        }
        return false;
    }

    /// <summary>
    /// Extracts the domain from a URL.
    /// </summary>
    public static string GetDomain(string url)
    {
        if (Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return uri.Host.ToLowerInvariant();
        return string.Empty;
    }

    /// <summary>
    /// Checks if a URL belongs to the same domain.
    /// </summary>
    public static bool IsSameDomain(string url, string baseUrl)
    {
        var domain1 = GetDomain(url);
        var domain2 = GetDomain(baseUrl);
        return !string.IsNullOrEmpty(domain1) && string.Equals(domain1, domain2, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Extracts all HTTP(S) links from HTML content.
    /// </summary>
    public static List<string> ExtractLinks(string html, string baseUrl)
    {
        var links = new List<string>();
        if (string.IsNullOrWhiteSpace(html))
            return links;

        // Simple regex-based link extraction (no dependency on HtmlAgilityPack)
        // Matches href="..." and href='...' in <a> tags
        var hrefPattern = @"<a[^>]*href\s*=\s*[""']([^""']+)[""'][^>]*>";
        var matches = Regex.Matches(html, hrefPattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        foreach (Match match in matches)
        {
            var href = match.Groups[1].Value;
            if (string.IsNullOrWhiteSpace(href))
                continue;

            // Skip anchors, javascript, mailto, etc.
            if (href.StartsWith('#') ||
                href.StartsWith("javascript:", StringComparison.OrdinalIgnoreCase) ||
                href.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase) ||
                href.StartsWith("tel:", StringComparison.OrdinalIgnoreCase))
                continue;

            // Normalize relative URLs
            var normalized = Normalize(href, string.IsNullOrEmpty(baseUrl) ? null : new Uri(baseUrl));
            if (!string.IsNullOrEmpty(normalized))
                links.Add(normalized);
        }

        return links.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
}
