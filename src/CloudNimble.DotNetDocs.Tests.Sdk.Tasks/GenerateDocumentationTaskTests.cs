using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using CloudNimble.DotNetDocs.Mintlify;
using CloudNimble.DotNetDocs.Sdk.Tasks;
using CloudNimble.DotNetDocs.Tests.Shared;
using FluentAssertions;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Mintlify.Core.Models;

namespace CloudNimble.DotNetDocs.Tests.Sdk.Tasks
{

    /// <summary>
    /// Tests for the GenerateDocumentationTask class, specifically focusing on MintlifyTemplate XML parsing.
    /// </summary>
    [TestClass]
    public class GenerateDocumentationTaskTests : DotNetDocsTestBase
    {

        #region Fields

        private GenerateDocumentationTask _task = null!;

        #endregion

        #region Test Lifecycle

        [TestInitialize]
        public void TestInitialize()
        {
            TestSetup();
            _task = new GenerateDocumentationTask();

            // Set up a minimal build engine to avoid logging errors
            var buildEngine = new TestBuildEngine();
            _task.BuildEngine = buildEngine;
        }

        [TestCleanup]
        public void TestCleanup()
        {
            TestTearDown();
        }

        #endregion

        #region Assembly Path Tests

        [TestMethod]
        [DataRow("")]
        [DataRow("   ")]
        [DataRow(@"bin\Debug\\.dll")]
        [DataRow(@"D:\src\Lib\bin\Debug\\.dll")]
        [DataRow("bin/Debug/.dll")]
        [DataRow("/src/Lib/bin/Debug/.dll")]
        public void IsUsableAssemblyPath_RejectsEmptyTargetFrameworkGuess(string path)
        {
            GenerateDocumentationTask.IsUsableAssemblyPath(path).Should().BeFalse(
                "guessed paths with an empty TFM and AssemblyName must not go through as assemblies");
        }

        [TestMethod]
        [DataRow(@"D:\src\Lib\bin\Debug\net11.0\Lib.dll")]
        [DataRow("/src/Lib/bin/Debug/net11.0/Lib.dll")]
        [DataRow(@"bin\Debug\net10.0\CloudNimble.DotNetDocs.Core.dll")]
        public void IsUsableAssemblyPath_AcceptsRealAssemblyPath(string path)
        {
            GenerateDocumentationTask.IsUsableAssemblyPath(path).Should().BeTrue();
        }

        #endregion

        #region MintlifyTemplate XML Parsing Tests

        /// <summary>
        /// Tests that ParseGroupConfig correctly extracts group name, icon, tag, root, and expanded from XML.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithCompleteAttributes_ParsesAllProperties()
        {
            // Arrange
            var xml = """
                <Group Name="Getting Started" Icon="stars" Tag="CORE" Root="getting-started/index" Expanded="false">
                    <Pages>index;quickstart</Pages>
                </Group>
                """;
            var groupElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseGroupConfig(groupElement);

            // Assert
            result.Should().NotBeNull();
            result!.Group.Should().Be("Getting Started");
            result.Icon!.Name.Should().Be("stars");
            result.Tag.Should().Be("CORE");
            result.Root.Should().Be("getting-started/index");
            result.Expanded.Should().BeFalse();
            result.Pages.Should().HaveCount(2);
            result.Pages![0].Should().Be("index");
            result.Pages![1].Should().Be("quickstart");
        }

        /// <summary>
        /// Tests that ParseGroupConfig parses the Root attribute, used to disambiguate identically-named
        /// groups across sections and to provide a landing page when the group is selected.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithRootAttribute_ParsesRoot()
        {
            // Arrange
            var xml = """
                <Group Name="Episodes" Icon="microphone" Root="Brands/WhatsYourStory/Episodes/index">
                    <Pages>Brands/WhatsYourStory/Episodes/index</Pages>
                </Group>
                """;
            var groupElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseGroupConfig(groupElement);

            // Assert
            result.Should().NotBeNull();
            result!.Root.Should().Be("Brands/WhatsYourStory/Episodes/index");
        }

        /// <summary>
        /// Tests that ParseGroupConfig leaves Root null when the attribute is absent.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithoutRoot_HasNullRoot()
        {
            // Arrange
            var xml = """
                <Group Name="Episodes" Icon="microphone">
                    <Pages>index</Pages>
                </Group>
                """;
            var groupElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseGroupConfig(groupElement);

            // Assert
            result.Should().NotBeNull();
            result!.Root.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseGroupConfig parses the Expanded attribute for both true and false values.
        /// </summary>
        [TestMethod]
        [DataRow("true", true)]
        [DataRow("false", false)]
        [DataRow("True", true)]
        public void ParseGroupConfig_WithExpandedAttribute_ParsesExpanded(string value, bool expected)
        {
            // Arrange
            var xml = $"""
                <Group Name="Episodes" Icon="microphone" Expanded="{value}">
                    <Pages>index</Pages>
                </Group>
                """;
            var groupElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseGroupConfig(groupElement);

            // Assert
            result.Should().NotBeNull();
            result!.Expanded.Should().Be(expected);
        }

        /// <summary>
        /// Tests that ParseGroupConfig leaves Expanded null when the attribute is absent or not a valid boolean.
        /// </summary>
        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("yes")]
        public void ParseGroupConfig_WithMissingOrInvalidExpanded_LeavesExpandedNull(string? value)
        {
            // Arrange
            var attr = value is null ? "" : $@" Expanded=""{value}""";
            var xml = $"""
                <Group Name="Episodes" Icon="microphone"{attr}>
                    <Pages>index</Pages>
                </Group>
                """;
            var groupElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseGroupConfig(groupElement);

            // Assert
            result.Should().NotBeNull();
            result!.Expanded.Should().BeNull();
        }

        /// <summary>
        /// Tests that group pages accept link and sourceRef entries.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithLinkAndSourceRefPages_ParsesTypedEntries()
        {
            var xml = """
                <Group Name="External">
                    <Pages>
                        <Page>index</Page>
                        <Link Href="https://example.com" Title="Example" />
                        <SourceRef>docs-src</SourceRef>
                    </Pages>
                </Group>
                """;

            var result = _task.ParseGroupConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Pages.Should().HaveCount(3);
            result.Pages![0].Should().Be("index");
            result.Pages[1].Should().BeOfType<NavigationLinkConfig>().Which.Href.Should().Be("https://example.com");
            result.Pages[2].Should().BeOfType<SourceRefConfig>().Which.SourceRef.Should().Be("docs-src");
        }

        /// <summary>
        /// Tests that Directory, Searchable, and Thumbnail parse on a group, and Sdk XML is ignored.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithDirectorySearchableThumbnail_IgnoresSdk()
        {
            var xml = """
                <Group Name="API" Directory="card" Searchable="true">
                    <Sdk Format="docfx" Source="api.zip" Directory="reference" />
                    <Thumbnail Preset="minimal" Eyebrow="API" />
                    <Pages>index</Pages>
                </Group>
                """;

            var result = _task.ParseGroupConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Directory.Should().Be("card");
            result.Searchable.Should().BeTrue();
            result.Thumbnail!.Preset.Should().Be("minimal");
            result.Thumbnail.Eyebrow.Should().Be("API");
            result.Sdk.Should().BeNull();
            var warning = ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().ContainSingle(w => w.Code == "DOTNETDOCS002").Subject;
            warning.Message.Should().Be("MintlifyTemplate: <Sdk> inside <Group Name=\"API\"> is not supported there and was ignored. Recognized child elements of <Group> are <Directory>, <Graphql>, <Group>, <Groups>, <Icon>, <Mcp>, <Pages>, <Thumbnail>.");
        }

        /// <summary>
        /// Tests that Navigation-level Sdk XML is ignored while Directory is parsed.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithSdk_IgnoresSdk()
        {
            var xml = """
                <Navigation Directory="accordion">
                    <Sdk Format="docfx" Source="api.zip" Directory="reference" />
                    <Pages>
                        <Page>index</Page>
                    </Pages>
                </Navigation>
                """;

            var result = _task.ParseNavigationConfig(XElement.Parse(xml));

            result.Directory.Should().Be("accordion");
            result.Sdk.Should().BeNull();
            var warning = ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().ContainSingle(w => w.Code == "DOTNETDOCS002").Subject;
            warning.Message.Should().Be("MintlifyTemplate: <Sdk> inside <Navigation> is not supported there and was ignored. Recognized child elements of <Navigation> are <Anchors>, <Directory>, <Dropdowns>, <Graphql>, <Mcp>, <Pages>, <Products>, <Tabs>.");
        }

        /// <summary>
        /// Tests that ParseGroupConfig preserves the exact order of groups as defined in the template.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_PreservesTemplateOrder()
        {
            // Arrange - Template order from .docsproj file
            var xml = """
                <Groups>
                    <Group Name="Getting Started" Icon="stars">
                        <Pages>index;quickstart</Pages>
                    </Group>
                    <Group Name="Guides" Icon="dog-leashed">
                        <Pages>guides/index;guides/conceptual-docs</Pages>
                    </Group>
                    <Group Name="Providers" Icon="books">
                        <Pages>providers/index</Pages>
                    </Group>
                    <Group Name="Plugins" Icon="outlet">
                        <Pages>plugins/index</Pages>
                    </Group>
                    <Group Name="Learnings" Icon="">
                        <Pages>learnings/bridge-assemblies</Pages>
                    </Group>
                </Groups>
                """;
            var groupsElement = XElement.Parse(xml);

            // Act
            var results = new List<GroupConfig>();
            foreach (var groupElement in groupsElement.Elements("Group"))
            {
                var group = _task.ParseGroupConfig(groupElement);
                if (group is not null)
                {
                    results.Add(group);
                }
            }

            // Assert
            results.Should().HaveCount(5);
            results[0].Group.Should().Be("Getting Started");
            results[0].Icon!.Name.Should().Be("stars");
            results[1].Group.Should().Be("Guides");
            results[1].Icon!.Name.Should().Be("dog-leashed");
            results[2].Group.Should().Be("Providers");
            results[2].Icon!.Name.Should().Be("books");
            results[3].Group.Should().Be("Plugins");
            results[3].Icon!.Name.Should().Be("outlet");
            results[4].Group.Should().Be("Learnings");
            results[4].Icon!.Name.Should().Be("");
        }

        /// <summary>
        /// Tests that ParseGroupConfig correctly handles nested groups.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithNestedGroups_ParsesHierarchy()
        {
            // Arrange
            var xml = """
                <Group Name="Providers" Icon="books">
                    <Pages>providers/index</Pages>
                    <Groups>
                        <Group Name="Mintlify" Icon="/mintlify.svg" Tag="PARTNER">
                            <Pages>providers/mintlify/index</Pages>
                        </Group>
                        <Group Name="GitHub" Icon="github">
                            <Pages>providers/github/index</Pages>
                        </Group>
                    </Groups>
                </Group>
                """;
            var groupElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseGroupConfig(groupElement);

            // Assert
            result.Should().NotBeNull();
            result!.Group.Should().Be("Providers");
            result.Icon!.Name.Should().Be("books");
            result.Pages.Should().HaveCount(3); // 1 direct page + 2 nested groups

            // First item should be the direct page
            result.Pages![0].Should().Be("providers/index");

            // Second item should be the nested Mintlify group
            result.Pages![1].Should().BeOfType<GroupConfig>();
            var mintlifyGroup = result.Pages![1] as GroupConfig;
            mintlifyGroup!.Group.Should().Be("Mintlify");
            mintlifyGroup.Icon!.Name.Should().Be("/mintlify.svg");
            mintlifyGroup.Tag.Should().Be("PARTNER");
            mintlifyGroup.Pages.Should().ContainSingle();
            mintlifyGroup.Pages![0].Should().Be("providers/mintlify/index");

            // Third item should be the nested GitHub group
            result.Pages![2].Should().BeOfType<GroupConfig>();
            var githubGroup = result.Pages![2] as GroupConfig;
            githubGroup!.Group.Should().Be("GitHub");
            githubGroup.Icon!.Name.Should().Be("github");
        }

        /// <summary>
        /// Tests that ParseGroupConfig handles empty icon attributes correctly.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithEmptyIcon_CreatesEmptyIconConfig()
        {
            // Arrange
            var xml = """
                <Group Name="Learnings" Icon="">
                    <Pages>learnings/bridge-assemblies;learnings/sdk-packaging</Pages>
                </Group>
                """;
            var groupElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseGroupConfig(groupElement);

            // Assert
            result.Should().NotBeNull();
            result!.Group.Should().Be("Learnings");
            result.Icon!.Name.Should().Be("");
            result.Pages.Should().HaveCount(2);
        }

        /// <summary>
        /// Tests that ParseGroupConfig handles missing icon attributes correctly.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithoutIcon_HasNullIcon()
        {
            // Arrange
            var xml = """
                <Group Name="Basic Group">
                    <Pages>page1;page2</Pages>
                </Group>
                """;
            var groupElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseGroupConfig(groupElement);

            // Assert
            result.Should().NotBeNull();
            result!.Group.Should().Be("Basic Group");
            result.Icon.Should().BeNull();
            result.Pages.Should().HaveCount(2);
        }

        /// <summary>
        /// Tests that ParseGroupConfig handles semicolon-separated page lists correctly.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithSemicolonSeparatedPages_ParsesAllPages()
        {
            // Arrange
            var xml = """
                <Group Name="Guides" Icon="dog-leashed">
                    <Pages>guides/index;guides/conceptual-docs;guides/pipeline;guides/advanced</Pages>
                </Group>
                """;
            var groupElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseGroupConfig(groupElement);

            // Assert
            result.Should().NotBeNull();
            result!.Group.Should().Be("Guides");
            result.Icon!.Name.Should().Be("dog-leashed");
            result.Pages.Should().HaveCount(4);
            result.Pages![0].Should().Be("guides/index");
            result.Pages![1].Should().Be("guides/conceptual-docs");
            result.Pages![2].Should().Be("guides/pipeline");
            result.Pages![3].Should().Be("guides/advanced");
        }

        /// <summary>
        /// Tests that ParseGroupConfig handles whitespace around page names correctly.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithWhitespaceInPages_TrimsCorrectly()
        {
            // Arrange
            var xml = """
                <Group Name="Test Group">
                    <Pages>  page1  ; page2;   page3   ;page4;</Pages>
                </Group>
                """;
            var groupElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseGroupConfig(groupElement);

            // Assert
            result.Should().NotBeNull();
            result!.Pages.Should().HaveCount(4);
            result.Pages![0].Should().Be("page1");
            result.Pages![1].Should().Be("page2");
            result.Pages![2].Should().Be("page3");
            result.Pages![3].Should().Be("page4");
        }

        /// <summary>
        /// Tests that ParseGroupConfig handles empty pages elements correctly.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithEmptyPages_CreatesEmptyPagesList()
        {
            // Arrange
            var xml = """
                <Group Name="Empty Group" Icon="folder">
                    <Pages></Pages>
                </Group>
                """;
            var groupElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseGroupConfig(groupElement);

            // Assert
            result.Should().NotBeNull();
            result!.Group.Should().Be("Empty Group");
            result.Icon!.Name.Should().Be("folder");
            result.Pages.Should().BeEmpty();
        }

        /// <summary>
        /// Tests that ParseGroupConfig handles missing pages elements correctly.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithoutPages_CreatesEmptyPagesList()
        {
            // Arrange
            var xml = """
                <Group Name="Group Without Pages" Icon="folder">
                </Group>
                """;
            var groupElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseGroupConfig(groupElement);

            // Assert
            result.Should().NotBeNull();
            result!.Group.Should().Be("Group Without Pages");
            result.Icon!.Name.Should().Be("folder");
            result.Pages.Should().BeEmpty();
        }

        #endregion

        #region Edge Cases and Validation Tests

        /// <summary>
        /// Tests that ParseGroupConfig returns null for groups with missing name attributes.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithoutName_ReturnsNull()
        {
            // Arrange
            var xml = """
                <Group Icon="stars">
                    <Pages>page1;page2</Pages>
                </Group>
                """;
            var groupElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseGroupConfig(groupElement);

            // Assert
            result.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseGroupConfig returns null for groups with empty name attributes.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithEmptyName_ReturnsNull()
        {
            // Arrange
            var xml = """
                <Group Name="" Icon="stars">
                    <Pages>page1;page2</Pages>
                </Group>
                """;
            var groupElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseGroupConfig(groupElement);

            // Assert
            result.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseGroupConfig returns null for groups with whitespace-only names.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithWhitespaceOnlyName_ReturnsNull()
        {
            // Arrange
            var xml = """
                <Group Name="   " Icon="stars">
                    <Pages>page1;page2</Pages>
                </Group>
                """;
            var groupElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseGroupConfig(groupElement);

            // Assert
            result.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseGroupConfig handles special characters in icon names.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithSpecialCharactersInIcon_PreservesIcon()
        {
            // Arrange
            var xml = """
                <Group Name="Custom Group" Icon="/images/custom-icon.svg">
                    <Pages>page1</Pages>
                </Group>
                """;
            var groupElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseGroupConfig(groupElement);

            // Assert
            result.Should().NotBeNull();
            result!.Icon!.Name.Should().Be("/images/custom-icon.svg");
        }

        /// <summary>
        /// Tests that ParseGroupConfig correctly processes complex real-world template scenarios.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_ComplexRealWorldScenario_ParsesCorrectly()
        {
            // Arrange - Based on actual .docsproj template from the project
            var xml = """
                <Navigation>
                    <Pages>
                        <Groups>
                            <Group Name="Getting Started" Icon="stars">
                                <Pages>index;quickstart</Pages>
                            </Group>
                            <Group Name="Guides" Icon="dog-leashed">
                                <Pages>guides/index;guides/conceptual-docs;guides/pipeline</Pages>
                            </Group>
                            <Group Name="Providers" Icon="books">
                                <Pages>providers/index</Pages>
                                <Groups>
                                    <Group Name="Mintlify" Icon="/mintlify.svg" Tag="PARTNER">
                                        <Pages>providers/mintlify/index</Pages>
                                    </Group>
                                </Groups>
                            </Group>
                            <Group Name="Plugins" Icon="outlet">
                                <Pages>plugins/index</Pages>
                            </Group>
                            <Group Name="Learnings" Icon="">
                                <Pages>learnings/bridge-assemblies;learnings/sdk-packaging</Pages>
                            </Group>
                        </Groups>
                    </Pages>
                </Navigation>
                """;
            var navigationElement = XElement.Parse(xml);
            var groupsElement = navigationElement.Element("Pages")?.Element("Groups");

            // Act
            var results = new List<GroupConfig>();
            if (groupsElement is not null)
            {
                foreach (var groupElement in groupsElement.Elements("Group"))
                {
                    var group = _task.ParseGroupConfig(groupElement);
                    if (group is not null)
                    {
                        results.Add(group);
                    }
                }
            }

            // Assert
            results.Should().HaveCount(5);

            // Verify order and properties
            results[0].Group.Should().Be("Getting Started");
            results[0].Icon!.Name.Should().Be("stars");
            results[0].Pages.Should().HaveCount(2);

            results[1].Group.Should().Be("Guides");
            results[1].Icon!.Name.Should().Be("dog-leashed");
            results[1].Pages.Should().HaveCount(3);

            results[2].Group.Should().Be("Providers");
            results[2].Icon!.Name.Should().Be("books");
            results[2].Pages.Should().HaveCount(2); // 1 direct page + 1 nested group

            // Verify nested group
            var nestedGroup = results[2].Pages![1] as GroupConfig;
            nestedGroup.Should().NotBeNull();
            nestedGroup!.Group.Should().Be("Mintlify");
            nestedGroup.Icon!.Name.Should().Be("/mintlify.svg");
            nestedGroup.Tag.Should().Be("PARTNER");

            results[3].Group.Should().Be("Plugins");
            results[3].Icon!.Name.Should().Be("outlet");

            results[4].Group.Should().Be("Learnings");
            results[4].Icon!.Name.Should().Be(""); // Empty icon is valid
        }

        #endregion

        #region Styling Configuration Tests

        /// <summary>
        /// Tests that ParseStylingConfig correctly parses Codeblocks property.
        /// </summary>
        [TestMethod]
        public void ParseStylingConfig_WithCodeBlocks_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Styling>
                    <Codeblocks>dark</Codeblocks>
                </Styling>
                """;
            var stylingElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseStylingConfig(stylingElement);

            // Assert
            result.Should().NotBeNull();
            result.Codeblocks!.Theme.Should().Be("dark");
        }

        /// <summary>
        /// Tests that ParseStylingConfig correctly parses Eyebrows property.
        /// </summary>
        [TestMethod]
        public void ParseStylingConfig_WithEyebrows_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Styling>
                    <Eyebrows>subtle</Eyebrows>
                </Styling>
                """;
            var stylingElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseStylingConfig(stylingElement);

            // Assert
            result.Should().NotBeNull();
            result.Eyebrows.Should().Be("subtle");
        }

        /// <summary>
        /// Tests that ParseStylingConfig correctly parses both properties.
        /// </summary>
        [TestMethod]
        public void ParseStylingConfig_WithAllProperties_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Styling>
                    <Codeblocks>dark</Codeblocks>
                    <Eyebrows>subtle</Eyebrows>
                    <Latex>true</Latex>
                </Styling>
                """;
            var stylingElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseStylingConfig(stylingElement);

            // Assert
            result.Should().NotBeNull();
            result.Codeblocks!.Theme.Should().Be("dark");
            result.Eyebrows.Should().Be("subtle");
            result.Latex.Should().BeTrue();
        }

        /// <summary>
        /// Tests that ParseStylingConfig correctly parses Latex property.
        /// </summary>
        [TestMethod]
        public void ParseStylingConfig_WithLatex_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Styling>
                    <Latex>false</Latex>
                </Styling>
                """;
            var stylingElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseStylingConfig(stylingElement);

            // Assert
            result.Should().NotBeNull();
            result.Latex.Should().BeFalse();
        }

        /// <summary>
        /// Tests that ParseStylingConfig handles empty styling correctly.
        /// </summary>
        [TestMethod]
        public void ParseStylingConfig_WithEmptyElement_ReturnsEmptyConfig()
        {
            // Arrange
            var xml = "<Styling></Styling>";
            var stylingElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseStylingConfig(stylingElement);

            // Assert
            result.Should().NotBeNull();
            result.Codeblocks.Should().BeNull();
            result.Eyebrows.Should().BeNull();
            result.Latex.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseStylingConfig reads Shiki theme pairs and custom languages.
        /// </summary>
        [TestMethod]
        public void ParseStylingConfig_WithShikiThemeObject_ParsesThemePairAndLanguages()
        {
            var xml = """
                <Styling>
                    <Codeblocks>
                        <Theme>
                            <Light>github-light</Light>
                            <Dark>github-dark</Dark>
                        </Theme>
                        <Languages>
                            <Custom>grammars/bicep.json</Custom>
                        </Languages>
                    </Codeblocks>
                </Styling>
                """;

            var result = _task.ParseStylingConfig(XElement.Parse(xml));

            result.Codeblocks!.ThemePair!.Light.Should().Be("github-light");
            result.Codeblocks.ThemePair.Dark.Should().Be("github-dark");
            result.Codeblocks.Languages!.Custom.Should().Equal("grammars/bicep.json");
        }

        #endregion

        #region Appearance Configuration Tests

        /// <summary>
        /// Tests that ParseAppearanceConfig correctly parses Default property.
        /// </summary>
        [TestMethod]
        public void ParseAppearanceConfig_WithDefault_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Appearance>
                    <Default>dark</Default>
                </Appearance>
                """;
            var appearanceElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseAppearanceConfig(appearanceElement);

            // Assert
            result.Should().NotBeNull();
            result.Default.Should().Be("dark");
        }

        /// <summary>
        /// Tests that ParseAppearanceConfig correctly parses Strict property.
        /// </summary>
        [TestMethod]
        public void ParseAppearanceConfig_WithStrict_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Appearance>
                    <Strict>true</Strict>
                </Appearance>
                """;
            var appearanceElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseAppearanceConfig(appearanceElement);

            // Assert
            result.Should().NotBeNull();
            result.Strict.Should().BeTrue();
        }

        /// <summary>
        /// Tests that ParseAppearanceConfig correctly parses both properties.
        /// </summary>
        [TestMethod]
        public void ParseAppearanceConfig_WithAllProperties_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Appearance>
                    <Default>light</Default>
                    <Strict>false</Strict>
                </Appearance>
                """;
            var appearanceElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseAppearanceConfig(appearanceElement);

            // Assert
            result.Should().NotBeNull();
            result.Default.Should().Be("light");
            result.Strict.Should().BeFalse();
        }

        /// <summary>
        /// Tests that ParseAppearanceConfig handles system default correctly.
        /// </summary>
        [TestMethod]
        public void ParseAppearanceConfig_WithSystemDefault_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Appearance>
                    <Default>system</Default>
                </Appearance>
                """;
            var appearanceElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseAppearanceConfig(appearanceElement);

            // Assert
            result.Should().NotBeNull();
            result.Default.Should().Be("system");
        }

        /// <summary>
        /// Tests that ParseAppearanceConfig handles empty appearance correctly.
        /// </summary>
        [TestMethod]
        public void ParseAppearanceConfig_WithEmptyElement_ReturnsEmptyConfig()
        {
            // Arrange
            var xml = "<Appearance></Appearance>";
            var appearanceElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseAppearanceConfig(appearanceElement);

            // Assert
            result.Should().NotBeNull();
            result.Default.Should().BeNull();
            result.Strict.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseAppearanceConfig ignores invalid boolean values for Strict.
        /// </summary>
        [TestMethod]
        public void ParseAppearanceConfig_WithInvalidStrictValue_IgnoresValue()
        {
            // Arrange
            var xml = """
                <Appearance>
                    <Strict>invalid</Strict>
                </Appearance>
                """;
            var appearanceElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseAppearanceConfig(appearanceElement);

            // Assert
            result.Should().NotBeNull();
            result.Strict.Should().BeNull(); // Invalid value should be ignored
        }

        #endregion

        #region Interaction Configuration Tests

        /// <summary>
        /// Tests that ParseInteractionConfig correctly parses Drilldown property set to true.
        /// </summary>
        [TestMethod]
        public void ParseInteractionConfig_WithDrilldownTrue_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Interaction>
                    <Drilldown>true</Drilldown>
                </Interaction>
                """;
            var interactionElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseInteractionConfig(interactionElement);

            // Assert
            result.Should().NotBeNull();
            result.Drilldown.Should().BeTrue();
        }

        /// <summary>
        /// Tests that ParseInteractionConfig correctly parses Drilldown property set to false.
        /// </summary>
        [TestMethod]
        public void ParseInteractionConfig_WithDrilldownFalse_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Interaction>
                    <Drilldown>false</Drilldown>
                </Interaction>
                """;
            var interactionElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseInteractionConfig(interactionElement);

            // Assert
            result.Should().NotBeNull();
            result.Drilldown.Should().BeFalse();
        }

        /// <summary>
        /// Tests that ParseInteractionConfig handles empty interaction correctly.
        /// </summary>
        [TestMethod]
        public void ParseInteractionConfig_WithEmptyElement_ReturnsEmptyConfig()
        {
            // Arrange
            var xml = "<Interaction></Interaction>";
            var interactionElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseInteractionConfig(interactionElement);

            // Assert
            result.Should().NotBeNull();
            result.Drilldown.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseInteractionConfig ignores invalid boolean values for Drilldown.
        /// </summary>
        [TestMethod]
        public void ParseInteractionConfig_WithInvalidDrilldownValue_IgnoresValue()
        {
            // Arrange
            var xml = """
                <Interaction>
                    <Drilldown>invalid</Drilldown>
                </Interaction>
                """;
            var interactionElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseInteractionConfig(interactionElement);

            // Assert
            result.Should().NotBeNull();
            result.Drilldown.Should().BeNull(); // Invalid value should be ignored
        }

        /// <summary>
        /// Tests that ParseInteractionConfig handles case-insensitive boolean values.
        /// </summary>
        [TestMethod]
        public void ParseInteractionConfig_WithCaseInsensitiveBooleans_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Interaction>
                    <Drilldown>True</Drilldown>
                </Interaction>
                """;
            var interactionElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseInteractionConfig(interactionElement);

            // Assert
            result.Should().NotBeNull();
            result.Drilldown.Should().BeTrue();
        }

        #endregion

        #region Integrations Configuration Tests - New Integrations

        /// <summary>
        /// Tests that ParseIntegrationsConfig correctly parses PostHog SessionRecording.
        /// </summary>
        [TestMethod]
        public void ParseIntegrationsConfig_WithPostHogSessionRecording_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Integrations>
                    <PostHog ApiKey="phc_123" ApiHost="https://app.posthog.com" SessionRecording="true" />
                </Integrations>
                """;
            var integrationsElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseIntegrationsConfig(integrationsElement);

            // Assert
            result.PostHog.Should().NotBeNull();
            result.PostHog!.ApiKey.Should().Be("phc_123");
            result.PostHog.ApiHost.Should().Be("https://app.posthog.com");
            result.PostHog.SessionRecording.Should().BeTrue();
        }

        /// <summary>
        /// Tests that ParseIntegrationsConfig correctly parses Adobe integration.
        /// </summary>
        [TestMethod]
        public void ParseIntegrationsConfig_WithAdobe_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Integrations>
                    <Adobe LaunchUrl="https://assets.adobedtm.com/launch-abc123.min.js" />
                </Integrations>
                """;
            var integrationsElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseIntegrationsConfig(integrationsElement);

            // Assert
            result.Adobe.Should().NotBeNull();
            result.Adobe!.LaunchUrl.Should().Be("https://assets.adobedtm.com/launch-abc123.min.js");
        }

        /// <summary>
        /// Tests that ParseIntegrationsConfig correctly parses Clarity integration.
        /// </summary>
        [TestMethod]
        public void ParseIntegrationsConfig_WithClarity_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Integrations>
                    <Clarity ProjectId="abc123" />
                </Integrations>
                """;
            var integrationsElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseIntegrationsConfig(integrationsElement);

            // Assert
            result.Clarity.Should().NotBeNull();
            result.Clarity!.ProjectId.Should().Be("abc123");
        }

        /// <summary>
        /// Tests that ParseIntegrationsConfig correctly parses Cookies integration.
        /// </summary>
        [TestMethod]
        public void ParseIntegrationsConfig_WithCookies_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Integrations>
                    <Cookies Key="consent" Value="accepted" />
                </Integrations>
                """;
            var integrationsElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseIntegrationsConfig(integrationsElement);

            // Assert
            result.Cookies.Should().NotBeNull();
            result.Cookies!.Key.Should().Be("consent");
            result.Cookies!.Value.Should().Be("accepted");
        }

        /// <summary>
        /// Tests that ParseIntegrationsConfig correctly parses FrontChat integration.
        /// </summary>
        [TestMethod]
        public void ParseIntegrationsConfig_WithFrontChat_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Integrations>
                    <FrontChat SnippetId="snippet_abc123" />
                </Integrations>
                """;
            var integrationsElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseIntegrationsConfig(integrationsElement);

            // Assert
            result.FrontChat.Should().NotBeNull();
            result.FrontChat!.SnippetId.Should().Be("snippet_abc123");
        }

        /// <summary>
        /// Tests that ParseIntegrationsConfig correctly parses Intercom integration.
        /// </summary>
        [TestMethod]
        public void ParseIntegrationsConfig_WithIntercom_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Integrations>
                    <Intercom AppId="app_abc123" />
                </Integrations>
                """;
            var integrationsElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseIntegrationsConfig(integrationsElement);

            // Assert
            result.Intercom.Should().NotBeNull();
            result.Intercom!.AppId.Should().Be("app_abc123");
        }

        /// <summary>
        /// Tests that ParseIntegrationsConfig correctly parses Koala integration.
        /// </summary>
        [TestMethod]
        public void ParseIntegrationsConfig_WithKoala_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Integrations>
                    <Koala PublicApiKey="pk_abc123" />
                </Integrations>
                """;
            var integrationsElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseIntegrationsConfig(integrationsElement);

            // Assert
            result.Koala.Should().NotBeNull();
            result.Koala!.PublicApiKey.Should().Be("pk_abc123");
        }

        /// <summary>
        /// Tests that ParseIntegrationsConfig correctly parses Telemetry integration.
        /// </summary>
        [TestMethod]
        public void ParseIntegrationsConfig_WithTelemetry_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Integrations>
                    <Telemetry Enabled="false" />
                </Integrations>
                """;
            var integrationsElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseIntegrationsConfig(integrationsElement);

            // Assert
            result.Telemetry.Should().NotBeNull();
            result.Telemetry!.Enabled.Should().BeFalse();
        }

        #endregion

        #region Api Configuration Tests

        /// <summary>
        /// Tests that ParseApiConfig correctly parses Url property.
        /// </summary>
        [TestMethod]
        public void ParseApiConfig_WithUrl_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Api>
                    <Url>https://api.example.com</Url>
                </Api>
                """;
            var apiElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseApiConfig(apiElement);

            // Assert
            result.Should().NotBeNull();
            result.Url.Should().Be("https://api.example.com");
        }

        /// <summary>
        /// Tests that ParseApiConfig correctly parses Proxy property.
        /// </summary>
        [TestMethod]
        public void ParseApiConfig_WithProxy_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Api>
                    <Proxy>false</Proxy>
                </Api>
                """;
            var apiElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseApiConfig(apiElement);

            // Assert
            result.Should().NotBeNull();
            result.Playground.Should().NotBeNull();
            result.Playground!.Proxy.Should().BeFalse();
        }

        /// <summary>
        /// Tests that an explicit playground.proxy wins over a legacy api.proxy element.
        /// </summary>
        [TestMethod]
        public void ParseApiConfig_WithPlaygroundProxyAndLegacyProxy_PrefersPlayground()
        {
            var xml = """
                <Api>
                    <Proxy>true</Proxy>
                    <Playground>
                        <Proxy>false</Proxy>
                    </Playground>
                </Api>
                """;

            var result = _task.ParseApiConfig(XElement.Parse(xml));

            result.Playground!.Proxy.Should().BeFalse();
        }

        /// <summary>
        /// Tests that ParseApiConfig correctly parses OpenApi spec.
        /// </summary>
        [TestMethod]
        public void ParseApiConfig_WithOpenApi_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Api>
                    <OpenApi>https://api.example.com/openapi.json</OpenApi>
                </Api>
                """;
            var apiElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseApiConfig(apiElement);

            // Assert
            result.Should().NotBeNull();
            result.OpenApi.Should().NotBeNull();
            result.OpenApi!.Source.Should().Be("https://api.example.com/openapi.json");
        }

        /// <summary>
        /// Tests that ParseApiConfig correctly parses Examples with Autogenerate.
        /// </summary>
        [TestMethod]
        public void ParseApiConfig_WithExamplesAutogenerate_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Api>
                    <Examples>
                        <Autogenerate>false</Autogenerate>
                        <Defaults>required</Defaults>
                        <Prefill>true</Prefill>
                        <Languages>javascript;python;curl</Languages>
                    </Examples>
                </Api>
                """;
            var apiElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseApiConfig(apiElement);

            // Assert
            result.Should().NotBeNull();
            result.Examples.Should().NotBeNull();
            result.Examples!.Autogenerate.Should().BeFalse();
            result.Examples.Defaults.Should().Be("required");
            result.Examples.Prefill.Should().BeTrue();
            result.Examples.Languages.Should().ContainInOrder("javascript", "python", "curl");
        }

        /// <summary>
        /// Tests that ParseApiConfig correctly parses Playground config.
        /// </summary>
        [TestMethod]
        public void ParseApiConfig_WithPlayground_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Api>
                    <Playground>
                        <Display>simple</Display>
                        <Proxy>false</Proxy>
                    </Playground>
                </Api>
                """;
            var apiElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseApiConfig(apiElement);

            // Assert
            result.Should().NotBeNull();
            result.Playground.Should().NotBeNull();
            result.Playground!.Display.Should().Be("simple");
            result.Playground.Proxy.Should().BeFalse();
        }

        /// <summary>
        /// Tests that ParseApiConfig correctly parses Params config.
        /// </summary>
        [TestMethod]
        public void ParseApiConfig_WithParams_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Api>
                    <Params>
                        <Expanded>true</Expanded>
                    </Params>
                </Api>
                """;
            var apiElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseApiConfig(apiElement);

            // Assert
            result.Should().NotBeNull();
            result.Params.Should().NotBeNull();
            result.Params!.Expanded.Should().Be("all");
        }

        /// <summary>
        /// Tests that ParseApiConfig maps closed, Optional, Post, Credentials, and OpenAPI overlays.
        /// </summary>
        [TestMethod]
        public void ParseApiConfig_WithCurrentSchemaFields_ParsesCorrectly()
        {
            var xml = """
                <Api>
                    <Optional>collapsed</Optional>
                    <Params>
                        <Expanded>closed</Expanded>
                        <Post>payload;metadata</Post>
                    </Params>
                    <Playground>
                        <Display>auth</Display>
                        <Credentials>true</Credentials>
                    </Playground>
                    <OpenApi Source="openapi.yaml" Directory="api">
                        <Overlays>overlay.json;other.json</Overlays>
                    </OpenApi>
                </Api>
                """;

            var result = _task.ParseApiConfig(XElement.Parse(xml));

            result.Optional.Should().Be("collapsed");
            result.Params!.Expanded.Should().Be("closed");
            result.Params.Post.Should().Equal("payload", "metadata");
            result.Playground!.Display.Should().Be("auth");
            result.Playground.Credentials.Should().BeTrue();
            result.OpenApi!.Source.Should().Be("openapi.yaml");
            result.OpenApi.Directory.Should().Be("api");
            result.OpenApi.Overlays.Should().Equal("overlay.json", "other.json");
        }

        /// <summary>
        /// Tests that multiple OpenApi elements and Overlay children become a mixed spec list.
        /// </summary>
        [TestMethod]
        public void ParseApiConfig_WithMixedOpenApiSpecs_PreservesOrder()
        {
            var xml = """
                <Api>
                    <OpenApi>a.json</OpenApi>
                    <OpenApi Source="b.json">
                        <Overlay>b.overlay.json</Overlay>
                    </OpenApi>
                </Api>
                """;

            var result = _task.ParseApiConfig(XElement.Parse(xml));

            result.OpenApi!.Specs.Should().HaveCount(2);
            result.OpenApi.Specs![0].Source.Should().Be("a.json");
            result.OpenApi.Specs[1].Source.Should().Be("b.json");
            result.OpenApi.Specs[1].Overlays.Should().Equal("b.overlay.json");
        }

        /// <summary>
        /// Tests that nested Spec children on OpenApi flatten when parsed through Api.
        /// </summary>
        [TestMethod]
        public void ParseApiConfig_WithNestedSpecs_FlattensIntoSpecs()
        {
            var xml = """
                <Api>
                    <OpenApi>
                        <Spec>a.json</Spec>
                        <Spec Source="b.json">
                            <Overlay>b.overlay.json</Overlay>
                        </Spec>
                    </OpenApi>
                </Api>
                """;

            var result = _task.ParseApiConfig(XElement.Parse(xml));

            result.OpenApi!.Specs.Should().HaveCount(2);
            result.OpenApi.Specs![0].Source.Should().Be("a.json");
            result.OpenApi.Specs[1].Overlays.Should().Equal("b.overlay.json");
        }

        /// <summary>
        /// Tests that empty Spec children and invalid credentials are ignored.
        /// </summary>
        [TestMethod]
        public void ParseApiConfig_WithEmptySpecsAndInvalidCredentials_IgnoresInvalidValues()
        {
            var xml = """
                <Api>
                    <OpenApi>
                        <Spec></Spec>
                    </OpenApi>
                    <Playground>
                        <Credentials>maybe</Credentials>
                    </Playground>
                </Api>
                """;

            var result = _task.ParseApiConfig(XElement.Parse(xml));

            result.OpenApi.Should().BeNull();
            result.Playground!.Credentials.Should().BeNull();
        }

        /// <summary>
        /// Tests that nested Spec children on a single OpenApi element are combined.
        /// </summary>
        [TestMethod]
        public void ParseApiSpecConfig_WithSpecChildren_CombinesEntries()
        {
            var xml = """
                <OpenApi>
                    <Spec>a.json</Spec>
                    <Spec Source="b.json">
                        <Directory>api</Directory>
                    </Spec>
                </OpenApi>
                """;

            var result = _task.ParseApiSpecConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Specs.Should().HaveCount(2);
            result.Specs![0].Source.Should().Be("a.json");
            result.Specs[1].Source.Should().Be("b.json");
            result.Specs[1].Directory.Should().Be("api");
        }

        /// <summary>
        /// Tests that an empty OpenApi element is ignored.
        /// </summary>
        [TestMethod]
        public void ParseApiSpecConfig_WithEmptyElement_ReturnsNull()
        {
            _task.ParseApiSpecConfig(XElement.Parse("<OpenApi></OpenApi>")).Should().BeNull();
        }

        /// <summary>
        /// Tests that blank Overlay children are skipped and Source child elements are read.
        /// </summary>
        [TestMethod]
        public void ParseApiSpecConfig_WithSourceChildAndBlankOverlay_ParsesSource()
        {
            var xml = """
                <OpenApi>
                    <Source>openapi.yaml</Source>
                    <Overlay>  </Overlay>
                    <Overlay>keep.json</Overlay>
                </OpenApi>
                """;

            var result = _task.ParseApiSpecConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Source.Should().Be("openapi.yaml");
            result.Overlays.Should().Equal("keep.json");
        }

        /// <summary>
        /// Tests that ParseApiConfig handles empty element.
        /// </summary>
        [TestMethod]
        public void ParseApiConfig_WithEmptyElement_ReturnsEmptyConfig()
        {
            // Arrange
            var xml = "<Api></Api>";
            var apiElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseApiConfig(apiElement);

            // Assert
            result.Should().NotBeNull();
            result.Url.Should().BeNull();
            result.Playground.Should().BeNull();
            result.OpenApi.Should().BeNull();
            result.AsyncApi.Should().BeNull();
            result.Params.Should().BeNull();
            result.Examples.Should().BeNull();
            result.Mdx.Should().BeNull();
        }

        #endregion

        #region Contextual Configuration Tests

        /// <summary>
        /// Tests that ParseContextualConfig correctly parses Options and Display.
        /// </summary>
        [TestMethod]
        public void ParseContextualConfig_WithAllProperties_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Contextual>
                    <Options>copy;chatgpt;claude</Options>
                    <Display>toc</Display>
                </Contextual>
                """;
            var contextualElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseContextualConfig(contextualElement);

            // Assert
            result.Should().NotBeNull();
            result.Options.Should().ContainInOrder("copy", "chatgpt", "claude");
            result.Display.Should().Be("toc");
        }

        /// <summary>
        /// Tests that custom Option children parse as contextual option objects.
        /// </summary>
        [TestMethod]
        public void ParseContextualConfig_WithCustomOptionObjects_ParsesTypedEntries()
        {
            var xml = """
                <Contextual>
                    <Options>
                        <Option>copy</Option>
                        <Option Title="Ask Grok" Description="Open in Grok" Href="https://grok.com" />
                    </Options>
                </Contextual>
                """;

            var result = _task.ParseContextualConfig(XElement.Parse(xml));

            result.Options.Should().HaveCount(2);
            result.Options![0].Should().Be("copy");
            var option = result.Options[1].Should().BeOfType<ContextualOptionConfig>().Subject;
            option.Title.Should().Be("Ask Grok");
            option.Href!.Url.Should().Be("https://grok.com");
        }

        /// <summary>
        /// Tests that custom Option children parse query href objects.
        /// </summary>
        [TestMethod]
        public void ParseContextualConfig_WithQueryHref_ParsesHrefObject()
        {
            var xml = """
                <Contextual>
                    <Options>
                        <Option Title="Search" Description="Search this page">
                            <Href Base="https://x.com/search">
                                <Query Key="q" Value="$page" />
                            </Href>
                        </Option>
                    </Options>
                </Contextual>
                """;

            var result = _task.ParseContextualConfig(XElement.Parse(xml));

            var option = result.Options.Should().ContainSingle().Which.Should().BeOfType<ContextualOptionConfig>().Subject;
            option.Href!.Base.Should().Be("https://x.com/search");
            option.Href.Query.Should().ContainSingle().Which.Value.Should().Be("$page");
        }

        /// <summary>
        /// Tests that ParseContextualConfig handles empty element.
        /// </summary>
        [TestMethod]
        public void ParseContextualConfig_WithEmptyElement_ReturnsEmptyConfig()
        {
            // Arrange
            var xml = "<Contextual></Contextual>";
            var contextualElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseContextualConfig(contextualElement);

            // Assert
            result.Should().NotBeNull();
            result.Options.Should().BeNull();
            result.Display.Should().BeNull();
        }

        #endregion

        #region Fonts Configuration Tests

        /// <summary>
        /// Tests that ParseFontsConfig correctly parses all top-level properties.
        /// </summary>
        [TestMethod]
        public void ParseFontsConfig_WithTopLevelProperties_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Fonts>
                    <Family>Open Sans</Family>
                    <Format>woff2</Format>
                    <Source>https://example.com/font.woff2</Source>
                    <Weight>400</Weight>
                </Fonts>
                """;
            var fontsElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseFontsConfig(fontsElement);

            // Assert
            result.Should().NotBeNull();
            result.Family.Should().Be("Open Sans");
            result.Format.Should().Be("woff2");
            result.Source.Should().Be("https://example.com/font.woff2");
            result.Weight.Should().Be(400);
        }

        /// <summary>
        /// Tests that ParseFontsConfig correctly parses Heading and Body sub-configs.
        /// </summary>
        [TestMethod]
        public void ParseFontsConfig_WithHeadingAndBody_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Fonts>
                    <Heading>
                        <Family>Playfair Display</Family>
                        <Weight>700</Weight>
                        <Source>https://example.com/heading.woff2</Source>
                        <Format>woff2</Format>
                    </Heading>
                    <Body>
                        <Family>Inter</Family>
                        <Weight>400</Weight>
                    </Body>
                </Fonts>
                """;
            var fontsElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseFontsConfig(fontsElement);

            // Assert
            result.Should().NotBeNull();
            result.Heading.Should().NotBeNull();
            result.Heading!.Family.Should().Be("Playfair Display");
            result.Heading.Weight.Should().Be(700);
            result.Heading.Source.Should().Be("https://example.com/heading.woff2");
            result.Heading.Format.Should().Be("woff2");
            result.Body.Should().NotBeNull();
            result.Body!.Family.Should().Be("Inter");
            result.Body.Weight.Should().Be(400);
        }

        /// <summary>
        /// Tests that ParseFontsConfig handles empty element.
        /// </summary>
        [TestMethod]
        public void ParseFontsConfig_WithEmptyElement_ReturnsEmptyConfig()
        {
            // Arrange
            var xml = "<Fonts></Fonts>";
            var fontsElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseFontsConfig(fontsElement);

            // Assert
            result.Should().NotBeNull();
            result.Family.Should().BeNull();
            result.Format.Should().BeNull();
            result.Source.Should().BeNull();
            result.Weight.Should().BeNull();
            result.Heading.Should().BeNull();
            result.Body.Should().BeNull();
        }

        #endregion

        #region Thumbnails Configuration Tests

        /// <summary>
        /// Tests that ParseThumbnailsConfig correctly parses all properties.
        /// </summary>
        [TestMethod]
        public void ParseThumbnailsConfig_WithAllProperties_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Thumbnails>
                    <Appearance>dark</Appearance>
                    <Background>/images/bg.png</Background>
                    <Fonts>
                        <Family>Roboto</Family>
                    </Fonts>
                </Thumbnails>
                """;
            var thumbnailsElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseThumbnailsConfig(thumbnailsElement);

            // Assert
            result.Should().NotBeNull();
            result.Appearance.Should().Be("dark");
            result.Background.Should().Be("/images/bg.png");
            result.Fonts.Should().NotBeNull();
            result.Fonts!.Family.Should().Be("Roboto");
        }

        /// <summary>
        /// Tests that ParseThumbnailsConfig handles empty element.
        /// </summary>
        [TestMethod]
        public void ParseThumbnailsConfig_WithEmptyElement_ReturnsEmptyConfig()
        {
            // Arrange
            var xml = "<Thumbnails></Thumbnails>";
            var thumbnailsElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseThumbnailsConfig(thumbnailsElement);

            // Assert
            result.Should().NotBeNull();
            result.Appearance.Should().BeNull();
            result.Background.Should().BeNull();
            result.Fonts.Should().BeNull();
        }

        #endregion

        #region Metadata Configuration Tests

        /// <summary>
        /// Tests that ParseMetadataConfig correctly parses Timestamp property.
        /// </summary>
        [TestMethod]
        public void ParseMetadataConfig_WithTimestamp_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Metadata>
                    <Timestamp>true</Timestamp>
                </Metadata>
                """;
            var metadataElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseMetadataConfig(metadataElement);

            // Assert
            result.Should().NotBeNull();
            result.Timestamp.Should().BeTrue();
        }

        /// <summary>
        /// Tests that ParseMetadataConfig handles empty element.
        /// </summary>
        [TestMethod]
        public void ParseMetadataConfig_WithEmptyElement_ReturnsEmptyConfig()
        {
            // Arrange
            var xml = "<Metadata></Metadata>";
            var metadataElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseMetadataConfig(metadataElement);

            // Assert
            result.Should().NotBeNull();
            result.Timestamp.Should().BeNull();
        }

        #endregion

        #region Errors Configuration Tests

        /// <summary>
        /// Tests that ParseErrorsConfig correctly parses NotFound with all properties.
        /// </summary>
        [TestMethod]
        public void ParseErrorsConfig_WithAllProperties_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Errors>
                    <NotFound>
                        <Redirect>false</Redirect>
                        <Title>Oops!</Title>
                        <Description>The page you were looking for doesn't exist.</Description>
                    </NotFound>
                </Errors>
                """;
            var errorsElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseErrorsConfig(errorsElement);

            // Assert
            result.Should().NotBeNull();
            result.NotFound.Should().NotBeNull();
            result.NotFound!.Redirect.Should().BeFalse();
            result.NotFound.Title.Should().Be("Oops!");
            result.NotFound.Description.Should().Be("The page you were looking for doesn't exist.");
        }

        /// <summary>
        /// Tests that ParseErrorsConfig handles empty element.
        /// </summary>
        [TestMethod]
        public void ParseErrorsConfig_WithEmptyElement_ReturnsEmptyConfig()
        {
            // Arrange
            var xml = "<Errors></Errors>";
            var errorsElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseErrorsConfig(errorsElement);

            // Assert
            result.Should().NotBeNull();
            result.NotFound.Should().BeNull();
        }

        #endregion

        #region Tab, Anchor, Dropdown, and Product Parsing Tests

        /// <summary>
        /// Tests that ParseTabConfig correctly extracts tab name, href, and pages from XML.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithNameAndHref_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Tab Name="Guides" Href="/guides">
                    <Pages>
                        <Page>guides/index</Page>
                        <Page>guides/quickstart</Page>
                    </Pages>
                </Tab>
                """;
            var tabElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseTabConfig(tabElement);

            // Assert
            result.Should().NotBeNull();
            result!.Tab.Should().Be("Guides");
            result.Href.Should().Be("/guides");
            result.Pages.Should().HaveCount(2);
            result.Pages![0].Should().Be("guides/index");
            result.Pages![1].Should().Be("guides/quickstart");
        }

        /// <summary>
        /// Tests that ParseTabConfig correctly decodes HTML-encoded characters in the Name attribute.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithHtmlEncodedName_DecodesCorrectly()
        {
            // Arrange
            var xml = "<Tab Name=\"S&amp;S Landscape Design\" Href=\"/s-and-s\" />";
            var tabElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseTabConfig(tabElement);

            // Assert
            result.Should().NotBeNull();
            result!.Tab.Should().Be("S&S Landscape Design");
        }

        /// <summary>
        /// Tests that ParseTabConfig returns null when the Name attribute is missing.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithoutName_ReturnsNull()
        {
            // Arrange
            var xml = "<Tab Href=\"/guides\" />";
            var tabElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseTabConfig(tabElement);

            // Assert
            result.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseTabConfig correctly parses nested groups within a tab.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithNestedGroups_ParsesHierarchy()
        {
            // Arrange
            var xml = """
                <Tab Name="API Reference" Href="/api">
                    <Pages>
                        <Groups>
                            <Group Name="Endpoints" Icon="bolt">
                                <Pages>api/index;api/auth</Pages>
                            </Group>
                        </Groups>
                    </Pages>
                </Tab>
                """;
            var tabElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseTabConfig(tabElement);

            // Assert
            result.Should().NotBeNull();
            result!.Tab.Should().Be("API Reference");
            result.Pages.Should().HaveCount(1);
            result.Pages![0].Should().BeOfType<GroupConfig>();
            var group = result.Pages![0] as GroupConfig;
            group!.Group.Should().Be("Endpoints");
            group.Icon!.Name.Should().Be("bolt");
            group.Pages.Should().HaveCount(2);
        }

        /// <summary>
        /// Tests that ParseTabConfig sets Href to null when the attribute is absent.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithoutHref_HasNullHref()
        {
            // Arrange
            var xml = "<Tab Name=\"Guides\" />";
            var tabElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseTabConfig(tabElement);

            // Assert
            result.Should().NotBeNull();
            result!.Href.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseTabConfig correctly sets the Icon property from the attribute.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithIcon_SetsIcon()
        {
            // Arrange
            var xml = "<Tab Name=\"Guides\" Icon=\"book\" />";
            var tabElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseTabConfig(tabElement);

            // Assert
            result.Should().NotBeNull();
            result!.Icon.Should().NotBeNull();
            result.Icon!.Name.Should().Be("book");
        }

        /// <summary>
        /// Href-only tabs must leave Pages null so docs.json omits the empty pages array.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_HrefOnly_LeavesPagesNull()
        {
            var xml = """<Tab Name="Core Framework" Href="https://easyaf.dev" />""";
            var tabElement = XElement.Parse(xml);

            var result = _task.ParseTabConfig(tabElement);

            result.Should().NotBeNull();
            result!.Tab.Should().Be("Core Framework");
            result.Href.Should().Be("https://easyaf.dev");
            result.Pages.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseAnchorConfig correctly extracts anchor name, href, and pages from XML.
        /// </summary>
        [TestMethod]
        public void ParseAnchorConfig_WithNameAndHref_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Anchor Name="API Reference" Href="/api" Icon="code">
                    <Pages>
                        <Page>api/index</Page>
                    </Pages>
                </Anchor>
                """;
            var anchorElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseAnchorConfig(anchorElement);

            // Assert
            result.Should().NotBeNull();
            result!.Anchor.Should().Be("API Reference");
            result.Href.Should().Be("/api");
            result.Icon!.Name.Should().Be("code");
            result.Pages.Should().HaveCount(1);
            result.Pages![0].Should().Be("api/index");
        }

        /// <summary>
        /// Tests that ParseAnchorConfig returns null when the Name attribute is missing.
        /// </summary>
        [TestMethod]
        public void ParseAnchorConfig_WithoutName_ReturnsNull()
        {
            // Arrange
            var xml = "<Anchor Href=\"/api\" />";
            var anchorElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseAnchorConfig(anchorElement);

            // Assert
            result.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseAnchorConfig correctly parses nested tabs within an anchor.
        /// </summary>
        [TestMethod]
        public void ParseAnchorConfig_WithNestedTabs_ParsesTabs()
        {
            // Arrange
            var xml = """
                <Anchor Name="Platform" Icon="layers">
                    <Tabs>
                        <Tab Name="Core" Href="/core">
                            <Pages>
                                <Page>core/index</Page>
                            </Pages>
                        </Tab>
                        <Tab Name="Extensions" Href="/extensions" />
                    </Tabs>
                </Anchor>
                """;
            var anchorElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseAnchorConfig(anchorElement);

            // Assert
            result.Should().NotBeNull();
            result!.Anchor.Should().Be("Platform");
            result.Tabs.Should().HaveCount(2);
            result.Tabs![0].Tab.Should().Be("Core");
            result.Tabs![0].Href.Should().Be("/core");
            result.Tabs![1].Tab.Should().Be("Extensions");
        }

        /// <summary>
        /// Tests that ParseDropdownConfig correctly extracts dropdown name, href, and pages from XML.
        /// </summary>
        [TestMethod]
        public void ParseDropdownConfig_WithNameAndHref_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Dropdown Name="Products" Href="/products" Icon="grid">
                    <Pages>
                        <Page>products/index</Page>
                    </Pages>
                </Dropdown>
                """;
            var dropdownElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseDropdownConfig(dropdownElement);

            // Assert
            result.Should().NotBeNull();
            result!.Dropdown.Should().Be("Products");
            result.Href.Should().Be("/products");
            result.Icon!.Name.Should().Be("grid");
            result.Pages.Should().HaveCount(1);
            result.Pages![0].Should().Be("products/index");
        }

        /// <summary>
        /// Tests that ParseDropdownConfig returns null when the Name attribute is missing.
        /// </summary>
        [TestMethod]
        public void ParseDropdownConfig_WithoutName_ReturnsNull()
        {
            // Arrange
            var xml = "<Dropdown Href=\"/products\" />";
            var dropdownElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseDropdownConfig(dropdownElement);

            // Assert
            result.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseDropdownConfig correctly parses nested tabs and anchors within a dropdown.
        /// </summary>
        [TestMethod]
        public void ParseDropdownConfig_WithNestedTabsAndAnchors_ParsesBoth()
        {
            // Arrange
            var xml = """
                <Dropdown Name="Platform" Icon="layers">
                    <Tabs>
                        <Tab Name="Core" Href="/core" />
                    </Tabs>
                    <Anchors>
                        <Anchor Name="API Reference" Href="/api" Icon="code" />
                    </Anchors>
                </Dropdown>
                """;
            var dropdownElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseDropdownConfig(dropdownElement);

            // Assert
            result.Should().NotBeNull();
            result!.Dropdown.Should().Be("Platform");
            result.Tabs.Should().HaveCount(1);
            result.Tabs![0].Tab.Should().Be("Core");
            result.Anchors.Should().HaveCount(1);
            result.Anchors![0].Anchor.Should().Be("API Reference");
        }

        /// <summary>
        /// Tests that ParseProductConfig correctly extracts product name, href, and pages from XML.
        /// </summary>
        [TestMethod]
        public void ParseProductConfig_WithNameAndHref_ParsesCorrectly()
        {
            // Arrange
            var xml = """
                <Product Name="CloudNimble Core" Href="/core" Icon="box">
                    <Pages>
                        <Page>core/index</Page>
                        <Page>core/quickstart</Page>
                    </Pages>
                </Product>
                """;
            var productElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseProductConfig(productElement);

            // Assert
            result.Should().NotBeNull();
            result!.Product.Should().Be("CloudNimble Core");
            result.Href.Should().Be("/core");
            result.Icon!.Name.Should().Be("box");
            result.Pages.Should().HaveCount(2);
            result.Pages![0].Should().Be("core/index");
            result.Pages![1].Should().Be("core/quickstart");
        }

        /// <summary>
        /// Tests that ParseProductConfig correctly parses the Description attribute.
        /// </summary>
        [TestMethod]
        public void ParseProductConfig_WithDescription_ParsesDescription()
        {
            // Arrange
            var xml = "<Product Name=\"Core\" Href=\"/core\" Description=\"Core platform features\" />";
            var productElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseProductConfig(productElement);

            // Assert
            result.Should().NotBeNull();
            result!.Description.Should().Be("Core platform features");
        }

        /// <summary>
        /// Tests that ParseProductConfig maps DisplayName onto ProductConfig.Name.
        /// </summary>
        [TestMethod]
        public void ParseProductConfig_WithDisplayName_ParsesName()
        {
            var xml = """<Product Name="core" DisplayName="DotNetDocs Core" Href="/core" />""";

            var result = _task.ParseProductConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Product.Should().Be("core");
            result.Name.Should().Be("DotNetDocs Core");
        }

        /// <summary>
        /// Tests that ParseProductConfig returns null when the Name attribute is missing.
        /// </summary>
        [TestMethod]
        public void ParseProductConfig_WithoutName_ReturnsNull()
        {
            // Arrange
            var xml = "<Product Href=\"/core\" />";
            var productElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseProductConfig(productElement);

            // Assert
            result.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseNavigationConfig populates Tabs and leaves Pages null when only Tabs are defined.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithTabsElement_PopulatesTabsNotPages()
        {
            // Arrange
            var xml = """
                <Navigation>
                    <Tabs>
                        <Tab Name="Guides" Href="/guides" />
                        <Tab Name="API" Href="/api" />
                    </Tabs>
                </Navigation>
                """;
            var navigationElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseNavigationConfig(navigationElement);

            // Assert
            result.Should().NotBeNull();
            result.Tabs.Should().HaveCount(2);
            result.Pages.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseNavigationConfig preserves the order of tabs as defined in the template.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithTabsElement_PreservesTabOrder()
        {
            // Arrange
            var xml = """
                <Navigation>
                    <Tabs>
                        <Tab Name="S&amp;S Landscape Design" Href="/s-and-s" />
                        <Tab Name="Scott Leese Consulting" Href="/scott-leese" />
                        <Tab Name="Surf &amp; Sales" Href="/surf-sales" />
                        <Tab Name="Surf &amp; Sales Podcast" Href="/podcast" />
                        <Tab Name="What&apos;s Your Story" Href="/story" />
                    </Tabs>
                </Navigation>
                """;
            var navigationElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseNavigationConfig(navigationElement);

            // Assert
            result.Tabs.Should().HaveCount(5);
            result.Tabs![0].Tab.Should().Be("S&S Landscape Design");
            result.Tabs![1].Tab.Should().Be("Scott Leese Consulting");
            result.Tabs![2].Tab.Should().Be("Surf & Sales");
            result.Tabs![3].Tab.Should().Be("Surf & Sales Podcast");
            result.Tabs![4].Tab.Should().Be("What's Your Story");
        }

        /// <summary>
        /// Tabs with Position="End" are withheld from Navigation.Tabs and collected on DocsNavigationConfig.TrailingTabs.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithPositionEnd_MovesTabToTrailingTabs()
        {
            var xml = """
                <Navigation Type="Tabs" Name="Build for AI">
                    <Tabs>
                        <Tab Name="Home" Href="/" />
                        <Tab Name="Core Framework" Href="https://easyaf.dev" Position="End" />
                    </Tabs>
                </Navigation>
                """;
            var navigationElement = XElement.Parse(xml);
            var docsNavConfig = new DocsNavigationConfig();

            var result = _task.ParseNavigationConfig(navigationElement, docsNavConfig);

            result.Tabs.Should().ContainSingle();
            result.Tabs![0].Tab.Should().Be("Home");
            docsNavConfig.TrailingTabs.Should().ContainSingle();
            docsNavConfig.TrailingTabs[0].Tab.Should().Be("Core Framework");
            docsNavConfig.TrailingTabs[0].Href.Should().Be("https://easyaf.dev");
            docsNavConfig.TrailingTabs[0].Pages.Should().BeNull();
        }

        /// <summary>
        /// Multiple Position="End" tabs keep their declaration order in TrailingTabs.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithMultiplePositionEndTabs_PreservesDeclarationOrder()
        {
            var xml = """
                <Navigation>
                    <Tabs>
                        <Tab Name="First End" Href="https://first.example" Position="End" />
                        <Tab Name="Start Tab" Href="/start" />
                        <Tab Name="Second End" Href="https://second.example" Position="End" />
                    </Tabs>
                </Navigation>
                """;
            var navigationElement = XElement.Parse(xml);
            var docsNavConfig = new DocsNavigationConfig();

            var result = _task.ParseNavigationConfig(navigationElement, docsNavConfig);

            result.Tabs.Should().ContainSingle();
            result.Tabs![0].Tab.Should().Be("Start Tab");
            docsNavConfig.TrailingTabs.Should().HaveCount(2);
            docsNavConfig.TrailingTabs[0].Tab.Should().Be("First End");
            docsNavConfig.TrailingTabs[1].Tab.Should().Be("Second End");
        }

        /// <summary>
        /// An invalid Position value logs a warning and treats the tab as Start.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithInvalidPosition_LogsWarningAndTreatsAsStart()
        {
            var xml = """
                <Navigation>
                    <Tabs>
                        <Tab Name="Core Framework" Href="https://easyaf.dev" Position="Middle" />
                    </Tabs>
                </Navigation>
                """;
            var navigationElement = XElement.Parse(xml);
            var docsNavConfig = new DocsNavigationConfig();

            var result = _task.ParseNavigationConfig(navigationElement, docsNavConfig);

            result.Tabs.Should().ContainSingle();
            result.Tabs![0].Tab.Should().Be("Core Framework");
            docsNavConfig.TrailingTabs.Should().BeEmpty();

            var engine = (TestBuildEngine)_task.BuildEngine;
            engine.LoggedWarnings.Select(w => w.Message).Should().Contain(m => m != null && m.Contains("Position") && m.Contains("Middle"));
        }

        /// <summary>
        /// ParseMintlifyTemplate wires Position="End" tabs onto the returned DocsNavigationConfig.
        /// </summary>
        [TestMethod]
        public void ParseMintlifyTemplate_WithPositionEnd_PutsTabInTrailingTabs()
        {
            var xml = """
                <Name>EasyAF.AI</Name>
                <Navigation Mode="Unified" Type="Tabs" Name="Build for AI">
                    <Pages>
                        <Groups>
                            <Group Name="Getting Started" Icon="stars">
                                <Pages>index;quickstart</Pages>
                            </Group>
                        </Groups>
                    </Pages>
                    <Tabs>
                        <Tab Name="Core Framework" Href="https://easyaf.dev" Position="End" />
                    </Tabs>
                </Navigation>
                """;

            var (config, docsNavConfig) = _task.ParseMintlifyTemplate(xml);

            config.Should().NotBeNull();
            config!.Navigation.Should().NotBeNull();
            config.Navigation!.Tabs.Should().BeEmpty();
            docsNavConfig.Should().NotBeNull();
            docsNavConfig!.TrailingTabs.Should().ContainSingle();
            docsNavConfig.TrailingTabs[0].Tab.Should().Be("Core Framework");
            docsNavConfig.TrailingTabs[0].Href.Should().Be("https://easyaf.dev");
            docsNavConfig.TrailingTabs[0].Pages.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseNavigationConfig populates Anchors when an Anchors element is present.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithAnchorsElement_PopulatesAnchors()
        {
            // Arrange
            var xml = """
                <Navigation>
                    <Anchors>
                        <Anchor Name="Docs" Href="/docs" Icon="book" />
                        <Anchor Name="API" Href="/api" Icon="code" />
                    </Anchors>
                </Navigation>
                """;
            var navigationElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseNavigationConfig(navigationElement);

            // Assert
            result.Anchors.Should().HaveCount(2);
            result.Anchors![0].Anchor.Should().Be("Docs");
            result.Anchors![1].Anchor.Should().Be("API");
            result.Pages.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseNavigationConfig populates Dropdowns when a Dropdowns element is present.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithDropdownsElement_PopulatesDropdowns()
        {
            // Arrange
            var xml = """
                <Navigation>
                    <Dropdowns>
                        <Dropdown Name="Platform" Href="/platform" Icon="layers" />
                        <Dropdown Name="Tools" Href="/tools" Icon="wrench" />
                    </Dropdowns>
                </Navigation>
                """;
            var navigationElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseNavigationConfig(navigationElement);

            // Assert
            result.Dropdowns.Should().HaveCount(2);
            result.Dropdowns![0].Dropdown.Should().Be("Platform");
            result.Dropdowns![1].Dropdown.Should().Be("Tools");
            result.Pages.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseNavigationConfig populates Products when a Products element is present.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithProductsElement_PopulatesProducts()
        {
            // Arrange
            var xml = """
                <Navigation>
                    <Products>
                        <Product Name="Core SDK" Href="/core" Icon="box" Description="The core library" />
                        <Product Name="Extensions" Href="/extensions" Icon="puzzle" />
                    </Products>
                </Navigation>
                """;
            var navigationElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseNavigationConfig(navigationElement);

            // Assert
            result.Products.Should().HaveCount(2);
            result.Products![0].Product.Should().Be("Core SDK");
            result.Products![0].Description.Should().Be("The core library");
            result.Products![1].Product.Should().Be("Extensions");
            result.Pages.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseNavigationConfig can populate both Tabs and Anchors simultaneously.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithTabsAndAnchors_PopulatesBoth()
        {
            // Arrange
            var xml = """
                <Navigation>
                    <Tabs>
                        <Tab Name="Guides" Href="/guides" />
                    </Tabs>
                    <Anchors>
                        <Anchor Name="API" Href="/api" Icon="code" />
                    </Anchors>
                </Navigation>
                """;
            var navigationElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseNavigationConfig(navigationElement);

            // Assert
            result.Tabs.Should().HaveCount(1);
            result.Tabs![0].Tab.Should().Be("Guides");
            result.Anchors.Should().HaveCount(1);
            result.Anchors![0].Anchor.Should().Be("API");
            result.Pages.Should().BeNull();
        }

        /// <summary>
        /// Tests that ParseNavigationConfig still correctly processes Pages-based navigation for backward compatibility.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithPagesElement_StillWorks()
        {
            // Arrange
            var xml = """
                <Navigation>
                    <Pages>
                        <Groups>
                            <Group Name="Getting Started" Icon="stars">
                                <Pages>index;quickstart</Pages>
                            </Group>
                        </Groups>
                    </Pages>
                </Navigation>
                """;
            var navigationElement = XElement.Parse(xml);

            // Act
            var result = _task.ParseNavigationConfig(navigationElement);

            // Assert
            result.Pages.Should().HaveCount(1);
            result.Pages![0].Should().BeOfType<GroupConfig>();
            var group = result.Pages![0] as GroupConfig;
            group!.Group.Should().Be("Getting Started");
            result.Tabs.Should().BeNull();
            result.Anchors.Should().BeNull();
        }

        #endregion

        #region Unrecognized Navigation Element Tests

        /// <summary>
        /// A Groups element placed directly in a Tab (instead of inside Pages) is reported with the canonical form, not silently dropped.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithGroupsOutsidePages_LogsDotNetDocs002WithCanonicalForm()
        {
            var xml = """
                <Tab Name="Learn" Icon="book-open">
                    <Groups>
                        <Group Name="Overview" Icon="house">
                            <Pages>index;learn/what-is-odata</Pages>
                        </Group>
                    </Groups>
                </Tab>
                """;

            var result = _task.ParseTabConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Tab.Should().Be("Learn");
            result.Pages.Should().BeNull();
            result.Groups.Should().BeNull();
            var warning = ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().ContainSingle(w => w.Code == "DOTNETDOCS002").Subject;
            warning.Message.Should().Be("MintlifyTemplate: <Groups> inside <Tab Name=\"Learn\"> is not supported there and was ignored. Wrap groups in <Pages>: <Tab><Pages><Groups><Group Name=\"...\">...</Group></Groups></Pages></Tab>.");
        }

        /// <summary>
        /// The canonical Pages/Groups form in a Tab parses every group and logs no DOTNETDOCS002 warning.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithCanonicalPagesGroups_LogsNoDotNetDocs002()
        {
            var xml = """
                <Tab Name="Learn" Icon="book-open" Directory="learn">
                    <Graphql Source="schema.graphql" />
                    <Thumbnail Preset="dark" />
                    <Pages>
                        <Groups>
                            <Group Name="Overview" Icon="house">
                                <Pages>index;learn/what-is-odata</Pages>
                            </Group>
                            <Group Name="Get started" Icon="play">
                                <Pages>learn/getting-started</Pages>
                            </Group>
                        </Groups>
                    </Pages>
                </Tab>
                """;

            var result = _task.ParseTabConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Pages.Should().HaveCount(2);
            var overview = result.Pages![0].Should().BeOfType<GroupConfig>().Subject;
            overview.Group.Should().Be("Overview");
            overview.Pages.Should().Equal("index", "learn/what-is-odata");
            var getStarted = result.Pages[1].Should().BeOfType<GroupConfig>().Subject;
            getStarted.Group.Should().Be("Get started");
            getStarted.Pages.Should().Equal("learn/getting-started");
            ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().NotContain(w => w.Code == "DOTNETDOCS002");
        }

        /// <summary>
        /// Groups placed directly in the Navigation root is reported against Navigation without exposing the synthetic template root.
        /// </summary>
        [TestMethod]
        public void ParseMintlifyTemplate_WithGroupsOutsideNavigationPages_LogsDotNetDocs002()
        {
            var xml = """
                <Name>OData</Name>
                <Navigation>
                    <Groups>
                        <Group Name="Overview">
                            <Pages>index</Pages>
                        </Group>
                    </Groups>
                </Navigation>
                """;

            var (config, _) = _task.ParseMintlifyTemplate(xml);

            config.Should().NotBeNull();
            config!.Navigation!.Pages.Should().BeNull();
            config.Navigation.Groups.Should().BeNull();
            var warning = ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().ContainSingle(w => w.Code == "DOTNETDOCS002").Subject;
            warning.Message.Should().Be("MintlifyTemplate: <Groups> inside <Navigation> is not supported there and was ignored. Wrap groups in <Pages>: <Navigation><Pages><Groups><Group Name=\"...\">...</Group></Groups></Pages></Navigation>.");
        }

        /// <summary>
        /// Anchors, dropdowns, and products each report a misplaced Groups element.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithGroupsOutsidePagesInEachSectionType_LogsOneWarningPerSection()
        {
            var xml = """
                <Navigation>
                    <Anchors>
                        <Anchor Name="Docs"><Groups><Group Name="A"><Pages>a</Pages></Group></Groups></Anchor>
                    </Anchors>
                    <Dropdowns>
                        <Dropdown Name="Platform"><Groups><Group Name="B"><Pages>b</Pages></Group></Groups></Dropdown>
                    </Dropdowns>
                    <Products>
                        <Product Name="Core"><Groups><Group Name="C"><Pages>c</Pages></Group></Groups></Product>
                    </Products>
                </Navigation>
                """;

            var result = _task.ParseNavigationConfig(XElement.Parse(xml));

            result.Anchors![0].Pages.Should().BeEmpty();
            result.Dropdowns![0].Pages.Should().BeEmpty();
            result.Products![0].Pages.Should().BeEmpty();
            ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Where(w => w.Code == "DOTNETDOCS002").Select(w => w.Message).Should().Equal(
                "MintlifyTemplate: <Groups> inside <Anchor Name=\"Docs\"> is not supported there and was ignored. Wrap groups in <Pages>: <Anchor><Pages><Groups><Group Name=\"...\">...</Group></Groups></Pages></Anchor>.",
                "MintlifyTemplate: <Groups> inside <Dropdown Name=\"Platform\"> is not supported there and was ignored. Wrap groups in <Pages>: <Dropdown><Pages><Groups><Group Name=\"...\">...</Group></Groups></Pages></Dropdown>.",
                "MintlifyTemplate: <Groups> inside <Product Name=\"Core\"> is not supported there and was ignored. Wrap groups in <Pages>: <Product><Pages><Groups><Group Name=\"...\">...</Group></Groups></Pages></Product>.");
        }

        /// <summary>
        /// An unknown child element of a Tab is reported with the list of recognized children.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithUnknownChildElement_LogsRecognizedChildren()
        {
            var xml = """<Tab Name="Learn"><Badge>new</Badge></Tab>""";

            var result = _task.ParseTabConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Tab.Should().Be("Learn");
            var warning = ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().ContainSingle(w => w.Code == "DOTNETDOCS002").Subject;
            warning.Message.Should().Be("MintlifyTemplate: <Badge> inside <Tab Name=\"Learn\"> is not supported there and was ignored. Recognized child elements of <Tab> are <Directory>, <Graphql>, <Icon>, <Mcp>, <Pages>, <Thumbnail>.");
        }

        /// <summary>
        /// A non-Tab element inside Tabs is reported instead of silently dropped, and the real tabs still parse.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithWrongItemInTabs_LogsDotNetDocs002()
        {
            var xml = """
                <Navigation>
                    <Tabs>
                        <Tab Name="Learn" Href="/learn" />
                        <Anchor Name="Stray" Href="/stray" />
                    </Tabs>
                </Navigation>
                """;

            var result = _task.ParseNavigationConfig(XElement.Parse(xml));

            result.Tabs.Should().ContainSingle().Which.Tab.Should().Be("Learn");
            var warning = ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().ContainSingle(w => w.Code == "DOTNETDOCS002").Subject;
            warning.Message.Should().Be("MintlifyTemplate: <Anchor Name=\"Stray\"> inside <Tabs> in <Navigation> is not supported there and was ignored. Only <Tab> elements are recognized inside <Tabs>.");
        }

        /// <summary>
        /// A Group placed directly in Pages (without the Groups wrapper) is reported with the wrapped form.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithGroupDirectlyInPages_LogsWrapInGroups()
        {
            var xml = """
                <Tab Name="Query">
                    <Pages>
                        <Group Name="The craft"><Pages>query/index</Pages></Group>
                    </Pages>
                </Tab>
                """;

            var result = _task.ParseTabConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Pages.Should().BeNull();
            var warning = ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().ContainSingle(w => w.Code == "DOTNETDOCS002").Subject;
            warning.Message.Should().Be("MintlifyTemplate: <Group Name=\"The craft\"> inside <Pages> in <Tab Name=\"Query\"> is not supported there and was ignored. Wrap it in <Groups>: <Pages><Groups><Group Name=\"...\">...</Group></Groups></Pages>.");
        }

        /// <summary>
        /// An unknown element in Pages is reported while recognized page entries next to it are kept in order.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithUnknownElementInPages_KeepsPagesAndLogsDotNetDocs002()
        {
            var xml = """
                <Tab Name="Build">
                    <Pages>
                        <Page>build/index</Page>
                        <Item>build/dotnet</Item>
                        <Link Href="https://example.com" Title="Example" />
                    </Pages>
                </Tab>
                """;

            var result = _task.ParseTabConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Pages.Should().HaveCount(2);
            result.Pages![0].Should().Be("build/index");
            var link = result.Pages[1].Should().BeOfType<NavigationLinkConfig>().Subject;
            link.Href.Should().Be("https://example.com");
            var warning = ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().ContainSingle(w => w.Code == "DOTNETDOCS002").Subject;
            warning.Message.Should().Be("MintlifyTemplate: <Item> inside <Pages> in <Tab Name=\"Build\"> is not supported there and was ignored. Recognized children are <Groups>, <Page>, <Link>, <SourceRef>, and elements with Type=\"link\".");
        }

        /// <summary>
        /// Semicolon-delimited text mixed with child elements in Pages is reported because only the elements are read.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithTextMixedWithGroupsInPages_LogsIgnoredText()
        {
            var xml = """
                <Tab Name="Consume">
                    <Pages>
                        consume/index;
                        <Groups>
                            <Group Name="Clients"><Pages>consume/http</Pages></Group>
                        </Groups>
                    </Pages>
                </Tab>
                """;

            var result = _task.ParseTabConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Pages.Should().ContainSingle().Which.Should().BeOfType<GroupConfig>().Which.Group.Should().Be("Clients");
            var warning = ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().ContainSingle(w => w.Code == "DOTNETDOCS002").Subject;
            warning.Message.Should().Be("MintlifyTemplate: the text 'consume/index;' inside <Pages> in <Tab Name=\"Consume\"> was ignored because it also contains child elements. Use <Page> elements for pages that sit alongside <Groups>.");
        }

        /// <summary>
        /// A non-Group element inside Groups is reported, and the sibling groups still parse.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithPageInsideGroups_LogsDotNetDocs002()
        {
            var xml = """
                <Tab Name="Reference">
                    <Pages>
                        <Groups>
                            <Page>reference/spec-map</Page>
                            <Group Name="Specs"><Pages>reference/whats-new</Pages></Group>
                        </Groups>
                    </Pages>
                </Tab>
                """;

            var result = _task.ParseTabConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Pages.Should().ContainSingle().Which.Should().BeOfType<GroupConfig>().Which.Group.Should().Be("Specs");
            var warning = ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().ContainSingle(w => w.Code == "DOTNETDOCS002").Subject;
            warning.Message.Should().Be("MintlifyTemplate: <Page> inside <Groups> in <Pages> in <Tab Name=\"Reference\"> is not supported there and was ignored. Only <Group> elements are recognized inside <Groups>.");
        }

        /// <summary>
        /// When a Group has both a Groups wrapper and direct Group children, the direct children are reported instead of silently dropped.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithGroupsWrapperAndDirectGroup_LogsIgnoredDirectGroup()
        {
            var xml = """
                <Group Name="Parent">
                    <Groups>
                        <Group Name="Wrapped"><Pages>wrapped</Pages></Group>
                    </Groups>
                    <Group Name="Direct"><Pages>direct</Pages></Group>
                </Group>
                """;

            var result = _task.ParseGroupConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Pages.Should().ContainSingle().Which.Should().BeOfType<GroupConfig>().Which.Group.Should().Be("Wrapped");
            var warning = ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().ContainSingle(w => w.Code == "DOTNETDOCS002").Subject;
            warning.Message.Should().Be("MintlifyTemplate: <Group Name=\"Direct\"> inside <Group Name=\"Parent\"> is not supported there and was ignored. <Group> also has a <Groups> element, so only groups inside <Groups> are read. Move it inside <Groups>.");
        }

        #endregion

        #region Navigation Item Property Tests

        /// <summary>
        /// Hidden parses on every navigation item type that docs.json allows it on.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithHiddenOnEachItemType_ParsesHidden()
        {
            var xml = """
                <Navigation>
                    <Tabs>
                        <Tab Name="Internal" Hidden="true">
                            <Pages>
                                <Groups>
                                    <Group Name="Drafts" Hidden="True"><Pages>drafts/index</Pages></Group>
                                </Groups>
                            </Pages>
                        </Tab>
                    </Tabs>
                    <Anchors>
                        <Anchor Name="Blog" Href="/blog" Hidden="false" />
                    </Anchors>
                    <Dropdowns>
                        <Dropdown Name="Labs" Href="/labs" Hidden="true" />
                    </Dropdowns>
                    <Products>
                        <Product Name="Legacy" Href="/legacy" Hidden="true" />
                    </Products>
                </Navigation>
                """;

            var result = _task.ParseNavigationConfig(XElement.Parse(xml));

            result.Tabs![0].Hidden.Should().BeTrue();
            result.Tabs[0].Pages![0].Should().BeOfType<GroupConfig>().Which.Hidden.Should().BeTrue();
            result.Anchors![0].Hidden.Should().BeFalse();
            result.Dropdowns![0].Hidden.Should().BeTrue();
            result.Products![0].Hidden.Should().BeTrue();
            ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().BeEmpty();
        }

        /// <summary>
        /// A missing, empty, or non-boolean Hidden attribute leaves Hidden unset so docs.json omits it.
        /// </summary>
        [TestMethod]
        [DataRow(null)]
        [DataRow("")]
        [DataRow("   ")]
        [DataRow("yes")]
        [DataRow("1")]
        public void ParseTabConfig_WithMissingOrInvalidHidden_LeavesHiddenNull(string? value)
        {
            var element = new XElement("Tab", new XAttribute("Name", "Learn"));
            if (value is not null)
            {
                element.SetAttributeValue("Hidden", value);
            }

            var result = _task.ParseTabConfig(element);

            result.Should().NotBeNull();
            result!.Hidden.Should().BeNull();
        }

        /// <summary>
        /// An Icon element sets the icon name, library, and style from attributes.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithIconElement_ParsesNameLibraryAndStyle()
        {
            var xml = """<Tab Name="Build"><Icon Name="hammer" Library="lucide" Style="solid" /></Tab>""";

            var result = _task.ParseTabConfig(XElement.Parse(xml));

            result!.Icon.Should().NotBeNull();
            result.Icon!.Name.Should().Be("hammer");
            result.Icon.Library.Should().Be("lucide");
            result.Icon.Style.Should().Be("solid");
            ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().BeEmpty();
        }

        /// <summary>
        /// The Icon attribute supplies the name while the Icon element adds the style, on groups as well as tabs.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithIconAttributeAndStyleElement_CombinesThem()
        {
            var xml = """
                <Group Name="Overview" Icon="house">
                    <Icon Name="ignored" Style="duotone" />
                    <Pages>index</Pages>
                </Group>
                """;

            var result = _task.ParseGroupConfig(XElement.Parse(xml));

            result!.Icon!.Name.Should().Be("house");
            result.Icon.Library.Should().BeNull();
            result.Icon.Style.Should().Be("duotone");
        }

        /// <summary>
        /// The Icon element also accepts child elements, and text as the name.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithIconElementChildrenAndText_ParsesBothForms()
        {
            var xml = """
                <Navigation>
                    <Anchors>
                        <Anchor Name="Docs" Href="/docs">
                            <Icon><Name>book</Name><Library>tabler</Library><Style>light</Style></Icon>
                        </Anchor>
                    </Anchors>
                    <Products>
                        <Product Name="Core" Href="/core"><Icon>box</Icon></Product>
                    </Products>
                </Navigation>
                """;

            var result = _task.ParseNavigationConfig(XElement.Parse(xml));

            var anchorIcon = result.Anchors![0].Icon!;
            anchorIcon.Name.Should().Be("book");
            anchorIcon.Library.Should().Be("tabler");
            anchorIcon.Style.Should().Be("light");
            var productIcon = result.Products![0].Icon!;
            productIcon.Name.Should().Be("box");
            productIcon.Library.Should().BeNull();
            productIcon.Style.Should().BeNull();
        }

        /// <summary>
        /// An Icon element with no name anywhere is reported and leaves the icon unset.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithIconElementWithoutName_LogsDotNetDocs002AndLeavesIconNull()
        {
            var xml = """<Tab Name="Build"><Icon Library="lucide" /></Tab>""";

            var result = _task.ParseTabConfig(XElement.Parse(xml));

            result!.Icon.Should().BeNull();
            var warning = ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().ContainSingle(w => w.Code == "DOTNETDOCS002").Subject;
            warning.Message.Should().Be("MintlifyTemplate: <Icon> inside <Tab Name=\"Build\"> has no Name and was ignored.");
        }

        /// <summary>
        /// A Color attribute applies one color to both light and dark mode.
        /// </summary>
        [TestMethod]
        public void ParseAnchorConfig_WithColorAttribute_SetsBothModes()
        {
            var xml = """<Anchor Name="Blog" Href="/blog" Color="#419AC5" />""";

            var result = _task.ParseAnchorConfig(XElement.Parse(xml));

            result!.Color.Should().NotBeNull();
            result.Color!.Light.Should().Be("#419AC5");
            result.Color.Dark.Should().Be("#419AC5");
        }

        /// <summary>
        /// A Color element sets each mode from attributes, child elements, or text.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithColorElementForms_ParsesEachForm()
        {
            var xml = """
                <Navigation>
                    <Anchors>
                        <Anchor Name="Attributes" Href="/a"><Color Light="#419AC5" Dark="#3CD0E2" /></Anchor>
                        <Anchor Name="Children" Href="/b"><Color><Dark>#3CD0E2</Dark></Color></Anchor>
                        <Anchor Name="Text" Href="/c"><Color>#FFF</Color></Anchor>
                    </Anchors>
                </Navigation>
                """;

            var result = _task.ParseNavigationConfig(XElement.Parse(xml));

            result.Anchors![0].Color!.Light.Should().Be("#419AC5");
            result.Anchors[0].Color!.Dark.Should().Be("#3CD0E2");
            result.Anchors[1].Color!.Light.Should().BeNull();
            result.Anchors[1].Color!.Dark.Should().Be("#3CD0E2");
            result.Anchors[2].Color!.Light.Should().Be("#FFF");
            result.Anchors[2].Color!.Dark.Should().Be("#FFF");
            ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().BeEmpty();
        }

        /// <summary>
        /// The Color attribute takes precedence over a Color element, matching the parser's attribute-first convention.
        /// </summary>
        [TestMethod]
        public void ParseDropdownConfig_WithColorAttributeAndElement_UsesAttribute()
        {
            var xml = """<Dropdown Name="Labs" Href="/labs" Color="#000000"><Color Light="#FFFFFF" /></Dropdown>""";

            var result = _task.ParseDropdownConfig(XElement.Parse(xml));

            result!.Color!.Light.Should().Be("#000000");
            result.Color.Dark.Should().Be("#000000");
        }

        /// <summary>
        /// An empty Color element is reported and leaves the color unset.
        /// </summary>
        [TestMethod]
        [DataRow("<Color />")]
        [DataRow("<Color Light=\" \" />")]
        [DataRow("<Color><Light /></Color>")]
        public void ParseDropdownConfig_WithEmptyColorElement_LogsDotNetDocs002AndLeavesColorNull(string colorXml)
        {
            var xml = $"""<Dropdown Name="Labs" Href="/labs">{colorXml}</Dropdown>""";

            var result = _task.ParseDropdownConfig(XElement.Parse(xml));

            result!.Color.Should().BeNull();
            var warning = ((TestBuildEngine)_task.BuildEngine).LoggedWarnings.Should().ContainSingle(w => w.Code == "DOTNETDOCS002").Subject;
            warning.Message.Should().Be("MintlifyTemplate: <Color> inside <Dropdown Name=\"Labs\"> has no Light or Dark color and was ignored.");
        }

        /// <summary>
        /// Description parses on a dropdown, and a whitespace-only value leaves it unset.
        /// </summary>
        [TestMethod]
        [DataRow("Experimental features", "Experimental features")]
        [DataRow("   ", null)]
        [DataRow(null, null)]
        public void ParseDropdownConfig_WithDescription_ParsesDescription(string? value, string? expected)
        {
            var element = new XElement("Dropdown", new XAttribute("Name", "Labs"), new XAttribute("Href", "/labs"));
            if (value is not null)
            {
                element.SetAttributeValue("Description", value);
            }

            var result = _task.ParseDropdownConfig(element);

            result!.Description.Should().Be(expected);
        }

        /// <summary>
        /// Parsed hidden, icon, color, and description values serialize to the docs.json shapes the schema defines.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithNewItemProperties_SerializesToSchemaShapes()
        {
            var xml = """
                <Navigation>
                    <Dropdowns>
                        <Dropdown Name="Labs" Href="/labs" Description="Experimental" Hidden="true">
                            <Icon Name="flask" Library="lucide" />
                            <Color Light="#419AC5" Dark="#3CD0E2" />
                        </Dropdown>
                    </Dropdowns>
                </Navigation>
                """;

            var result = _task.ParseNavigationConfig(XElement.Parse(xml));
            var json = System.Text.Json.JsonSerializer.Serialize(result.Dropdowns![0], global::Mintlify.Core.MintlifyConstants.JsonSerializerOptions);
            using var document = System.Text.Json.JsonDocument.Parse(json);
            var root = document.RootElement;

            root.GetProperty("hidden").GetBoolean().Should().BeTrue();
            root.GetProperty("description").GetString().Should().Be("Experimental");
            root.GetProperty("icon").GetProperty("name").GetString().Should().Be("flask");
            root.GetProperty("icon").GetProperty("library").GetString().Should().Be("lucide");
            root.GetProperty("icon").TryGetProperty("style", out _).Should().BeFalse();
            root.GetProperty("color").GetProperty("light").GetString().Should().Be("#419AC5");
            root.GetProperty("color").GetProperty("dark").GetString().Should().Be("#3CD0E2");
        }

        #endregion

        #region DocumentationReference Integration Tests

        [TestMethod]
        public void Task_WithNoResolvedDocumentationReferences_ExecutesWithoutReferences()
        {
            _task.ResolvedDocumentationReferences = null;

            _task.ResolvedDocumentationReferences.Should().BeNull();
        }

        [TestMethod]
        public void Task_WithEmptyResolvedDocumentationReferences_ExecutesWithoutReferences()
        {
            _task.ResolvedDocumentationReferences = [];

            _task.ResolvedDocumentationReferences.Should().BeEmpty();
        }

        [TestMethod]
        public void Task_CanAcceptResolvedDocumentationReferences()
        {
            var references = new ITaskItem[]
            {
                new TaskItem("ServiceA.docsproj")
            };
            references[0].SetMetadata("ProjectPath", @"D:\projects\ServiceA\ServiceA.docsproj");
            references[0].SetMetadata("DocumentationRoot", @"D:\projects\ServiceA\docs");
            references[0].SetMetadata("DestinationPath", "services/service-a");
            references[0].SetMetadata("IntegrationType", "Tabs");
            references[0].SetMetadata("DocumentationType", "Mintlify");
            references[0].SetMetadata("NavigationFilePath", @"D:\projects\ServiceA\docs\docs.json");

            _task.ResolvedDocumentationReferences = references;

            _task.ResolvedDocumentationReferences.Should().ContainSingle();
            _task.ResolvedDocumentationReferences[0].GetMetadata("ProjectPath").Should().Be(@"D:\projects\ServiceA\ServiceA.docsproj");
            _task.ResolvedDocumentationReferences[0].GetMetadata("DocumentationRoot").Should().Be(@"D:\projects\ServiceA\docs");
            _task.ResolvedDocumentationReferences[0].GetMetadata("DestinationPath").Should().Be("services/service-a");
            _task.ResolvedDocumentationReferences[0].GetMetadata("IntegrationType").Should().Be("Tabs");
            _task.ResolvedDocumentationReferences[0].GetMetadata("DocumentationType").Should().Be("Mintlify");
            _task.ResolvedDocumentationReferences[0].GetMetadata("NavigationFilePath").Should().Be(@"D:\projects\ServiceA\docs\docs.json");
        }

        [TestMethod]
        public void Task_WithMultipleResolvedDocumentationReferences_AcceptsAll()
        {
            var references = new ITaskItem[]
            {
                new TaskItem("ServiceA.docsproj"),
                new TaskItem("ServiceB.docsproj"),
                new TaskItem("ServiceC.docsproj")
            };

            for (int i = 0; i < references.Length; i++)
            {
                references[i].SetMetadata("ProjectPath", $@"D:\projects\Service{(char)('A' + i)}\Service{(char)('A' + i)}.docsproj");
                references[i].SetMetadata("DocumentationRoot", $@"D:\projects\Service{(char)('A' + i)}\docs");
                references[i].SetMetadata("DestinationPath", $"services/service-{(char)('a' + i)}");
                references[i].SetMetadata("IntegrationType", "Tabs");
                references[i].SetMetadata("DocumentationType", "Mintlify");
                references[i].SetMetadata("NavigationFilePath", $@"D:\projects\Service{(char)('A' + i)}\docs\docs.json");
            }

            _task.ResolvedDocumentationReferences = references;

            _task.ResolvedDocumentationReferences.Should().HaveCount(3);

            for (int i = 0; i < 3; i++)
            {
                _task.ResolvedDocumentationReferences[i].GetMetadata("DestinationPath").Should().Be($"services/service-{(char)('a' + i)}");
            }
        }

        [TestMethod]
        public void Task_WithResolvedDocumentationReferences_AcceptsVariousIntegrationTypes()
        {
            var references = new ITaskItem[]
            {
                new TaskItem("Tabs.docsproj"),
                new TaskItem("Products.docsproj")
            };

            references[0].SetMetadata("IntegrationType", "Tabs");
            references[0].SetMetadata("DocumentationType", "Mintlify");
            references[1].SetMetadata("IntegrationType", "Products");
            references[1].SetMetadata("DocumentationType", "Mintlify");

            _task.ResolvedDocumentationReferences = references;

            _task.ResolvedDocumentationReferences.Should().HaveCount(2);
            _task.ResolvedDocumentationReferences[0].GetMetadata("IntegrationType").Should().Be("Tabs");
            _task.ResolvedDocumentationReferences[1].GetMetadata("IntegrationType").Should().Be("Products");
        }

        [TestMethod]
        public void Task_WithResolvedDocumentationReferences_AcceptsVariousDocumentationTypes()
        {
            var references = new ITaskItem[]
            {
                new TaskItem("Mintlify.docsproj"),
                new TaskItem("DocFX.docsproj"),
                new TaskItem("MkDocs.docsproj")
            };

            references[0].SetMetadata("DocumentationType", "Mintlify");
            references[1].SetMetadata("DocumentationType", "DocFX");
            references[2].SetMetadata("DocumentationType", "MkDocs");

            _task.ResolvedDocumentationReferences = references;

            _task.ResolvedDocumentationReferences.Should().HaveCount(3);
            _task.ResolvedDocumentationReferences[0].GetMetadata("DocumentationType").Should().Be("Mintlify");
            _task.ResolvedDocumentationReferences[1].GetMetadata("DocumentationType").Should().Be("DocFX");
            _task.ResolvedDocumentationReferences[2].GetMetadata("DocumentationType").Should().Be("MkDocs");
        }

        [TestMethod]
        public void Task_WithResolvedDocumentationReferences_AcceptsComplexPaths()
        {
            var references = new ITaskItem[]
            {
                new TaskItem("Service.docsproj")
            };

            references[0].SetMetadata("ProjectPath", @"..\..\services\AuthService\AuthService.docsproj");
            references[0].SetMetadata("DocumentationRoot", @"..\..\services\AuthService\docs");
            references[0].SetMetadata("DestinationPath", "services/auth");
            references[0].SetMetadata("NavigationFilePath", @"..\..\services\AuthService\docs\docs.json");
            references[0].SetMetadata("IntegrationType", "Tabs");
            references[0].SetMetadata("DocumentationType", "Mintlify");

            _task.ResolvedDocumentationReferences = references;

            _task.ResolvedDocumentationReferences[0].GetMetadata("ProjectPath").Should().Be(@"..\..\services\AuthService\AuthService.docsproj");
            _task.ResolvedDocumentationReferences[0].GetMetadata("DocumentationRoot").Should().Be(@"..\..\services\AuthService\docs");
            _task.ResolvedDocumentationReferences[0].GetMetadata("DestinationPath").Should().Be("services/auth");
        }

        [TestMethod]
        public void Task_WithResolvedDocumentationReferences_AcceptsUnixStylePaths()
        {
            var references = new ITaskItem[]
            {
                new TaskItem("Service.docsproj")
            };

            references[0].SetMetadata("ProjectPath", "/home/user/projects/ServiceA/ServiceA.docsproj");
            references[0].SetMetadata("DocumentationRoot", "/home/user/projects/ServiceA/docs");
            references[0].SetMetadata("DestinationPath", "services/service-a");
            references[0].SetMetadata("NavigationFilePath", "/home/user/projects/ServiceA/docs/docs.json");
            references[0].SetMetadata("IntegrationType", "Tabs");
            references[0].SetMetadata("DocumentationType", "Mintlify");

            _task.ResolvedDocumentationReferences = references;

            _task.ResolvedDocumentationReferences[0].GetMetadata("ProjectPath").Should().Be("/home/user/projects/ServiceA/ServiceA.docsproj");
            _task.ResolvedDocumentationReferences[0].GetMetadata("DocumentationRoot").Should().Be("/home/user/projects/ServiceA/docs");
        }

        [TestMethod]
        public void Task_WithResolvedDocumentationReferences_AcceptsEmptyNavigationFilePath()
        {
            var references = new ITaskItem[]
            {
                new TaskItem("Service.docsproj")
            };

            references[0].SetMetadata("ProjectPath", @"D:\projects\ServiceA\ServiceA.docsproj");
            references[0].SetMetadata("DocumentationRoot", @"D:\projects\ServiceA\docs");
            references[0].SetMetadata("DestinationPath", "services/service-a");
            references[0].SetMetadata("NavigationFilePath", "");
            references[0].SetMetadata("IntegrationType", "Tabs");
            references[0].SetMetadata("DocumentationType", "Mintlify");

            _task.ResolvedDocumentationReferences = references;

            _task.ResolvedDocumentationReferences[0].GetMetadata("NavigationFilePath").Should().BeEmpty();
        }

        [TestMethod]
        public void Task_WithResolvedDocumentationReferences_SupportsNestedDestinationPaths()
        {
            var references = new ITaskItem[]
            {
                new TaskItem("Service.docsproj")
            };

            references[0].SetMetadata("DestinationPath", "services/microservices/auth/v2");
            references[0].SetMetadata("DocumentationType", "Mintlify");
            references[0].SetMetadata("IntegrationType", "Tabs");

            _task.ResolvedDocumentationReferences = references;

            _task.ResolvedDocumentationReferences[0].GetMetadata("DestinationPath").Should().Be("services/microservices/auth/v2");
        }

        [TestMethod]
        public void Task_ResolvedDocumentationReferences_CanBeSetMultipleTimes()
        {
            var references1 = new ITaskItem[]
            {
                new TaskItem("ServiceA.docsproj")
            };

            _task.ResolvedDocumentationReferences = references1;
            _task.ResolvedDocumentationReferences.Should().ContainSingle();

            var references2 = new ITaskItem[]
            {
                new TaskItem("ServiceB.docsproj"),
                new TaskItem("ServiceC.docsproj")
            };

            _task.ResolvedDocumentationReferences = references2;
            _task.ResolvedDocumentationReferences.Should().HaveCount(2);
        }

        #endregion

        #region Schema Gap 2026 Parser Tests

        /// <summary>
        /// Tests that ParseMintlifyTemplate reads Public, ThemeVersion, Variables, Markdown, and Packages.
        /// </summary>
        [TestMethod]
        public void ParseMintlifyTemplate_WithNewRootProperties_ParsesCorrectly()
        {
            var xml = """
                <Name>Example</Name>
                <Theme>mint</Theme>
                <Public>true</Public>
                <ThemeVersion>2</ThemeVersion>
                <Variables>
                    <Variable Name="apiVersion">v2</Variable>
                </Variables>
                <Markdown>
                    <Schema>false</Schema>
                    <Instructions>Always cite the API version.;Prefer the TypeScript SDK.</Instructions>
                </Markdown>
                <Packages>
                    <Ssr>false</Ssr>
                    <Provider>/snippets/provider.jsx</Provider>
                    <Css>@acme/ui/dist/styles.css</Css>
                    <Registries>
                        <Registry Scope="@acme" Url="https://npm.acme.com/" />
                    </Registries>
                </Packages>
                """;

            var (config, _) = _task.ParseMintlifyTemplate(xml);

            config.Should().NotBeNull();
            config!.Public.Should().BeTrue();
            config.ThemeVersion.Should().Be(2);
            config.Variables.Should().ContainKey("apiVersion").WhoseValue.Should().Be("v2");
            config.Markdown.Should().NotBeNull();
            config.Markdown!.Schema.Should().BeFalse();
            config.Markdown.Instructions.Should().Equal("Always cite the API version.", "Prefer the TypeScript SDK.");
            config.Packages.Should().NotBeNull();
            config.Packages!.Ssr.Should().BeFalse();
            config.Packages.Provider.Should().Be("/snippets/provider.jsx");
            config.Packages.Css.Should().Contain("@acme/ui/dist/styles.css");
            config.Packages.Registries.Should().ContainKey("@acme").WhoseValue.Should().Be("https://npm.acme.com/");
        }

        /// <summary>
        /// Tests that ParseBannerConfig reads type, color, content, and dismissible.
        /// </summary>
        [TestMethod]
        public void ParseBannerConfig_WithTypeAndColor_ParsesCorrectly()
        {
            var xml = """
                <Banner>
                    <Content>Scheduled maintenance tonight.</Content>
                    <Dismissible>true</Dismissible>
                    <Type>warning</Type>
                    <Color>
                        <Light>#B45309</Light>
                        <Dark>#F59E0B</Dark>
                    </Color>
                </Banner>
                """;

            var result = _task.ParseBannerConfig(XElement.Parse(xml));

            result.Content.Should().Be("Scheduled maintenance tonight.");
            result.Dismissible.Should().BeTrue();
            result.Type.Should().Be("warning");
            result.Color.Should().NotBeNull();
            result.Color!.Light.Should().Be("#B45309");
            result.Color.Dark.Should().Be("#F59E0B");
        }

        /// <summary>
        /// Tests that ParseSeoConfig reads trailingSlash, organization, and paths.
        /// </summary>
        [TestMethod]
        public void ParseSeoConfig_WithPathsAndOrganization_ParsesCorrectly()
        {
            var xml = """
                <Seo>
                    <Indexing>all</Indexing>
                    <TrailingSlash>true</TrailingSlash>
                    <Metatags>
                        <Meta Name="og:site_name" Value="Example Co. Docs" />
                    </Metatags>
                    <Organization>
                        <Id>https://example.com/#organization</Id>
                        <Name>Example Co.</Name>
                        <LegalName>Example Co. Inc.</LegalName>
                        <Url>https://example.com</Url>
                        <Logo>https://example.com/logo.png</Logo>
                        <SameAs>https://github.com/example;https://x.com/example</SameAs>
                    </Organization>
                    <Paths>
                        <Path Value="guides/v2">
                            <Metatags>
                                <Meta Name="robots" Value="noindex" />
                            </Metatags>
                        </Path>
                    </Paths>
                </Seo>
                """;

            var result = _task.ParseSeoConfig(XElement.Parse(xml));

            result.Indexing.Should().Be("all");
            result.TrailingSlash.Should().BeTrue();
            result.Metatags.Should().ContainKey("og:site_name").WhoseValue.Should().Be("Example Co. Docs");
            result.Organization.Should().NotBeNull();
            result.Organization!.LegalName.Should().Be("Example Co. Inc.");
            result.Organization.SameAs.Should().Equal("https://github.com/example", "https://x.com/example");
            result.Paths.Should().ContainSingle();
            result.Paths![0].Path.Should().Be("guides/v2");
            result.Paths[0].Metatags.Should().ContainKey("robots").WhoseValue.Should().Be("noindex");
        }

        /// <summary>
        /// Tests that ParseThumbnailsConfig reads preset, surface, eyebrow, and font source/format.
        /// </summary>
        [TestMethod]
        public void ParseThumbnailsConfig_WithPresetSurfaceEyebrow_ParsesCorrectly()
        {
            var xml = """
                <Thumbnails>
                    <Appearance>dark</Appearance>
                    <Preset>headline</Preset>
                    <Surface>brand</Surface>
                    <Eyebrow>
                        <Source>tab</Source>
                        <Style>pill</Style>
                        <Color>#419AC5</Color>
                    </Eyebrow>
                    <Fonts>
                        <Family>Inter</Family>
                        <Source>https://example.com/inter.woff</Source>
                        <Format>woff</Format>
                    </Fonts>
                </Thumbnails>
                """;

            var result = _task.ParseThumbnailsConfig(XElement.Parse(xml));

            result.Preset.Should().Be("headline");
            result.Surface.Should().Be("brand");
            result.Eyebrow.Should().NotBeNull();
            result.Eyebrow!.Source.Should().Be("tab");
            result.Eyebrow.Style.Should().Be("pill");
            result.Eyebrow.Color.Should().Be("#419AC5");
            result.Fonts.Should().NotBeNull();
            result.Fonts!.Family.Should().Be("Inter");
            result.Fonts.Source.Should().Be("https://example.com/inter.woff");
            result.Fonts.Format.Should().Be("woff");
        }

        /// <summary>
        /// Tests that Mixpanel region, Segment cdnUrl, OneTrust, and Transcend parse from attributes.
        /// </summary>
        [TestMethod]
        public void ParseIntegrationsConfig_WithNewProvidersAndFields_ParsesCorrectly()
        {
            var xml = """
                <Integrations>
                    <Mixpanel ProjectToken="token" Region="eu" />
                    <Segment Key="write-key" CdnUrl="https://cdn.example.com" />
                    <OneTrust DomainScript="abc-123" CategoryId="C0002" ScriptSource="https://cdn.cookielaw.org/scripttemplates/otSDKStub.js" />
                    <Transcend BundleId="bundle_1" AnalyticsPurpose="Product Analytics" />
                </Integrations>
                """;

            var result = _task.ParseIntegrationsConfig(XElement.Parse(xml));

            result.Mixpanel.Should().NotBeNull();
            result.Mixpanel!.ProjectToken.Should().Be("token");
            result.Mixpanel.Region.Should().Be("eu");
            result.Segment.Should().NotBeNull();
            result.Segment!.Key.Should().Be("write-key");
            result.Segment.CdnUrl.Should().Be("https://cdn.example.com");
            result.OneTrust.Should().NotBeNull();
            result.OneTrust!.DomainScript.Should().Be("abc-123");
            result.OneTrust.CategoryId.Should().Be("C0002");
            result.Transcend.Should().NotBeNull();
            result.Transcend!.BundleId.Should().Be("bundle_1");
            result.Transcend.AnalyticsPurpose.Should().Be("Product Analytics");
        }

        /// <summary>
        /// Tests that a GraphQL string attribute on a tab is parsed as a spec ref.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithGraphqlAttribute_ParsesSource()
        {
            var xml = """<Tab Name="GraphQL API" Graphql="schema.graphql" />""";

            var result = _task.ParseTabConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Graphql.Should().NotBeNull();
            result.Graphql!.Source.Should().Be("schema.graphql");
            result.Graphql.Directory.Should().BeNull();
        }

        /// <summary>
        /// Tests that tab Align and Searchable parse from attributes.
        /// </summary>
        [TestMethod]
        public void ParseTabConfig_WithAlignAndSearchable_ParsesAttributes()
        {
            var xml = """<Tab Name="API" Align="end" Searchable="true" />""";

            var result = _task.ParseTabConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Align.Should().Be("end");
            result.Searchable.Should().BeTrue();
        }

        /// <summary>
        /// Tests that a GraphQL child element with source and directory is parsed on a group.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithGraphqlElement_ParsesSourceAndDirectory()
        {
            var xml = """
                <Group Name="GraphQL API">
                    <Graphql Source="schema.graphql" Directory="api/graphql" />
                    <Pages>graphql/overview</Pages>
                </Group>
                """;

            var result = _task.ParseGroupConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Graphql.Should().NotBeNull();
            result.Graphql!.Source.Should().Be("schema.graphql");
            result.Graphql.Directory.Should().Be("api/graphql");
        }

        /// <summary>
        /// Tests that an MCP string attribute on a group is parsed as a spec ref.
        /// </summary>
        [TestMethod]
        public void ParseGroupConfig_WithMcpAttribute_ParsesSource()
        {
            var xml = """
                <Group Name="MCP Tools" Mcp="mcp.json">
                    <Pages>mcp/overview</Pages>
                </Group>
                """;

            var result = _task.ParseGroupConfig(XElement.Parse(xml));

            result.Should().NotBeNull();
            result!.Mcp.Should().NotBeNull();
            result.Mcp!.Source.Should().Be("mcp.json");
        }

        /// <summary>
        /// Tests that navigation-level graphql and mcp attributes are parsed.
        /// </summary>
        [TestMethod]
        public void ParseNavigationConfig_WithGraphqlAndMcp_ParsesSpecRefs()
        {
            var xml = """
                <Navigation Graphql="schema.graphql">
                    <Mcp Source="mcp.json" Directory="mcp-reference" />
                    <Pages>
                        <Page>index</Page>
                    </Pages>
                </Navigation>
                """;

            var result = _task.ParseNavigationConfig(XElement.Parse(xml));

            result.Graphql.Should().NotBeNull();
            result.Graphql!.Source.Should().Be("schema.graphql");
            result.Mcp.Should().NotBeNull();
            result.Mcp!.Source.Should().Be("mcp.json");
            result.Mcp.Directory.Should().Be("mcp-reference");
        }

        /// <summary>
        /// Tests that GraphQL and MCP attributes parse on anchors, dropdowns, and products.
        /// </summary>
        [TestMethod]
        public void ParseAnchorDropdownProduct_WithGraphqlAndMcp_ParsesSpecRefs()
        {
            var anchor = _task.ParseAnchorConfig(XElement.Parse("""<Anchor Name="API" Graphql="schema.graphql" Mcp="mcp.json" />"""));
            anchor.Should().NotBeNull();
            anchor!.Graphql!.Source.Should().Be("schema.graphql");
            anchor.Mcp!.Source.Should().Be("mcp.json");

            var dropdown = _task.ParseDropdownConfig(XElement.Parse("""
                <Dropdown Name="Products">
                    <Graphql Source="schema.graphql" Directory="api/graphql" />
                </Dropdown>
                """));
            dropdown.Should().NotBeNull();
            dropdown!.Graphql!.Source.Should().Be("schema.graphql");
            dropdown.Graphql.Directory.Should().Be("api/graphql");

            var product = _task.ParseProductConfig(XElement.Parse("""<Product Name="Core" Mcp="mcp.json" />"""));
            product.Should().NotBeNull();
            product!.Mcp!.Source.Should().Be("mcp.json");
        }

        #endregion

        #region Missing Navigation Page Tests

        /// <summary>
        /// Execute logs DOTNETDOCS001 against docs.json for each navigation page whose file was not found, and still succeeds.
        /// </summary>
        [TestMethod]
        public void Execute_TemplateListsMissingPage_LogsDotNetDocs001()
        {
            var outputPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            Directory.CreateDirectory(Path.Combine(outputPath, "guides"));

            try
            {
                File.WriteAllText(Path.Combine(outputPath, "index.mdx"), "# Home");
                File.WriteAllText(Path.Combine(outputPath, "guides", "present.mdx"), "# Present");

                _task.OutputPath = outputPath;
                _task.DocumentationType = "Mintlify";
                _task.HasMintlifyTemplate = true;
                _task.MintlifyTemplate = """
                    <Name>Test</Name>
                    <Navigation>
                        <Pages>
                            <Groups>
                                <Group Name="Guides">
                                    <Pages>guides/present;guides/missing</Pages>
                                </Group>
                            </Groups>
                        </Pages>
                    </Navigation>
                    """;

                _task.Execute().Should().BeTrue();

                var engine = (TestBuildEngine)_task.BuildEngine;
                engine.LoggedErrors.Should().BeEmpty();
                var warning = engine.LoggedWarnings.Should().ContainSingle(w => w.Code == "DOTNETDOCS001").Subject;
                warning.File.Should().Be(Path.Combine(outputPath, "docs.json"));
                warning.Message.Should().Be("docs.json navigation lists 'guides/missing', but guides/missing.mdx or guides/missing.md were not found");
            }
            finally
            {
                Directory.Delete(outputPath, true);
            }
        }

        /// <summary>
        /// Execute logs no DOTNETDOCS001 warning when every navigation page has a file.
        /// </summary>
        [TestMethod]
        public void Execute_TemplatePagesAllExist_LogsNoDotNetDocs001()
        {
            var outputPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            Directory.CreateDirectory(Path.Combine(outputPath, "guides"));

            try
            {
                File.WriteAllText(Path.Combine(outputPath, "index.mdx"), "# Home");
                File.WriteAllText(Path.Combine(outputPath, "guides", "present.mdx"), "# Present");

                _task.OutputPath = outputPath;
                _task.DocumentationType = "Mintlify";
                _task.HasMintlifyTemplate = true;
                _task.MintlifyTemplate = """
                    <Name>Test</Name>
                    <Navigation>
                        <Pages>
                            <Groups>
                                <Group Name="Guides">
                                    <Pages>guides/present</Pages>
                                </Group>
                            </Groups>
                        </Pages>
                    </Navigation>
                    """;

                _task.Execute().Should().BeTrue();

                var engine = (TestBuildEngine)_task.BuildEngine;
                engine.LoggedErrors.Should().BeEmpty();
                engine.LoggedWarnings.Should().NotContain(w => w.Code == "DOTNETDOCS001");
            }
            finally
            {
                Directory.Delete(outputPath, true);
            }
        }

        #endregion

    }

}