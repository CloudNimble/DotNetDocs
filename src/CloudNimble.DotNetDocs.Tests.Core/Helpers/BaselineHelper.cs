using System;
using System.Collections.Generic;
using System.IO;
using CloudNimble.DotNetDocs.Core.Configuration;
using CloudNimble.DotNetDocs.Tests.Shared;
using Microsoft.CodeAnalysis;

namespace CloudNimble.DotNetDocs.Tests.Core.Helpers
{

    /// <summary>
    /// Resolves committed baseline paths for renderer and AssemblyManager tests.
    /// </summary>
    /// <remarks>
    /// Tests read the copy Breakdance places next to the test assembly under <c>Baselines/{tfm}/</c>.
    /// Generators write into the test project using the <c>projectPath</c> and <c>tfm</c> Breakdance supplies.
    /// File and Folder layouts nest <c>{layout}Mode</c> under the renderer. JSON suffixes the renderer folder.
    /// AssemblyManager suffixes the file stem.
    /// </remarks>
    internal static class BaselineHelper
    {

        #region Public Methods

        /// <summary>
        /// Gets a baseline file next to the test assembly when internals suffixes the renderer folder.
        /// </summary>
        /// <param name="renderer">The renderer folder, such as <c>JsonRenderer</c>.</param>
        /// <param name="includeInternals">Whether internal members are documented.</param>
        /// <param name="fileName">The file under that folder, such as <c>documentation.json</c>.</param>
        /// <returns>The baseline file path.</returns>
        public static string File(string renderer, bool includeInternals, string fileName)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
            return Path.Combine(Folder(renderer, includeInternals), fileName);
        }

        /// <summary>
        /// Gets a baseline file next to the test assembly under a File or Folder layout.
        /// </summary>
        /// <param name="renderer">The renderer folder, such as <c>MarkdownRenderer</c>.</param>
        /// <param name="layout">Whether namespaces render as files or folders.</param>
        /// <param name="includeInternals">Whether internal members are documented.</param>
        /// <param name="fileName">The file under that layout folder, such as <c>index.md</c>.</param>
        /// <returns>The baseline file path.</returns>
        public static string File(string renderer, NamespaceMode layout, bool includeInternals, string fileName)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
            return Path.Combine(Folder(renderer, layout, includeInternals), fileName);
        }

        /// <summary>
        /// Gets the baseline folder next to the test assembly when internals suffixes the renderer folder.
        /// </summary>
        /// <param name="renderer">The renderer folder, such as <c>JsonRenderer</c>.</param>
        /// <param name="includeInternals">Whether internal members are documented.</param>
        /// <returns>The baseline folder path.</returns>
        public static string Folder(string renderer, bool includeInternals)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(renderer);
            return Under(AppContext.BaseDirectory, DotNetDocsTestBase.framework, Suffix(renderer, includeInternals));
        }

        /// <summary>
        /// Gets the baseline folder next to the test assembly for a File or Folder layout.
        /// </summary>
        /// <param name="renderer">The renderer folder, such as <c>MintlifyRenderer</c>.</param>
        /// <param name="layout">Whether namespaces render as files or folders.</param>
        /// <param name="includeInternals">Whether internal members are documented.</param>
        /// <returns>The baseline folder path.</returns>
        public static string Folder(string renderer, NamespaceMode layout, bool includeInternals)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(renderer);
            return Under(AppContext.BaseDirectory, DotNetDocsTestBase.framework, renderer, LayoutName(layout, includeInternals));
        }

        /// <summary>
        /// Gets the member accessibilities to document for a baseline.
        /// </summary>
        /// <param name="includeInternals">Whether internal members are documented.</param>
        /// <returns>Public only, or public and internal.</returns>
        public static List<Accessibility> Members(bool includeInternals) =>
            includeInternals ? [Accessibility.Public, Accessibility.Internal] : [Accessibility.Public];

        /// <summary>
        /// Gets a baseline file next to the test assembly when internals suffixes the file stem.
        /// </summary>
        /// <param name="renderer">The renderer folder, such as <c>AssemblyManager</c>.</param>
        /// <param name="fileName">The public-only file name, such as <c>BasicAssembly.json</c>.</param>
        /// <param name="includeInternals">Whether internal members are documented.</param>
        /// <returns>The baseline file path.</returns>
        public static string NamedFile(string renderer, string fileName, bool includeInternals)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(renderer);
            return Under(AppContext.BaseDirectory, DotNetDocsTestBase.framework, renderer, SuffixedFileName(fileName, includeInternals));
        }

        /// <summary>
        /// Gets the baseline folder in the test project when internals suffixes the renderer folder.
        /// </summary>
        /// <param name="projectPath">The test project folder, supplied by Breakdance.</param>
        /// <param name="tfm">The target framework being generated, supplied by Breakdance.</param>
        /// <param name="renderer">The renderer folder, such as <c>JsonRenderer</c>.</param>
        /// <param name="includeInternals">Whether internal members are documented.</param>
        /// <returns>The folder to write baselines into.</returns>
        public static string WriteFolder(string projectPath, string tfm, string renderer, bool includeInternals)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(renderer);
            return Under(projectPath, tfm, Suffix(renderer, includeInternals));
        }

        /// <summary>
        /// Gets the baseline folder in the test project for a File or Folder layout.
        /// </summary>
        /// <param name="projectPath">The test project folder, supplied by Breakdance.</param>
        /// <param name="tfm">The target framework being generated, supplied by Breakdance.</param>
        /// <param name="renderer">The renderer folder, such as <c>MarkdownRenderer</c>.</param>
        /// <param name="layout">Whether namespaces render as files or folders.</param>
        /// <param name="includeInternals">Whether internal members are documented.</param>
        /// <returns>The folder to write baselines into.</returns>
        public static string WriteFolder(string projectPath, string tfm, string renderer, NamespaceMode layout, bool includeInternals)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(renderer);
            return Under(projectPath, tfm, renderer, LayoutName(layout, includeInternals));
        }

        /// <summary>
        /// Gets a baseline file in the test project when internals suffixes the file stem.
        /// </summary>
        /// <param name="projectPath">The test project folder, supplied by Breakdance.</param>
        /// <param name="tfm">The target framework being generated, supplied by Breakdance.</param>
        /// <param name="renderer">The renderer folder, such as <c>AssemblyManager</c>.</param>
        /// <param name="fileName">The public-only file name, such as <c>BasicAssembly.json</c>.</param>
        /// <param name="includeInternals">Whether internal members are documented.</param>
        /// <returns>The file to write the baseline into.</returns>
        public static string WriteNamedFile(string projectPath, string tfm, string renderer, string fileName, bool includeInternals)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(renderer);
            return Under(projectPath, tfm, renderer, SuffixedFileName(fileName, includeInternals));
        }

        #endregion

        #region Private Methods

        /// <summary>
        /// Gets the layout folder name, such as <c>FolderMode</c> or <c>FileModeWithInternals</c>.
        /// </summary>
        /// <param name="layout">Whether namespaces render as files or folders.</param>
        /// <param name="includeInternals">Whether internal members are documented.</param>
        private static string LayoutName(NamespaceMode layout, bool includeInternals) =>
            Suffix($"{layout}Mode", includeInternals);

        /// <summary>
        /// Suffixes a name with <c>WithInternals</c> when internal members are documented.
        /// </summary>
        /// <param name="name">The public-only name.</param>
        /// <param name="includeInternals">Whether internal members are documented.</param>
        private static string Suffix(string name, bool includeInternals)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(name);
            return includeInternals ? $"{name}WithInternals" : name;
        }

        /// <summary>
        /// Suffixes a file stem with <c>WithInternals</c> when internal members are documented.
        /// </summary>
        /// <param name="fileName">The public-only file name, including extension.</param>
        /// <param name="includeInternals">Whether internal members are documented.</param>
        private static string SuffixedFileName(string fileName, bool includeInternals)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(fileName);
            return Suffix(Path.GetFileNameWithoutExtension(fileName), includeInternals) + Path.GetExtension(fileName);
        }

        /// <summary>
        /// Combines a root, <c>Baselines</c>, a TFM, and the remaining path segments.
        /// </summary>
        /// <param name="root">The test output directory or the test project folder.</param>
        /// <param name="tfm">The target framework, such as <c>net11.0</c>.</param>
        /// <param name="relative">Segments under <c>Baselines/{tfm}/</c>.</param>
        private static string Under(string root, string tfm, params string[] relative)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(root);
            ArgumentException.ThrowIfNullOrWhiteSpace(tfm);
            var parts = new string[relative.Length + 3];
            parts[0] = root;
            parts[1] = "Baselines";
            parts[2] = tfm;
            relative.CopyTo(parts, 3);
            return Path.Combine(parts);
        }

        #endregion

    }

}
