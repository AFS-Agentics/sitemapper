using Xunit;
using Sitemapper.Core.Crawler;

namespace Sitemapper.Tests;

public class UrlNormalizerTests
{
    [Theory]
    [InlineData("https://example.com", "https://example.com")]
    [InlineData("https://Example.COM/Path", "https://example.com/Path")]
    [InlineData("https://example.com/", "https://example.com")]
    [InlineData("https://example.com/path/", "https://example.com/path")]
    [InlineData("https://example.com/path?q=1#frag", "https://example.com/path?q=1")]
    [InlineData("HTTP://EXAMPLE.COM", "http://example.com")]
    [InlineData("https://example.com:443/", "https://example.com")]
    [InlineData("https://example.com:8080/path", "https://example.com:8080/path")]
    public void Normalize_VariousUrls_ReturnsExpected(string input, string expected)
    {
        var result = UrlNormalizer.Normalize(input);
        Assert.Equal(expected, result);
    }

    [Fact]
    public void Normalize_EmptyString_ReturnsEmpty()
    {
        var result = UrlNormalizer.Normalize("");
        Assert.Equal(string.Empty, result);
    }

    [Fact]
    public void Normalize_RelativeUrl_ReturnsAbsolute()
    {
        var result = UrlNormalizer.Normalize("/relative/path", new Uri("https://example.com/base/"));
        Assert.Equal("https://example.com/relative/path", result);
    }

    [Fact]
    public void Normalize_RelativeWithDotSegments_ResolvesCorrectly()
    {
        var result = UrlNormalizer.Normalize("../other", new Uri("https://example.com/base/page"));
        Assert.Equal("https://example.com/other", result);
    }

    [Fact]
    public void GetDomain_ReturnsLowercaseDomain()
    {
        var domain = UrlNormalizer.GetDomain("https://Example.COM/path");
        Assert.Equal("example.com", domain);
    }

    [Fact]
    public void GetDomain_InvalidUrl_ReturnsEmpty()
    {
        var domain = UrlNormalizer.GetDomain("not-a-url");
        Assert.Equal(string.Empty, domain);
    }

    [Fact]
    public void IsSameDomain_SameHost_ReturnsTrue()
    {
        Assert.True(UrlNormalizer.IsSameDomain("https://example.com/page1", "https://example.com/page2"));
    }

    [Fact]
    public void IsSameDomain_DifferentHost_ReturnsFalse()
    {
        Assert.False(UrlNormalizer.IsSameDomain("https://other.com/page", "https://example.com/page"));
    }

    [Fact]
    public void IsSameDomain_Subdomain_ReturnsFalse()
    {
        Assert.False(UrlNormalizer.IsSameDomain("https://sub.example.com/page", "https://example.com/page"));
    }

    [Fact]
    public void MatchesExcludePattern_MatchesRegex_ReturnsTrue()
    {
        var patterns = new[] { @"\.(pdf|zip|jpg)$", @"/admin/" };
        Assert.True(UrlNormalizer.MatchesExcludePattern("https://example.com/file.pdf", patterns));
        Assert.True(UrlNormalizer.MatchesExcludePattern("https://example.com/admin/page", patterns));
    }

    [Fact]
    public void MatchesExcludePattern_NoMatch_ReturnsFalse()
    {
        var patterns = new[] { @"\.(pdf|zip)$" };
        Assert.False(UrlNormalizer.MatchesExcludePattern("https://example.com/page.html", patterns));
    }

    [Fact]
    public void ExtractLinks_FindsAllAnchors()
    {
        var html = @"
<html>
<body>
    <a href='https://example.com/page1'>Link 1</a>
    <a href=""/page2"">Link 2</a>
    <a href='https://other.com/external'>External</a>
    <a href='#section'>Anchor</a>
    <a href='javascript:void(0)'>JS</a>
    <a href='mailto:test@example.com'>Email</a>
</body>
</html>";
        var baseUrl = "https://example.com";
        var links = UrlNormalizer.ExtractLinks(html, baseUrl);

        // Should find the http/https links, normalize relative to absolute
        Assert.Contains("https://example.com/page1", links);
        Assert.Contains("https://example.com/page2", links);
        Assert.Contains("https://other.com/external", links);

        // Should not include anchors, javascript, or mailto
        Assert.DoesNotContain("#section", links);
        Assert.DoesNotContain("javascript:void(0)", links);
        Assert.DoesNotContain("mailto:test@example.com", links);
    }

    [Fact]
    public void CheckRobotsTxt_AllowsAllByDefault()
    {
        var (allowed, _) = UrlNormalizer.CheckRobotsTxt("https://example.com/any", "");
        Assert.True(allowed);
    }

    [Fact]
    public void CheckRobotsTxt_DisallowsPath()
    {
        var robots = @"User-agent: *
Disallow: /admin/
Disallow: /private/";
        var (allowed, directive) = UrlNormalizer.CheckRobotsTxt("https://example.com/admin/page", robots);
        Assert.False(allowed);
        Assert.Contains("Disallow: /admin/", directive);
    }

    [Fact]
    public void CheckRobotsTxt_AllowsNonDisallowedPath()
    {
        var robots = @"User-agent: *
Disallow: /admin/";
        var (allowed, _) = UrlNormalizer.CheckRobotsTxt("https://example.com/public/page", robots);
        Assert.True(allowed);
    }

    [Fact]
    public void CheckRobotsTxt_AllowOverridesDisallow()
    {
        var robots = @"User-agent: *
Disallow: /admin/
Allow: /admin/public/";
        var (allowed, _) = UrlNormalizer.CheckRobotsTxt("https://example.com/admin/public/page", robots);
        Assert.True(allowed);
    }

    [Fact]
    public void CheckRobotsTxt_EmptyDisallowAllowsAll()
    {
        var robots = @"User-agent: *
Disallow:";
        var (allowed, _) = UrlNormalizer.CheckRobotsTxt("https://example.com/anything", robots);
        Assert.True(allowed);
    }
}
