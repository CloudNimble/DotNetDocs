using System;
using System.IO;
using CloudNimble.DotNetDocs.Core.Configuration;
using CloudNimble.DotNetDocs.Tests.Shared;
using FluentAssertions;
using Microsoft.CodeAnalysis;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace CloudNimble.DotNetDocs.Tests.Core.Helpers
{

    /// <summary>
    /// Tests for <see cref="BaselineHelper"/> path layout.
    /// </summary>
    [TestClass]
    public class BaselineHelperTests : DotNetDocsTestBase
    {

        #region Tests

        [TestMethod]
        public void File_Json_PlacesFileUnderSuffixedRendererFolder()
        {
            var path = BaselineHelper.File("JsonRenderer", true, "documentation.json");

            path.Should().Be(Path.Combine(AppContext.BaseDirectory, "Baselines", framework, "JsonRendererWithInternals", "documentation.json"));
        }

        [TestMethod]
        public void File_WithLayout_PlacesFileUnderLayoutFolder()
        {
            var path = BaselineHelper.File("MarkdownRenderer", NamespaceMode.File, false, "index.md");

            path.Should().Be(Path.Combine(AppContext.BaseDirectory, "Baselines", framework, "MarkdownRenderer", "FileMode", "index.md"));
        }

        [TestMethod]
        public void Folder_Json_SuffixesRenderer()
        {
            var path = BaselineHelper.Folder("JsonRenderer", true);

            path.Should().Be(Path.Combine(AppContext.BaseDirectory, "Baselines", framework, "JsonRendererWithInternals"));
        }

        [TestMethod]
        public void Folder_UsesBaseDirectoryAndFramework()
        {
            var path = BaselineHelper.Folder("MintlifyRenderer", NamespaceMode.Folder, false);

            path.Should().Be(Path.Combine(AppContext.BaseDirectory, "Baselines", framework, "MintlifyRenderer", "FolderMode"));
        }

        [TestMethod]
        public void Folder_WithInternals_SuffixesLayoutFolder()
        {
            var path = BaselineHelper.Folder("MintlifyRenderer", NamespaceMode.Folder, true);

            path.Should().Be(Path.Combine(AppContext.BaseDirectory, "Baselines", framework, "MintlifyRenderer", "FolderModeWithInternals"));
        }

        [TestMethod]
        public void Members_WhenIncludingInternals_ReturnsPublicAndInternal()
        {
            BaselineHelper.Members(true).Should().Equal(Accessibility.Public, Accessibility.Internal);
        }

        [TestMethod]
        public void Members_WhenPublicOnly_ReturnsPublic()
        {
            BaselineHelper.Members(false).Should().Equal(Accessibility.Public);
        }

        [TestMethod]
        public void NamedFile_SuffixesFileStem()
        {
            var path = BaselineHelper.NamedFile("AssemblyManager", "BasicAssembly.json", true);

            path.Should().Be(Path.Combine(AppContext.BaseDirectory, "Baselines", framework, "AssemblyManager", "BasicAssemblyWithInternals.json"));
        }

        [TestMethod]
        public void WriteFolder_Json_SuffixesRendererUnderProject()
        {
            var path = BaselineHelper.WriteFolder(@"D:\proj", "net11.0", "JsonRenderer", true);

            path.Should().Be(Path.Combine(@"D:\proj", "Baselines", "net11.0", "JsonRendererWithInternals"));
        }

        [TestMethod]
        public void WriteFolder_UsesProjectPathAndTfm()
        {
            var path = BaselineHelper.WriteFolder(@"D:\proj", "net11.0", "YamlRenderer", NamespaceMode.Folder, false);

            path.Should().Be(Path.Combine(@"D:\proj", "Baselines", "net11.0", "YamlRenderer", "FolderMode"));
        }

        [TestMethod]
        public void WriteNamedFile_SuffixesFileStemUnderProject()
        {
            var path = BaselineHelper.WriteNamedFile(@"D:\proj", "net10.0", "AssemblyManager", "BasicAssembly.json", true);

            path.Should().Be(Path.Combine(@"D:\proj", "Baselines", "net10.0", "AssemblyManager", "BasicAssemblyWithInternals.json"));
        }

        #endregion

    }

}
