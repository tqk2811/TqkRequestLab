using System.Globalization;
using System.Text.Json;
using System.Xml.Linq;
using TqkRequestLab.Automation.Runner.Models;

namespace TqkRequestLab.Cli.Reporters;

/// <summary>Báo cáo JUnit XML (mỗi request một testcase, test script lỗi thành failure) và JSON.</summary>
internal static class RunReporters
{
    public static string ToJUnit(CollectionRunSummary summary)
    {
        XElement suite = new("testsuite",
            new XAttribute("name", summary.Name),
            new XAttribute("tests", summary.Items.Count),
            new XAttribute("failures", summary.FailedCount),
            new XAttribute("time", Seconds(summary.Elapsed)));
        foreach (CollectionRunItem item in summary.Items)
        {
            XElement testCase = new("testcase",
                new XAttribute("classname", summary.Name),
                new XAttribute("name", item.Path),
                new XAttribute("time", Seconds(item.Elapsed)));
            if (!item.Passed) testCase.Add(new XElement("failure", new XAttribute("message", FailureMessage(item)), Details(item)));
            string logs = string.Join("\n", item.Run.PreRequest.Logs.Concat(item.Run.Test.Logs));
            if (logs.Length > 0) testCase.Add(new XElement("system-out", logs));
            suite.Add(testCase);
        }
        return new XDocument(new XDeclaration("1.0", "utf-8", null), new XElement("testsuites", suite)).ToString();
    }

    public static string ToJson(CollectionRunSummary summary) => JsonSerializer.Serialize(new
    {
        name = summary.Name,
        success = summary.Success,
        stopped = summary.Stopped,
        passed = summary.PassedCount,
        failed = summary.FailedCount,
        elapsedMs = summary.Elapsed.TotalMilliseconds,
        requests = summary.Items.Select(i => new
        {
            path = i.Path,
            passed = i.Passed,
            status = i.Run.Result.StatusCode,
            error = i.Run.Result.Error,
            preRequestError = i.Run.PreRequest.Error,
            testError = i.Run.Test.Error,
            elapsedMs = i.Elapsed.TotalMilliseconds,
            tests = i.Run.Tests.Select(t => new { name = t.Name, passed = t.Passed, error = t.Error }),
            logs = i.Run.PreRequest.Logs.Concat(i.Run.Test.Logs),
        }),
    }, new JsonSerializerOptions { WriteIndented = true });

    public static string FailureMessage(CollectionRunItem item)
    {
        if (item.Run.Result.Error is { } error) return error;
        if (item.Run.Test.Error is { } testError) return "Test script failed: " + testError;
        return $"{item.Run.Tests.Count(t => !t.Passed)} test(s) failed";
    }

    private static string Details(CollectionRunItem item)
        => string.Join("\n", item.Run.Tests.Where(t => !t.Passed).Select(t => $"{t.Name}: {t.Error}"));

    private static string Seconds(TimeSpan t) => t.TotalSeconds.ToString("0.###", CultureInfo.InvariantCulture);
}
