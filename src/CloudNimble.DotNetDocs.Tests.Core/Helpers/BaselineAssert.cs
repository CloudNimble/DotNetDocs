using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using CloudNimble.DotNetDocs.Core.Configuration;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace CloudNimble.DotNetDocs.Tests.Core.Helpers
{

    /// <summary>
    /// Compares renderer output against committed baselines.
    /// </summary>
    /// <remarks>
    /// Folder compares report every missing, unexpected, or changed file in one failure. JSON compares
    /// treat file-level CRLF/LF and escaped <c>\r\n</c> inside strings as the same line ending, because
    /// XML examples keep <see cref="Environment.NewLine"/> and therefore serialize differently on Windows and Unix.
    /// </remarks>
    internal static class BaselineAssert
    {

        #region Public Methods

        /// <summary>
        /// Fails the test, once, when the output folder does not match the baseline folder exactly.
        /// </summary>
        /// <param name="renderer">The renderer folder, such as <c>MintlifyRenderer</c>.</param>
        /// <param name="layout">Whether namespaces render as files or folders.</param>
        /// <param name="includeInternals">Whether internal members are documented.</param>
        /// <param name="actualDir">The folder the renderer wrote to.</param>
        /// <remarks>
        /// Line endings are normalized before contents are compared. The failure message lists every problem found.
        /// </remarks>
        public static void DirectoryMatches(string renderer, NamespaceMode layout, bool includeInternals, string actualDir) =>
            DirectoryMatches(BaselineHelper.Folder(renderer, layout, includeInternals), actualDir);

        /// <summary>
        /// Fails when two JSON documents differ after line endings are normalized.
        /// </summary>
        /// <param name="actual">The JSON produced by the test.</param>
        /// <param name="expected">The committed baseline JSON.</param>
        /// <remarks>
        /// File-level CRLF/LF and escaped <c>\r\n</c> inside JSON strings are both compared as LF.
        /// </remarks>
        public static void JsonMatches(string actual, string expected)
        {
            ArgumentNullException.ThrowIfNull(actual);
            ArgumentNullException.ThrowIfNull(expected);

            var normalizedActual = NormalizeJson(actual);
            var normalizedExpected = NormalizeJson(expected);
            if (string.Equals(normalizedActual, normalizedExpected, StringComparison.Ordinal))
            {
                return;
            }

            Assert.Fail("JSON output has changed. If this is intentional, regenerate baselines using 'dotnet breakdance generate'. " +
                DescribeLineDifference(normalizedExpected, normalizedActual));
        }

        #endregion

        #region Private Methods

        /// <summary>
        /// Describes the first line that differs between two files, or returns null when they match.
        /// </summary>
        /// <param name="baselinePath">The baseline file.</param>
        /// <param name="actualPath">The rendered file.</param>
        private static string? DescribeDifference(string baselinePath, string actualPath)
        {
            var expected = NormalizeJson(File.ReadAllText(baselinePath));
            var actual = NormalizeJson(File.ReadAllText(actualPath));
            if (string.Equals(expected, actual, StringComparison.Ordinal))
            {
                return null;
            }

            return DescribeLineDifference(expected, actual);
        }

        /// <summary>
        /// Describes the first line that differs between two already-normalized texts.
        /// </summary>
        /// <param name="expected">The baseline text.</param>
        /// <param name="actual">The produced text.</param>
        private static string DescribeLineDifference(string expected, string actual)
        {
            var expectedLines = expected.Split('\n');
            var actualLines = actual.Split('\n');

            for (var i = 0; i < Math.Max(expectedLines.Length, actualLines.Length); i++)
            {
                var expectedLine = i < expectedLines.Length ? expectedLines[i] : "<end of file>";
                var actualLine = i < actualLines.Length ? actualLines[i] : "<end of file>";
                if (!string.Equals(expectedLine, actualLine, StringComparison.Ordinal))
                {
                    return $"line {i + 1}: expected '{expectedLine}', got '{actualLine}'";
                }
            }

            return "contents differ";
        }

        /// <summary>
        /// Fails the test, once, when the output folder does not match the baseline folder exactly.
        /// </summary>
        /// <param name="baselinesDir">The folder holding the committed baseline files.</param>
        /// <param name="actualDir">The folder the renderer wrote to.</param>
        /// <remarks>
        /// Line endings are normalized before contents are compared. The failure message lists every problem found.
        /// </remarks>
        private static void DirectoryMatches(string baselinesDir, string actualDir)
        {
            if (!Directory.Exists(baselinesDir))
            {
                Assert.Fail($"No baselines were found at {Path.GetFullPath(baselinesDir)}. Run 'dotnet breakdance generate' to create them.");
            }

            var baselineFiles = GetRelativeFiles(baselinesDir);
            var actualFiles = Directory.Exists(actualDir) ? GetRelativeFiles(actualDir) : [];
            var problems = new List<string>();

            foreach (var file in baselineFiles.Except(actualFiles, StringComparer.Ordinal))
            {
                problems.Add($"Missing from output: {file}");
            }

            foreach (var file in actualFiles.Except(baselineFiles, StringComparer.Ordinal))
            {
                problems.Add($"Not in baselines: {file}");
            }

            foreach (var file in baselineFiles.Intersect(actualFiles, StringComparer.Ordinal))
            {
                var difference = DescribeDifference(Path.Combine(baselinesDir, file), Path.Combine(actualDir, file));
                if (difference is not null)
                {
                    problems.Add($"Changed: {file} ({difference})");
                }
            }

            if (problems.Count > 0)
            {
                Assert.Fail($"{problems.Count} baseline problem(s) in {Path.GetFullPath(baselinesDir)}. If the changes are intentional, run 'dotnet breakdance generate'.{Environment.NewLine}" +
                    string.Join(Environment.NewLine, problems.Select(p => $"  - {p}")));
            }
        }

        /// <summary>
        /// Gets every file under a folder as a path relative to it, sorted ordinally.
        /// </summary>
        /// <param name="root">The folder to list.</param>
        private static List<string> GetRelativeFiles(string root) =>
            [.. Directory.GetFiles(root, "*", SearchOption.AllDirectories)
                .Select(f => Path.GetRelativePath(root, f))
                .OrderBy(f => f, StringComparer.Ordinal)];

        /// <summary>
        /// Normalizes file-level and JSON-escaped line endings to LF.
        /// </summary>
        /// <param name="text">The baseline or produced text.</param>
        private static string NormalizeJson(string text) =>
            text.ReplaceLineEndings("\n").Replace("\\r\\n", "\\n").Replace("\\r", "\\n");

        #endregion

    }

}
