using System.Net;
using System.Net.Http;
using Sitemapper.Cli.App;
using Sitemapper.Core.Crawler;

Console.OutputEncoding = System.Text.Encoding.UTF8;

// Parse and validate CLI arguments
var options = CommandLineParser.Parse(args);

if (options.Help)
{
    Console.Write(CommandLineParser.GetHelpText());
    return 0;
}

if (options.ShowVersion)
{
    Console.WriteLine("Sitemapper v1.0.0");
    Console.WriteLine("CLI Website Crawler & Sitemap Generator");
    return 0;
}

var (isValid, error) = CommandLineParser.Validate(options);
if (!isValid)
{
    Console.Error.WriteLine(error);
    Console.Error.WriteLine("Use --help for usage information.");
    return 1;
}

// Create a simple HttpClientFactory that returns configured clients
var handler = new HttpClientHandler
{
    AllowAutoRedirect = false,
    AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
};

var client = new HttpClient(handler);
client.Timeout = TimeSpan.FromSeconds(options.Timeout + 10);
client.DefaultRequestHeaders.UserAgent.ParseAdd(options.UserAgent);

var httpClientFactory = new SimpleHttpClientFactory(client);

// Configure crawler settings
var settings = new CrawlerSettings
{
    StartUrl = options.Url!,
    MaxDepth = options.Depth,
    Concurrency = options.Concurrency,
    UserAgent = options.UserAgent,
    RequestTimeoutSeconds = options.Timeout,
    ExcludePatterns = options.Exclude,
    GenerateSitemap = !options.NoSitemap,
    MaxUrls = 10000
};

// Set up output directory
var outputDir = options.OutputDir ?? Path.Combine(Directory.GetCurrentDirectory(), "sitemapper-output");

// Create and run the crawler
Console.WriteLine($"🚀 Starting crawl: {options.Url}");
Console.WriteLine($"   Max depth: {options.Depth}, Concurrency: {options.Concurrency}, Timeout: {options.Timeout}s");
Console.WriteLine($"   Output: {outputDir}");
Console.WriteLine();

var crawler = new WebCrawler(httpClientFactory, settings);
var renderer = new ConsoleRenderer();

// Attach progress handler
crawler.OnUrlCrawled += result =>
{
    renderer.UpdateProgress(result, crawler.TotalProcessed);
};

// Run the crawl
CrawlSummary summary;
try
{
    summary = await crawler.CrawlAsync();
}
catch (Exception ex)
{
    Console.Error.WriteLine($"\n❌ Fatal error during crawl: {ex.Message}");
    return 1;
}

// Display summary
renderer.DisplaySummary(summary, options.Format);

// Write output files
try
{
    await renderer.WriteOutputFilesAsync(
        summary,
        crawler.Results.Values,
        outputDir,
        options.Format,
        !options.NoSitemap,
        options.Url!);
}
catch (Exception ex)
{
    Console.Error.WriteLine($"\n❌ Error writing output files: {ex.Message}");
    return 1;
}

Console.WriteLine("\n✅ Crawl complete!");
return 0;

/// <summary>
/// Simple IHttpClientFactory implementation that returns the same client for all names.
/// </summary>
public class SimpleHttpClientFactory : IHttpClientFactory
{
    private readonly HttpClient _client;

    public SimpleHttpClientFactory(HttpClient client)
    {
        _client = client;
    }

    public HttpClient CreateClient(string name)
    {
        return _client;
    }
}
