using Sitemapper.Core.Crawler;
using Sitemapper.Core.Reporting;

namespace Sitemapper.Cli.App;

/// <summary>
/// Handles console rendering of crawl results.
/// </summary>
public class ConsoleRenderer
{
    private readonly SummaryReport _summaryReport = new();
    private readonly BrokenLinkReporter _brokenLinkReporter = new();

    /// <summary>
    /// Displays real-time crawl progress.
    /// </summary>
    public void UpdateProgress(CrawlResult result, int totalProcessed)
    {
        if (result.IsSuccess)
        {
            Console.Write($"\r[{totalProcessed}] ✓ {result.Url.PadRight(70)}");
        }
        else if (result.IsBroken)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.Write($"\r[{totalProcessed}] ✗ {result.StatusCode} {result.Url.PadRight(60)}");
            Console.ResetColor();
        }
        else if (result.IsRedirect)
        {
            Console.ForegroundColor = ConsoleColor.Yellow;
            Console.Write($"\r[{totalProcessed}] ➜ {result.StatusCode} {result.Url.PadRight(60)}");
            Console.ResetColor();
        }
        else if (result.HasError)
        {
            Console.ForegroundColor = ConsoleColor.DarkRed;
            Console.Write($"\r[{totalProcessed}] ⚠ {result.Error?.PadRight(60)}");
            Console.ResetColor();
        }
    }

    /// <summary>
    /// Displays the final crawl summary.
    /// </summary>
    public void DisplaySummary(CrawlSummary summary, string format)
    {
        Console.WriteLine("\n\n");

        switch (format)
        {
            case "json":
                Console.WriteLine(_summaryReport.GenerateJson(summary));
                break;
            case "xml":
                // XML summary is just the table for console display
                Console.WriteLine(_summaryReport.GenerateTable(summary));
                break;
            default:
                Console.WriteLine(_summaryReport.GenerateTable(summary));
                break;
        }

        Console.WriteLine();

        // Always show broken link report
        if (summary.BrokenCount > 0 || summary.ErrorCount > 0)
        {
            Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine(_brokenLinkReporter.GenerateReport(summary));
            Console.ResetColor();
        }
        else
        {
            Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("✅ No broken links or errors found.");
            Console.ResetColor();
        }
    }

    /// <summary>
    /// Writes all output files to the specified directory.
    /// </summary>
    public async Task WriteOutputFilesAsync(
        CrawlSummary summary,
        IEnumerable<CrawlResult> results,
        string outputDir,
        string format,
        bool generateSitemap,
        string startUrl)
    {
        Directory.CreateDirectory(outputDir);

        // Always write summary.json regardless of format
        await File.WriteAllTextAsync(
            Path.Combine(outputDir, "summary.json"),
            _summaryReport.GenerateJson(summary));

        // Always write human-readable summary
        await File.WriteAllTextAsync(
            Path.Combine(outputDir, "summary.txt"),
            _summaryReport.GenerateTable(summary));

        // Write broken link reports
        await File.WriteAllTextAsync(
            Path.Combine(outputDir, "broken-links.json"),
            _brokenLinkReporter.GenerateJsonReport(summary));

        await File.WriteAllTextAsync(
            Path.Combine(outputDir, "broken-links.txt"),
            _brokenLinkReporter.GenerateReport(summary));

        // Generate sitemap
        if (generateSitemap)
        {
            var sitemapGenerator = new Sitemapper.Core.Sitemap.SitemapGenerator();
            var sitemapPath = Path.Combine(outputDir, "sitemap.xml");
            await sitemapGenerator.WriteToFileAsync(results, startUrl, sitemapPath);
            Console.WriteLine($"📄 Sitemap written to: {sitemapPath}");
        }

        Console.WriteLine($"📊 Summary written to: {Path.Combine(outputDir, "summary.txt")}");
        Console.WriteLine($"🔗 Broken links report: {Path.Combine(outputDir, "broken-links.txt")}");
    }
}
