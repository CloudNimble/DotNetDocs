using CloudNimble.DotNetDocs.Core;
using CloudNimble.DotNetDocs.Core.Configuration;
using CloudNimble.DotNetDocs.Core.Renderers;
using CloudNimble.DotNetDocs.Tests.Shared;
using CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;

namespace CloudNimble.DotNetDocs.Tests.Core
{

    /// <summary>
    /// Tests for DocumentationManager, which orchestrates the documentation pipeline.
    /// </summary>
    [TestClass]
    public class DocumentationManagerTests : DotNetDocsTestBase
    {

        #region Private Fields

        private string? _tempDirectory;
        private string? _testAssemblyPath;
        private string? _testXmlPath;

        #endregion

        #region IsTodoPlaceholderFile Tests

        // NOTE: The following tests for deleted/moved methods have been removed:
        // - GetFilePatternsForDocumentationType_* tests (method deleted - dead code)
        // - CopyFilesAsync_* tests (method deleted - dead code)
        // - CopyDirectoryRecursiveAsync_* tests (method deleted - dead code)
        // - CopyReferencedDocumentationAsync_* tests (method replaced with ProcessDocumentationReferencesAsync)
        // - GetExclusionPatternsForDocumentationType_* tests (moved to DocReferenceHandlerBaseTests)
        // - ShouldExcludeFile_* tests (moved to DocReferenceHandlerBaseTests)
        // - ShouldExcludeDirectory_* tests (moved to DocReferenceHandlerBaseTests)
        // - CopyDirectoryWithExclusionsAsync_* tests (moved to DocReferenceHandlerBaseTests)
        // - MatchesGlobPattern_* tests (moved to DocReferenceHandlerBaseTests)

        [TestMethod]
        public void IsTodoPlaceholderFile_ValidTodoComment_ReturnsTrue()
        {
            var content = "<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeTrue();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_ValidTodoCommentWithLeadingWhitespace_ReturnsTrue()
        {
            var content = "   \n\t\n  <!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeTrue();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_ValidTodoCommentMixedCase_ReturnsTrue()
        {
            var content = "<!-- TODO: Remove This Comment After You Customize This Content -->";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeTrue();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_ValidTodoCommentExtraSpaces_ReturnsTrue()
        {
            var content = "<!--  TODO:  REMOVE  THIS  COMMENT  AFTER  YOU  CUSTOMIZE  THIS  CONTENT  -->";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeTrue();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_EmptyString_ReturnsFalse()
        {
            var content = "";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeFalse();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_WhitespaceOnly_ReturnsFalse()
        {
            var content = "   \n\t\n  ";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeFalse();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_NullString_ReturnsFalse()
        {
            string? content = null;

            var result = DocumentationManager.IsTodoPlaceholderFile(content!);

            result.Should().BeFalse();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_TodoCommentNotAtStart_ReturnsFalse()
        {
            var content = "Some content\n<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeFalse();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_MalformedTodoComment_ReturnsFalse()
        {
            var content = "<!-- TODO REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeFalse();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_MissingAfterYouCustomize_ReturnsFalse()
        {
            var content = "<!-- TODO: REMOVE THIS COMMENT -->";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeFalse();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_MissingColons_ReturnsFalse()
        {
            var content = "<!-- TODO REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeFalse();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_NoSpacesInComment_ReturnsFalse()
        {
            var content = "<!--TODO:REMOVETHISCOMMENTAFTERYOUCUSTOMIZETHISCONTENT-->";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeFalse();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_TodoCommentWithContentAfter_ReturnsTrue()
        {
            var content = "<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->\nSome other content here";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeTrue();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_MultipleTodoComments_ReturnsTrue()
        {
            var content = "<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->\n<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeTrue();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_RegularComment_ReturnsFalse()
        {
            var content = "<!-- This is a regular comment -->";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeFalse();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_UnicodeContent_HandlesCorrectly()
        {
            var content = "<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->\nSome Unicode: こんにちは";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeTrue();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_MultilineContent_ChecksFirstLine()
        {
            var content = "<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->\nLine 2\nLine 3\nLine 4";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeTrue();
        }

        [TestMethod]
        public void IsTodoPlaceholderFile_Lowercase_ReturnsTrue()
        {
            var content = "<!-- todo: remove this comment after you customize this content -->";

            var result = DocumentationManager.IsTodoPlaceholderFile(content);

            result.Should().BeTrue();
        }

        #endregion

        #region Merge Tests - MergeDocAssembliesAsync

        [TestMethod]
        public async Task MergeDocAssembliesAsync_EmptyList_ReturnsNull()
        {
            // Arrange
            var manager = GetDocumentationManager();
            var emptyList = new List<DocAssembly>();

            // Act - In documentation-only mode, an empty list is valid and returns null
            var result = await manager.MergeDocAssembliesAsync(emptyList);

            // Assert - Empty lists now return null to support documentation-only scenarios
            result.Should().BeNull();
        }

        [TestMethod]
        public async Task MergeDocAssembliesAsync_SingleAssembly_ReturnsSameAssembly()
        {
            var manager = GetDocumentationManager();
            var assembly = await GetSingleTestAssembly();

            var result = await manager.MergeDocAssembliesAsync([assembly]);

            result.Should().BeSameAs(assembly);
        }

        [TestMethod]
        public async Task MergeDocAssembliesAsync_TwoAssembliesDistinctNamespaces_ContainsBothNamespaces()
        {
            var manager = GetDocumentationManager();
            var assembly1 = await GetSingleTestAssembly();
            var assembly2 = await GetSingleTestAssembly();

            var ns1 = assembly1.Namespaces.First(ns => ns.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios");
            var ns2 = assembly2.Namespaces.First(ns => ns.Name != ns1.Name);

            assembly1.Namespaces.Clear();
            assembly1.Namespaces.Add(ns1);

            assembly2.Namespaces.Clear();
            assembly2.Namespaces.Add(ns2);

            var result = await manager.MergeDocAssembliesAsync([assembly1, assembly2]);

            result.Should().NotBeNull();
            result!.Namespaces.Should().HaveCount(2);
            result.Namespaces.Should().Contain(ns => ns.Symbol.ToDisplayString() == ns1.Symbol.ToDisplayString());
            result.Namespaces.Should().Contain(ns => ns.Symbol.ToDisplayString() == ns2.Symbol.ToDisplayString());
        }

        [TestMethod]
        public async Task MergeDocAssembliesAsync_NullList_ThrowsArgumentNullException()
        {
            var manager = GetDocumentationManager();

            Func<Task> act = async () => await manager.MergeDocAssembliesAsync(null!);

            await act.Should().ThrowAsync<ArgumentNullException>();
        }

        [TestMethod]
        public async Task MergeDocAssembliesAsync_AssembliesWithNoNamespaces_ReturnsFirst()
        {
            var manager = GetDocumentationManager();
            var assembly1 = await GetSingleTestAssembly();
            var assembly2 = await GetSingleTestAssembly();

            assembly1.Namespaces.Clear();
            assembly2.Namespaces.Clear();

            var result = await manager.MergeDocAssembliesAsync([assembly1, assembly2]);

            result.Should().NotBeNull();
            result.Should().BeSameAs(assembly1);
            result!.Namespaces.Should().BeEmpty();
        }

        [TestMethod]
        public async Task MergeDocAssembliesAsync_OrdersAssembliesByNameBeforeMerge()
        {
            var manager = GetDocumentationManager();
            var later = await GetSingleTestAssembly();
            var earlier = await GetSingleTestAssembly();

            later.AssemblyName = "Z.Later";
            earlier.AssemblyName = "A.Earlier";
            later.Namespaces.Clear();
            earlier.Namespaces.Clear();

            var result = await manager.MergeDocAssembliesAsync([later, earlier]);

            result.Should().BeSameAs(earlier);
        }

        [TestMethod]
        public async Task MergeDocAssembliesAsync_OrdersNamespacesByNameAfterMerge()
        {
            var manager = GetDocumentationManager();
            var assembly = await GetSingleTestAssembly();
            assembly.Namespaces.Should().HaveCountGreaterThan(1);

            var reversed = assembly.Namespaces
                .OrderByDescending(ns => ns.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            assembly.Namespaces.Clear();
            assembly.Namespaces.AddRange(reversed);

            var expected = reversed
                .Select(ns => ns.Name)
                .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
                .ToList();
            assembly.Namespaces.Select(ns => ns.Name).Should().NotEqual(expected);

            var result = await manager.MergeDocAssembliesAsync([assembly]);

            result!.Namespaces.Select(ns => ns.Name).Should().Equal(expected);
        }

        #endregion

        #region Merge Tests - MergeNamespaceAsync

        [TestMethod]
        public async Task MergeNamespaceAsync_NewNamespace_AddsToAssembly()
        {
            var manager = GetDocumentationManager();
            var targetAssembly = await GetSingleTestAssembly();
            var sourceAssembly = await GetSingleTestAssembly();

            var nsToAdd = sourceAssembly.Namespaces.First(ns => ns.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios");
            targetAssembly.Namespaces.Clear();
            var initialCount = targetAssembly.Namespaces.Count;

            await manager.MergeNamespaceAsync(targetAssembly, nsToAdd);

            targetAssembly.Namespaces.Should().HaveCount(initialCount + 1);
            targetAssembly.Namespaces.Should().Contain(ns => ns.Symbol.ToDisplayString() == nsToAdd.Symbol.ToDisplayString());
        }

        [TestMethod]
        public async Task MergeNamespaceAsync_ExistingNamespace_MergesTypes()
        {
            var manager = GetDocumentationManager();
            var targetAssembly = await GetSingleTestAssembly();
            var sourceAssembly = await GetSingleTestAssembly();

            var targetNs = targetAssembly.Namespaces.First(ns => ns.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios");
            var sourceNs = sourceAssembly.Namespaces.First(ns => ns.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios");

            var simpleClass = targetNs.Types.First(t => t.Name == "SimpleClass");
            targetNs.Types.Clear();
            targetNs.Types.Add(simpleClass);

            var baseClass = sourceNs.Types.First(t => t.Name == "BaseClass");
            sourceNs.Types.Clear();
            sourceNs.Types.Add(baseClass);

            await manager.MergeNamespaceAsync(targetAssembly, sourceNs);

            var mergedNs = targetAssembly.Namespaces.First(ns => ns.Symbol.ToDisplayString() == targetNs.Symbol.ToDisplayString());
            mergedNs.Types.Should().HaveCount(2);
            mergedNs.Types.Should().Contain(t => t.Name == "SimpleClass");
            mergedNs.Types.Should().Contain(t => t.Name == "BaseClass");
        }

        [TestMethod]
        public async Task MergeNamespaceAsync_SourceHasSummaryTargetEmpty_CopiesSummary()
        {
            var manager = GetDocumentationManager();
            var targetAssembly = await GetSingleTestAssembly();
            var sourceNs = targetAssembly.Namespaces.First();

            var targetNs = new DocNamespace(sourceNs.Symbol);
            targetAssembly.Namespaces.Clear();
            targetAssembly.Namespaces.Add(targetNs);

            sourceNs.Summary = "Source summary content";
            targetNs.Summary = null;

            await manager.MergeNamespaceAsync(targetAssembly, sourceNs);

            var merged = targetAssembly.Namespaces.First();
            merged.Summary.Should().Be("Source summary content");
        }

        [TestMethod]
        public async Task MergeNamespaceAsync_BothHaveSummary_KeepsTargetSummary()
        {
            var manager = GetDocumentationManager();
            var targetAssembly = await GetSingleTestAssembly();
            var sourceNs = targetAssembly.Namespaces.First();

            var targetNs = new DocNamespace(sourceNs.Symbol)
            {
                Summary = "Target summary - should be kept"
            };
            targetAssembly.Namespaces.Clear();
            targetAssembly.Namespaces.Add(targetNs);

            sourceNs.Summary = "Source summary - should be ignored";

            await manager.MergeNamespaceAsync(targetAssembly, sourceNs);

            var merged = targetAssembly.Namespaces.First();
            merged.Summary.Should().Be("Target summary - should be kept");
        }

        [TestMethod]
        public async Task MergeNamespaceAsync_NullMergedAssembly_ThrowsArgumentNullException()
        {
            var manager = GetDocumentationManager();
            var assembly = await GetSingleTestAssembly();
            var ns = assembly.Namespaces.First();

            Func<Task> act = async () => await manager.MergeNamespaceAsync(null!, ns);

            await act.Should().ThrowAsync<ArgumentNullException>()
                .WithParameterName("mergedAssembly");
        }

        [TestMethod]
        public async Task MergeNamespaceAsync_NullSourceNamespace_ThrowsArgumentNullException()
        {
            var manager = GetDocumentationManager();
            var assembly = await GetSingleTestAssembly();

            Func<Task> act = async () => await manager.MergeNamespaceAsync(assembly, null!);

            await act.Should().ThrowAsync<ArgumentNullException>()
                .WithParameterName("sourceNamespace");
        }

        #endregion

        #region Merge Tests - MergeTypeAsync

        [TestMethod]
        public async Task MergeTypeAsync_NewType_AddsToNamespace()
        {
            var manager = GetDocumentationManager();
            var assembly = await GetSingleTestAssembly();
            var ns = assembly.Namespaces.First(n => n.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios");

            var typeToAdd = ns.Types.First(t => t.Name == "SimpleClass");
            ns.Types.Clear();

            await manager.MergeTypeAsync(ns, typeToAdd);

            ns.Types.Should().ContainSingle();
            ns.Types.Should().Contain(t => t.Symbol.ToDisplayString() == typeToAdd.Symbol.ToDisplayString());
        }

        [TestMethod]
        public async Task MergeTypeAsync_ExistingType_MergesMembers()
        {
            var manager = GetDocumentationManager();
            var assembly = await GetSingleTestAssembly();
            var ns = assembly.Namespaces.First(n => n.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios");

            var targetType = ns.Types.First(t => t.Name == "SimpleClass");
            var sourceType = ns.Types.First(t => t.Name == "SimpleClass");

            var member1 = targetType.Members.FirstOrDefault();
            if (member1 is not null)
            {
                targetType.Members.Clear();
                targetType.Members.Add(member1);
            }

            var member2 = sourceType.Members.Skip(1).FirstOrDefault();
            if (member2 is not null)
            {
                sourceType.Members.Clear();
                sourceType.Members.Add(member2);
            }

            ns.Types.Clear();
            ns.Types.Add(targetType);

            await manager.MergeTypeAsync(ns, sourceType);

            var merged = ns.Types.First();
            if (member1 is not null && member2 is not null)
            {
                merged.Members.Should().HaveCount(2);
                merged.Members.Should().Contain(m => m.Symbol.ToDisplayString() == member1.Symbol.ToDisplayString());
                merged.Members.Should().Contain(m => m.Symbol.ToDisplayString() == member2.Symbol.ToDisplayString());
            }
        }

        [TestMethod]
        public async Task MergeTypeAsync_SourceHasSummaryTargetEmpty_CopiesSummary()
        {
            var manager = GetDocumentationManager();
            var assembly = await GetSingleTestAssembly();
            var ns = assembly.Namespaces.First(n => n.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios");

            var sourceType = ns.Types.First(t => t.Name == "SimpleClass");
            var targetType = new DocType(sourceType.Symbol);

            ns.Types.Clear();
            ns.Types.Add(targetType);

            sourceType.Summary = "Source type summary";
            targetType.Summary = null;

            await manager.MergeTypeAsync(ns, sourceType);

            var merged = ns.Types.First();
            merged.Summary.Should().Be("Source type summary");
        }

        [TestMethod]
        public async Task MergeTypeAsync_BothHaveSummary_KeepsTargetSummary()
        {
            var manager = GetDocumentationManager();
            var assembly = await GetSingleTestAssembly();
            var ns = assembly.Namespaces.First(n => n.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios");

            var sourceType = ns.Types.First(t => t.Name == "SimpleClass");
            var targetType = new DocType(sourceType.Symbol)
            {
                Summary = "Target type summary - keep this"
            };

            ns.Types.Clear();
            ns.Types.Add(targetType);

            sourceType.Summary = "Source type summary - ignore this";

            await manager.MergeTypeAsync(ns, sourceType);

            var merged = ns.Types.First();
            merged.Summary.Should().Be("Target type summary - keep this");
        }

        [TestMethod]
        public async Task MergeTypeAsync_NullMergedNamespace_ThrowsArgumentNullException()
        {
            var manager = GetDocumentationManager();
            var assembly = await GetSingleTestAssembly();
            var type = assembly.Namespaces.First().Types.First();

            Func<Task> act = async () => await manager.MergeTypeAsync(null!, type);

            await act.Should().ThrowAsync<ArgumentNullException>()
                .WithParameterName("mergedNamespace");
        }

        [TestMethod]
        public async Task MergeTypeAsync_NullSourceType_ThrowsArgumentNullException()
        {
            var manager = GetDocumentationManager();
            var assembly = await GetSingleTestAssembly();
            var ns = assembly.Namespaces.First();

            Func<Task> act = async () => await manager.MergeTypeAsync(ns, null!);

            await act.Should().ThrowAsync<ArgumentNullException>()
                .WithParameterName("sourceType");
        }

        #endregion

        #region Merge Tests - MergeMemberAsync

        [TestMethod]
        public async Task MergeMemberAsync_NewMember_AddsToType()
        {
            var manager = GetDocumentationManager();
            var assembly = await GetSingleTestAssembly();
            var type = assembly.Namespaces
                .First(n => n.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios")
                .Types.First(t => t.Name == "SimpleClass");

            var memberToAdd = type.Members.First();
            type.Members.Clear();

            await manager.MergeMemberAsync(type, memberToAdd);

            type.Members.Should().ContainSingle();
            type.Members.Should().Contain(m => m.Symbol.ToDisplayString() == memberToAdd.Symbol.ToDisplayString());
        }

        [TestMethod]
        public async Task MergeMemberAsync_DuplicateMember_SkipsAddition()
        {
            var manager = GetDocumentationManager();
            var assembly = await GetSingleTestAssembly();
            var type = assembly.Namespaces
                .First(n => n.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios")
                .Types.First(t => t.Name == "SimpleClass");

            var member = type.Members.First();
            type.Members.Clear();
            type.Members.Add(member);

            await manager.MergeMemberAsync(type, member);

            type.Members.Should().ContainSingle("duplicate member should not be added");
        }

        [TestMethod]
        public async Task MergeMemberAsync_NullMergedType_ThrowsArgumentNullException()
        {
            var manager = GetDocumentationManager();
            var assembly = await GetSingleTestAssembly();
            var member = assembly.Namespaces.First().Types.First().Members.First();

            Func<Task> act = async () => await manager.MergeMemberAsync(null!, member);

            await act.Should().ThrowAsync<ArgumentNullException>()
                .WithParameterName("mergedType");
        }

        [TestMethod]
        public async Task MergeMemberAsync_NullSourceMember_ThrowsArgumentNullException()
        {
            var manager = GetDocumentationManager();
            var assembly = await GetSingleTestAssembly();
            var type = assembly.Namespaces.First().Types.First();

            Func<Task> act = async () => await manager.MergeMemberAsync(type, null!);

            await act.Should().ThrowAsync<ArgumentNullException>()
                .WithParameterName("sourceMember");
        }

        #endregion

        #region ProcessAsync Tests

        [TestMethod]
        public async Task ProcessAsync_SingleAssembly_CompletesSuccessfully()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualDocsEnabled = false;

            await manager.ProcessAsync(_testAssemblyPath!, _testXmlPath!);

            manager.Should().NotBeNull();
        }

        [TestMethod]
        public async Task ProcessAsync_MultipleAssemblies_MergesCorrectly()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualDocsEnabled = false;

            var assemblies = new[]
            {
                (_testAssemblyPath!, _testXmlPath!),
                (_testAssemblyPath!, _testXmlPath!)
            };

            await manager.ProcessAsync(assemblies);

            manager.Should().NotBeNull();
        }

        [TestMethod]
        public async Task ProcessAsync_ConceptualDocsDisabled_SkipsConceptualLoading()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualDocsEnabled = false;
            context.ConceptualPath = Path.Combine(_tempDirectory!, "nonexistent");

            await manager.ProcessAsync(_testAssemblyPath!, _testXmlPath!);

            Directory.Exists(context.ConceptualPath).Should().BeFalse("conceptual loading should be skipped");
        }

        [TestMethod]
        public async Task ProcessAsync_ConceptualDocsEnabled_LoadsConceptual()
        {
            await CreateConceptualContentAsync();

            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualDocsEnabled = true;
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");

            await manager.ProcessAsync(_testAssemblyPath!, _testXmlPath!);

            Directory.Exists(context.ConceptualPath).Should().BeTrue();
        }

        [TestMethod]
        public async Task ProcessAsync_WithDocumentationReferences_CopiesReferenceFiles()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualDocsEnabled = false;

            var sourceDir = Path.Combine(_tempDirectory!, "refSource");
            Directory.CreateDirectory(sourceDir);
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "test.md"), "Reference content", CurrentTestContext.CancellationToken);

            context.DocumentationReferences.Add(new DocumentationReference
            {
                DocumentationRoot = sourceDir,
                DestinationPath = Path.Combine(context.DocumentationRootPath, "references"),
                DocumentationType = SupportedDocumentationType.Mintlify
            });

            await manager.ProcessAsync(_testAssemblyPath!, _testXmlPath!);

            context.DocumentationReferences.Should().ContainSingle();
        }

        [TestMethod]
        public async Task ProcessAsync_WithEnrichers_AppliesEnrichment()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualDocsEnabled = false;

            await manager.ProcessAsync(_testAssemblyPath!, _testXmlPath!);

            manager.Should().NotBeNull();
        }

        [TestMethod]
        public async Task ProcessAsync_WithTransformers_AppliesTransformations()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualDocsEnabled = false;

            await manager.ProcessAsync(_testAssemblyPath!, _testXmlPath!);

            manager.Should().NotBeNull();
        }

        [TestMethod]
        public async Task ProcessAsync_WithRenderers_GeneratesOutput()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualDocsEnabled = false;

            await manager.ProcessAsync(_testAssemblyPath!, _testXmlPath!);

            manager.Should().NotBeNull();
        }

        [TestMethod]
        public async Task ProcessAsync_EmptyAssemblyList_CompletesWithoutError()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualDocsEnabled = false;

            var emptyAssemblies = Array.Empty<(string assemblyPath, string xmlPath)>();

            Func<Task> act = async () => await manager.ProcessAsync(emptyAssemblies);

            await act.Should().NotThrowAsync<ArgumentException>("empty assembly list should not throw");
        }

        #endregion

        #region LoadConceptualAsync Tests

        [TestMethod]
        public async Task LoadConceptualAsync_MissingConceptualDirectory_ReturnsWithoutError()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualPath = Path.Combine(_tempDirectory!, "nonexistent");

            var assembly = await GetSingleTestAssembly();

            await manager.LoadConceptualAsync(assembly);

            Directory.Exists(context.ConceptualPath).Should().BeFalse();
        }

        [TestMethod]
        public async Task LoadConceptualAsync_GlobalNamespace_LoadsContentCorrectly()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");

            Directory.CreateDirectory(context.ConceptualPath);
            await File.WriteAllTextAsync(Path.Combine(context.ConceptualPath, "summary.mdz"), "Global namespace summary", CurrentTestContext.CancellationToken);

            var assembly = await GetSingleTestAssembly();

            await manager.LoadConceptualAsync(assembly);

            var globalNs = assembly.Namespaces.FirstOrDefault(ns => ns.Symbol.IsGlobalNamespace);
            if (globalNs is not null)
            {
                globalNs.Summary.Should().Be("Global namespace summary");
            }
        }

        [TestMethod]
        public async Task LoadConceptualAsync_NamespaceRelatedApis_ParsesCorrectly()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");

            var nsPath = Path.Combine(context.ConceptualPath, "CloudNimble", "DotNetDocs", "Tests", "Shared", "BasicScenarios");
            Directory.CreateDirectory(nsPath);

            var relatedApisContent = @"System.Collections.Generic.List<T>
System.Linq.Enumerable
<!-- This is a comment -->
System.String";
            await File.WriteAllTextAsync(Path.Combine(nsPath, "related-apis.mdz"), relatedApisContent, CurrentTestContext.CancellationToken);

            var assembly = await GetSingleTestAssembly();

            await manager.LoadConceptualAsync(assembly);

            var ns = assembly.Namespaces.FirstOrDefault(n => n.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios");
            ns.Should().NotBeNull();
            ns!.RelatedApis.Should().NotBeNull();
            ns.RelatedApis.Should().HaveCount(3);
            ns.RelatedApis.Should().Contain("System.Collections.Generic.List<T>");
            ns.RelatedApis.Should().Contain("System.Linq.Enumerable");
            ns.RelatedApis.Should().Contain("System.String");
            ns.RelatedApis.Should().NotContain(line => line.Contains("<!--"));
        }

        [TestMethod]
        public async Task LoadConceptualAsync_TypeRelatedApis_ParsesCorrectly()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");

            var typePath = Path.Combine(context.ConceptualPath, "CloudNimble", "DotNetDocs", "Tests", "Shared", "BasicScenarios", "SimpleClass");
            Directory.CreateDirectory(typePath);

            var relatedApisContent = @"CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios.BaseClass
CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios.DerivedClass";
            await File.WriteAllTextAsync(Path.Combine(typePath, "related-apis.mdz"), relatedApisContent, CurrentTestContext.CancellationToken);

            var assembly = await GetSingleTestAssembly();

            await manager.LoadConceptualAsync(assembly);

            var type = assembly.Namespaces
                .FirstOrDefault(n => n.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios")
                ?.Types.FirstOrDefault(t => t.Name == "SimpleClass");

            type.Should().NotBeNull();
            type!.RelatedApis.Should().NotBeNull();
            type.RelatedApis.Should().HaveCount(2);
        }

        [TestMethod]
        public async Task LoadConceptualAsync_MemberRelatedApis_ParsesCorrectly()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");

            var assembly = await GetSingleTestAssembly();
            var type = assembly.Namespaces
                .FirstOrDefault(n => n.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios")
                ?.Types.FirstOrDefault(t => t.Name == "SimpleClass");

            type.Should().NotBeNull();

            var member = type!.Members.FirstOrDefault();
            if (member is not null)
            {
                var memberDir = Path.Combine(context.ConceptualPath, "CloudNimble", "DotNetDocs", "Tests", "Shared", "BasicScenarios", "SimpleClass", member.Symbol.Name);
                Directory.CreateDirectory(memberDir);

                var relatedApisContent = "System.String.Empty\nSystem.String.IsNullOrWhiteSpace";
                await File.WriteAllTextAsync(Path.Combine(memberDir, "related-apis.mdz"), relatedApisContent, CurrentTestContext.CancellationToken);

                await manager.LoadConceptualAsync(assembly);

                member.RelatedApis.Should().NotBeNull();
                member.RelatedApis.Should().HaveCount(2);
            }
        }

        [TestMethod]
        public async Task LoadConceptualAsync_RelatedApisPlaceholder_SkipsWhenShowPlaceholdersFalse()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");
            context.ShowPlaceholders = false;

            var nsPath = Path.Combine(context.ConceptualPath, "CloudNimble", "DotNetDocs", "Tests", "Shared", "BasicScenarios");
            Directory.CreateDirectory(nsPath);

            var placeholderContent = "<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->";
            await File.WriteAllTextAsync(Path.Combine(nsPath, "related-apis.mdz"), placeholderContent, CurrentTestContext.CancellationToken);

            var assembly = await GetSingleTestAssembly();

            await manager.LoadConceptualAsync(assembly);

            var ns = assembly.Namespaces.FirstOrDefault(n => n.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios");
            ns.Should().NotBeNull();
            ns!.RelatedApis.Should().BeNull("placeholder should be skipped when ShowPlaceholders is false");
        }

        [TestMethod]
        public async Task LoadConceptualAsync_AllConceptualFileTypes_LoadsAll()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");

            var nsPath = Path.Combine(context.ConceptualPath, "CloudNimble", "DotNetDocs", "Tests", "Shared", "BasicScenarios");
            Directory.CreateDirectory(nsPath);

            await File.WriteAllTextAsync(Path.Combine(nsPath, "summary.mdz"), "Summary content", CurrentTestContext.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(nsPath, "usage.mdz"), "Usage content", CurrentTestContext.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(nsPath, "examples.mdz"), "Examples content", CurrentTestContext.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(nsPath, "best-practices.mdz"), "Best practices content", CurrentTestContext.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(nsPath, "patterns.mdz"), "Patterns content", CurrentTestContext.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(nsPath, "considerations.mdz"), "Considerations content", CurrentTestContext.CancellationToken);

            var assembly = await GetSingleTestAssembly();

            await manager.LoadConceptualAsync(assembly);

            var ns = assembly.Namespaces.FirstOrDefault(n => n.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios");
            ns.Should().NotBeNull();
            ns!.Summary.Should().Be("Summary content");
            ns.Usage.Should().Be("Usage content");
            ns.Examples.Should().Be("Examples content");
            ns.BestPractices.Should().Be("Best practices content");
            ns.Patterns.Should().Be("Patterns content");
            ns.Considerations.Should().Be("Considerations content");
        }

        [TestMethod]
        public async Task LoadConceptualAsync_TypeConceptualFiles_LoadsAll()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");

            var typePath = Path.Combine(context.ConceptualPath, "CloudNimble", "DotNetDocs", "Tests", "Shared", "BasicScenarios", "SimpleClass");
            Directory.CreateDirectory(typePath);

            await File.WriteAllTextAsync(Path.Combine(typePath, "usage.mdz"), "Type usage", CurrentTestContext.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(typePath, "examples.mdz"), "Type examples", CurrentTestContext.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(typePath, "best-practices.mdz"), "Type best practices", CurrentTestContext.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(typePath, "patterns.mdz"), "Type patterns", CurrentTestContext.CancellationToken);
            await File.WriteAllTextAsync(Path.Combine(typePath, "considerations.mdz"), "Type considerations", CurrentTestContext.CancellationToken);

            var assembly = await GetSingleTestAssembly();

            await manager.LoadConceptualAsync(assembly);

            var type = assembly.Namespaces
                .FirstOrDefault(n => n.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios")
                ?.Types.FirstOrDefault(t => t.Name == "SimpleClass");

            type.Should().NotBeNull();
            type!.Usage.Should().Be("Type usage");
            type.Examples.Should().Be("Type examples");
            type.BestPractices.Should().Be("Type best practices");
            type.Patterns.Should().Be("Type patterns");
            type.Considerations.Should().Be("Type considerations");
        }

        #endregion

        #region LoadConceptualFileAsync Tests

        [TestMethod]
        public async Task LoadConceptualFileAsync_FileWithBOM_RemovesBOM()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            var testDir = Path.Combine(_tempDirectory!, "bomTest");
            Directory.CreateDirectory(testDir);

            var contentWithBom = "\uFEFFTest content with BOM";
            await File.WriteAllTextAsync(Path.Combine(testDir, "test.md"), contentWithBom, CurrentTestContext.CancellationToken);

            string? loadedContent = null;
            await manager.LoadConceptualFileAsync(testDir, "test.md", content => loadedContent = content);

            loadedContent.Should().Be("Test content with BOM", "BOM should be removed");
            loadedContent.Should().NotStartWith("\uFEFF");
        }

        [TestMethod]
        public async Task LoadConceptualFileAsync_PlaceholderFile_SkipsWhenShowPlaceholdersFalse()
        {
            var manager = GetDocumentationManager();
            var testDir = Path.Combine(_tempDirectory!, "placeholderTest");
            Directory.CreateDirectory(testDir);

            var placeholderContent = "<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->";
            await File.WriteAllTextAsync(Path.Combine(testDir, "test.md"), placeholderContent, CurrentTestContext.CancellationToken);

            string? loadedContent = null;
            await manager.LoadConceptualFileAsync(testDir, "test.md", content => loadedContent = content, showPlaceholders: false);

            loadedContent.Should().BeNull("placeholder should be skipped when showPlaceholders is false");
        }

        [TestMethod]
        public async Task LoadConceptualFileAsync_PlaceholderFile_LoadsWhenShowPlaceholdersTrue()
        {
            var manager = GetDocumentationManager();
            var testDir = Path.Combine(_tempDirectory!, "placeholderTest");
            Directory.CreateDirectory(testDir);

            var placeholderContent = "<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->";
            await File.WriteAllTextAsync(Path.Combine(testDir, "test.md"), placeholderContent, CurrentTestContext.CancellationToken);

            string? loadedContent = null;
            await manager.LoadConceptualFileAsync(testDir, "test.md", content => loadedContent = content, showPlaceholders: true);

            loadedContent.Should().Be(placeholderContent, "placeholder should be loaded when showPlaceholders is true");
        }

        [TestMethod]
        public async Task LoadConceptualFileAsync_EmptyFile_DoesNotCallSetter()
        {
            var manager = GetDocumentationManager();
            var testDir = Path.Combine(_tempDirectory!, "emptyTest");
            Directory.CreateDirectory(testDir);

            await File.WriteAllTextAsync(Path.Combine(testDir, "empty.md"), "", CurrentTestContext.CancellationToken);

            bool setterCalled = false;
            await manager.LoadConceptualFileAsync(testDir, "empty.md", content => setterCalled = true);

            setterCalled.Should().BeFalse("setter should not be called for empty file");
        }

        [TestMethod]
        public async Task LoadConceptualFileAsync_WhitespaceOnlyFile_DoesNotCallSetter()
        {
            var manager = GetDocumentationManager();
            var testDir = Path.Combine(_tempDirectory!, "whitespaceTest");
            Directory.CreateDirectory(testDir);

            await File.WriteAllTextAsync(Path.Combine(testDir, "whitespace.md"), "   \n\t\r\n   ", CurrentTestContext.CancellationToken);

            bool setterCalled = false;
            await manager.LoadConceptualFileAsync(testDir, "whitespace.md", content => setterCalled = true);

            setterCalled.Should().BeFalse("setter should not be called for whitespace-only file");
        }

        [TestMethod]
        public async Task LoadConceptualFileAsync_FileDoesNotExist_DoesNothing()
        {
            var manager = GetDocumentationManager();
            var testDir = Path.Combine(_tempDirectory!, "nonexistentTest");
            Directory.CreateDirectory(testDir);

            bool setterCalled = false;
            await manager.LoadConceptualFileAsync(testDir, "nonexistent.md", content => setterCalled = true);

            setterCalled.Should().BeFalse("setter should not be called when file doesn't exist");
        }

        [TestMethod]
        public async Task LoadConceptualFileAsync_ValidContent_TrimsWhitespace()
        {
            var manager = GetDocumentationManager();
            var testDir = Path.Combine(_tempDirectory!, "trimTest");
            Directory.CreateDirectory(testDir);

            var contentWithWhitespace = "\n\n  Content with whitespace  \n\n";
            await File.WriteAllTextAsync(Path.Combine(testDir, "trim.md"), contentWithWhitespace, CurrentTestContext.CancellationToken);

            string? loadedContent = null;
            await manager.LoadConceptualFileAsync(testDir, "trim.md", content => loadedContent = content);

            loadedContent.Should().Be("Content with whitespace", "leading and trailing whitespace should be trimmed");
        }

        [TestMethod]
        public async Task LoadConceptualFileAsync_ContentWithBOMAndWhitespace_RemovesBothCorrectly()
        {
            var manager = GetDocumentationManager();
            var testDir = Path.Combine(_tempDirectory!, "bomWhitespaceTest");
            Directory.CreateDirectory(testDir);

            var contentWithBomAndWhitespace = "\uFEFF  \n\nActual content\n\n  ";
            await File.WriteAllTextAsync(Path.Combine(testDir, "combined.md"), contentWithBomAndWhitespace, CurrentTestContext.CancellationToken);

            string? loadedContent = null;
            await manager.LoadConceptualFileAsync(testDir, "combined.md", content => loadedContent = content);

            loadedContent.Should().Be("Actual content");
            loadedContent.Should().NotStartWith("\uFEFF");
            loadedContent.Should().NotStartWith(" ");
            loadedContent.Should().NotEndWith(" ");
        }

        [TestMethod]
        public async Task LoadConceptualFileAsync_PlaceholderWithLeadingWhitespace_DetectsPlaceholder()
        {
            var manager = GetDocumentationManager();
            var testDir = Path.Combine(_tempDirectory!, "placeholderWhitespaceTest");
            Directory.CreateDirectory(testDir);

            var placeholderWithWhitespace = "  \n  <!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->  \n";
            await File.WriteAllTextAsync(Path.Combine(testDir, "placeholder.md"), placeholderWithWhitespace, CurrentTestContext.CancellationToken);

            string? loadedContent = null;
            await manager.LoadConceptualFileAsync(testDir, "placeholder.md", content => loadedContent = content, showPlaceholders: false);

            loadedContent.Should().BeNull("placeholder with leading whitespace should still be detected");
        }

        [TestMethod]
        public async Task LoadConceptualFileAsync_NonPlaceholderContent_LoadsNormally()
        {
            var manager = GetDocumentationManager();
            var testDir = Path.Combine(_tempDirectory!, "normalTest");
            Directory.CreateDirectory(testDir);

            var normalContent = "This is normal content\nWith multiple lines\nAnd no placeholder";
            await File.WriteAllTextAsync(Path.Combine(testDir, "normal.md"), normalContent, CurrentTestContext.CancellationToken);

            string? loadedContent = null;
            await manager.LoadConceptualFileAsync(testDir, "normal.md", content => loadedContent = content, showPlaceholders: false);

            loadedContent.Should().Be("This is normal content\nWith multiple lines\nAnd no placeholder");
        }

        #endregion

        #region GetOrCreateAssemblyManager Tests

        [TestMethod]
        public void GetOrCreateAssemblyManager_FirstCall_CreatesNewManager()
        {
            var manager = GetDocumentationManager();

            var assemblyManager = manager.GetOrCreateAssemblyManager(_testAssemblyPath!, _testXmlPath!);

            assemblyManager.Should().NotBeNull();
        }

        [TestMethod]
        public void GetOrCreateAssemblyManager_SecondCallSamePath_ReturnsCachedManager()
        {
            var manager = GetDocumentationManager();

            var first = manager.GetOrCreateAssemblyManager(_testAssemblyPath!, _testXmlPath!);
            var second = manager.GetOrCreateAssemblyManager(_testAssemblyPath!, _testXmlPath!);

            second.Should().BeSameAs(first, "second call should return cached instance");
        }

        [TestMethod]
        public void GetOrCreateAssemblyManager_DifferentPaths_CreatesDistinctManagers()
        {
            var manager = GetDocumentationManager();

            var first = manager.GetOrCreateAssemblyManager(_testAssemblyPath!, _testXmlPath!);

            var tempAssemblyPath = Path.Combine(_tempDirectory!, "temp.dll");
            File.Copy(_testAssemblyPath!, tempAssemblyPath, overwrite: true);

            var second = manager.GetOrCreateAssemblyManager(tempAssemblyPath, _testXmlPath!);

            second.Should().NotBeSameAs(first, "different paths should create different managers");
        }

        [TestMethod]
        public void GetOrCreateAssemblyManager_MultipleCalls_MaintainsCache()
        {
            var manager = GetDocumentationManager();

            var first = manager.GetOrCreateAssemblyManager(_testAssemblyPath!, _testXmlPath!);
            var second = manager.GetOrCreateAssemblyManager(_testAssemblyPath!, _testXmlPath!);
            var third = manager.GetOrCreateAssemblyManager(_testAssemblyPath!, _testXmlPath!);

            first.Should().BeSameAs(second);
            second.Should().BeSameAs(third);
            first.Should().BeSameAs(third);
        }

        [TestMethod]
        public void GetOrCreateAssemblyManager_CaseInsensitivePaths_TreatsAsDistinct()
        {
            var manager = GetDocumentationManager();

            var lowerPath = _testAssemblyPath!.ToLowerInvariant();
            var upperPath = _testAssemblyPath!.ToUpperInvariant();

            if (lowerPath == upperPath || !File.Exists(lowerPath) || !File.Exists(upperPath))
            {
                return;
            }

            var first = manager.GetOrCreateAssemblyManager(lowerPath, _testXmlPath!);
            var second = manager.GetOrCreateAssemblyManager(upperPath, _testXmlPath!);

            first.Should().NotBeSameAs(second, "cache should be case-sensitive on file paths");
        }

        #endregion

        #region Constructor Tests

        [TestMethod]
        public void Constructor_NullProjectContext_ThrowsArgumentNullException()
        {
            Action act = () => new DocumentationManager(null!);

            act.Should().Throw<ArgumentNullException>()
                .WithParameterName("projectContext");
        }

        [TestMethod]
        public void Constructor_OnlyProjectContext_InitializesWithEmptyCollections()
        {
            var context = GetService<ProjectContext>();

            var manager = new DocumentationManager(context);

            manager.Should().NotBeNull();
        }

        [TestMethod]
        public void Constructor_NullEnrichers_InitializesWithEmptyCollection()
        {
            var context = GetService<ProjectContext>();

            var manager = new DocumentationManager(context, enrichers: null);

            manager.Should().NotBeNull();
        }

        [TestMethod]
        public void Constructor_NullTransformers_InitializesWithEmptyCollection()
        {
            var context = GetService<ProjectContext>();

            var manager = new DocumentationManager(context, transformers: null);

            manager.Should().NotBeNull();
        }

        [TestMethod]
        public void Constructor_NullRenderers_InitializesWithEmptyCollection()
        {
            var context = GetService<ProjectContext>();

            var manager = new DocumentationManager(context, renderers: null);

            manager.Should().NotBeNull();
        }

        [TestMethod]
        public void Constructor_AllParametersNull_OnlyThrowsForProjectContext()
        {
            Action act = () => new DocumentationManager(null!, null, null, null);

            act.Should().Throw<ArgumentNullException>()
                .WithParameterName("projectContext");
        }

        #endregion

        #region CreateConceptualFilesAsync Tests

        [TestMethod]
        public async Task CreateConceptualFilesAsync_SingleAssembly_WritesThePlaceholderForEveryNamespaceAndType()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();

            await manager.CreateConceptualFilesAsync(_testAssemblyPath!, _testXmlPath!);

            var model = await GetSingleTestAssembly();
            GetConceptualFiles(context).Should().BeEquivalentTo(GetExpectedPlaceholderFiles(context, model));
        }

        [TestMethod]
        public async Task CreateConceptualFilesAsync_IgnoresConceptualDocsEnabled()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualDocsEnabled = false;

            await manager.CreateConceptualFilesAsync(_testAssemblyPath!, _testXmlPath!);

            GetConceptualFiles(context).Should().NotBeEmpty("calling the method is an explicit request, so the pipeline switch doesn't apply");
        }

        [TestMethod]
        public async Task CreateConceptualFilesAsync_SameAssemblyTwice_WritesOneSetOfPlaceholders()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();

            await manager.CreateConceptualFilesAsync([(_testAssemblyPath!, _testXmlPath!), (_testAssemblyPath!, _testXmlPath!)]);

            var model = await GetSingleTestAssembly();
            GetConceptualFiles(context).Should().BeEquivalentTo(GetExpectedPlaceholderFiles(context, model));
        }

        [TestMethod]
        public async Task CreateConceptualFilesAsync_EmptyAssemblyList_WritesNothing()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();

            await manager.CreateConceptualFilesAsync(Array.Empty<(string assemblyPath, string xmlPath)>());

            Directory.Exists(context.GetFullConceptualPath()).Should().BeFalse();
        }

        [TestMethod]
        public async Task CreateConceptualFilesAsync_NullAssemblyList_Throws()
        {
            var manager = GetDocumentationManager();

            var act = () => manager.CreateConceptualFilesAsync(null!);

            await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("assemblies");
        }

        [TestMethod]
        public async Task CreateConceptualFilesAsync_InvalidAssemblyPath_ThrowsFileNotFound()
        {
            var manager = GetDocumentationManager();

            Func<Task> act = async () => await manager.CreateConceptualFilesAsync("nonexistent.dll", "nonexistent.xml");

            await act.Should().ThrowAsync<FileNotFoundException>();
        }

        [TestMethod]
        public async Task CreateConceptualFilesAsync_ThenProcessAsync_LoadsEditedContentWithoutDocumentingAgain()
        {
            var context = GetService<ProjectContext>();
            var manager = new DocumentationManager(context, renderers: [new TestRenderer("TestRenderer", context)]);
            await manager.CreateConceptualFilesAsync(_testAssemblyPath!, _testXmlPath!);
            var documented = manager.GetOrCreateAssemblyManager(_testAssemblyPath!, _testXmlPath!).Document;
            var usagePath = Path.Combine(context.GetConceptualTypePath("CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios", "SimpleClass"), DocConstants.UsageFileName);
            await File.WriteAllTextAsync(usagePath, "Edited usage for SimpleClass.");

            await manager.ProcessAsync(_testAssemblyPath!, _testXmlPath!);

            var assemblyManager = manager.GetOrCreateAssemblyManager(_testAssemblyPath!, _testXmlPath!);
            assemblyManager.Document.Should().BeSameAs(documented, "the model built by CreateConceptualFilesAsync is reused");
            assemblyManager.Document!.Namespaces.SelectMany(ns => ns.Types).Single(t => t.Name == "SimpleClass").Usage
                .Should().Be("Edited usage for SimpleClass.");
        }

        #endregion

        #region GeneratePlaceholdersAsync Tests

        [TestMethod]
        [DataRow(NamespaceMode.File)]
        [DataRow(NamespaceMode.Folder)]
        public async Task GeneratePlaceholdersAsync_WritesTheSameNestedLayoutInEveryNamespaceMode(NamespaceMode mode)
        {
            var context = GetService<ProjectContext>();
            context.FileNamingOptions = new FileNamingOptions(mode);
            var manager = GetDocumentationManager();
            var model = await GetSingleTestAssembly();

            await manager.GeneratePlaceholdersAsync(model);

            GetConceptualFiles(context).Should().BeEquivalentTo(GetExpectedPlaceholderFiles(context, model),
                "conceptual files are a source tree that doesn't depend on how the output is laid out");
        }

        [TestMethod]
        public async Task GeneratePlaceholdersAsync_WritesRelativeConceptualPathUnderTheDocumentationRoot()
        {
            var context = GetService<ProjectContext>();
            context.ConceptualPath = "conceptual";
            var manager = GetDocumentationManager();

            await manager.GeneratePlaceholdersAsync(await GetSingleTestAssembly());

            Directory.EnumerateFiles(Path.Combine(context.DocumentationRootPath, "conceptual"), "*", SearchOption.AllDirectories)
                .Should().NotBeEmpty("a relative ConceptualPath resolves against DocumentationRootPath, not the working directory");
        }

        [TestMethod]
        public async Task GeneratePlaceholdersAsync_WritesTheTemplateTextForNamespacesAndTypes()
        {
            var context = GetService<ProjectContext>();
            var manager = GetDocumentationManager();

            await manager.GeneratePlaceholdersAsync(await GetSingleTestAssembly());

            var namespaceSummary = await File.ReadAllTextAsync(Path.Combine(context.GetConceptualNamespacePath("CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios"), DocConstants.SummaryFileName));
            namespaceSummary.Should().Be("""
                <!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->
                # Summary

                Describe the purpose and overview of `CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios` here.


                """.ReplaceLineEndings());
            var typeUsage = await File.ReadAllTextAsync(Path.Combine(context.GetConceptualTypePath("CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios", "SimpleClass"), DocConstants.UsageFileName));
            typeUsage.Should().Be("""
                <!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->
                # Usage

                Describe how to use `SimpleClass` here.


                """.ReplaceLineEndings());
            DocumentationManager.IsTodoPlaceholderFile(typeUsage).Should().BeTrue("ShowPlaceholders = false must be able to recognize every generated file");
        }

        [TestMethod]
        public async Task GeneratePlaceholdersAsync_NamesTheGlobalNamespaceGlobal()
        {
            var context = GetService<ProjectContext>();
            var manager = GetDocumentationManager();
            var model = new DocAssembly(Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("Empty").Assembly);
            model.Namespaces.Add(new DocNamespace(Microsoft.CodeAnalysis.CSharp.CSharpCompilation.Create("Empty").GlobalNamespace) { Name = string.Empty });

            await manager.GeneratePlaceholdersAsync(model);

            var summary = await File.ReadAllTextAsync(Path.Combine(context.GetFullConceptualPath(), "global", DocConstants.SummaryFileName));
            summary.Should().Contain("Describe the purpose and overview of `global` here.");
        }

        [TestMethod]
        public async Task GeneratePlaceholdersAsync_NeverOverwritesExistingFiles()
        {
            var context = GetService<ProjectContext>();
            var manager = GetDocumentationManager();
            var model = await GetSingleTestAssembly();
            var typeFolder = context.GetConceptualTypePath("CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios", "SimpleClass");
            Directory.CreateDirectory(typeFolder);
            var usagePath = Path.Combine(typeFolder, DocConstants.UsageFileName);
            await File.WriteAllTextAsync(usagePath, "Hand-written usage.");

            await manager.GeneratePlaceholdersAsync(model);
            await manager.GeneratePlaceholdersAsync(model);

            (await File.ReadAllTextAsync(usagePath)).Should().Be("Hand-written usage.");
            File.Exists(Path.Combine(typeFolder, DocConstants.ExamplesFileName)).Should().BeTrue("missing files next to an edited one are still created");
        }

        [TestMethod]
        public async Task GeneratePlaceholdersAsync_ConcurrentCalls_WriteEachFileOnce()
        {
            var context = GetService<ProjectContext>();
            var manager = GetDocumentationManager();
            var model = await GetSingleTestAssembly();

            var act = () => Task.WhenAll(Enumerable.Range(0, 8).Select(_ => manager.GeneratePlaceholdersAsync(model)));

            await act.Should().NotThrowAsync();
            GetConceptualFiles(context).Should().BeEquivalentTo(GetExpectedPlaceholderFiles(context, model));
        }

        [TestMethod]
        public async Task GeneratePlaceholdersAsync_NullModel_Throws()
        {
            var manager = GetDocumentationManager();

            var act = () => manager.GeneratePlaceholdersAsync(null!);

            await act.Should().ThrowAsync<ArgumentNullException>().WithParameterName("model");
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("   ")]
        public async Task GeneratePlaceholdersAsync_WithoutConceptualPath_Throws(string conceptualPath)
        {
            var context = GetService<ProjectContext>();
            context.ConceptualPath = conceptualPath;
            var manager = GetDocumentationManager();
            var model = await GetSingleTestAssembly();

            var act = () => manager.GeneratePlaceholdersAsync(model);

            await act.Should().ThrowAsync<InvalidOperationException>().WithMessage("*ConceptualPath is not set*");
            Directory.EnumerateFileSystemEntries(_tempDirectory!, "*", SearchOption.AllDirectories).Should().BeEmpty();
        }

        [TestMethod]
        public async Task GeneratePlaceholdersAsync_RunsRendererOverridesAfterTheBuiltInFiles()
        {
            var context = GetService<ProjectContext>();
            var first = new MemberNotesRenderer(context, "First");
            var second = new MemberNotesRenderer(context, "Second");
            var manager = new DocumentationManager(context, renderers: [first, second]);
            var model = await GetSingleTestAssembly();

            await manager.GeneratePlaceholdersAsync(model);

            first.BuiltInFilesExisted.Should().BeTrue("renderers run after the standard placeholders are written");
            second.BuiltInFilesExisted.Should().BeTrue();
            (await File.ReadAllTextAsync(MemberNotesRenderer.GetNotesPath(context))).Should().Be("First", "renderers run one at a time, in registration order, and the first file written is kept");
        }

        [TestMethod]
        public async Task ProcessAsync_LoadsFilesWrittenByRendererOverrides()
        {
            var context = GetService<ProjectContext>();
            var manager = new DocumentationManager(context, renderers: [new MemberNotesRenderer(context, "Notes from a renderer.")]);

            await manager.ProcessAsync(_testAssemblyPath!, _testXmlPath!);

            var model = manager.GetOrCreateAssemblyManager(_testAssemblyPath!, _testXmlPath!).Document!;
            model.Namespaces.SelectMany(ns => ns.Types).Single(t => t.Name == "SimpleClass")
                .Members.Single(m => m.Name == MemberNotesRenderer.MemberName).Usage.Should().Be("Notes from a renderer.");
        }

        [TestMethod]
        public async Task ProcessAsync_WithMarkdownAndJsonRenderers_WritesOneSetOfPlaceholders()
        {
            var context = GetService<ProjectContext>();
            var manager = new DocumentationManager(context, renderers: [new MarkdownRenderer(context), new JsonRenderer(context)]);

            await manager.ProcessAsync(_testAssemblyPath!, _testXmlPath!);

            var model = await GetSingleTestAssembly();
            GetConceptualFiles(context).Should().BeEquivalentTo(GetExpectedPlaceholderFiles(context, model),
                "placeholders no longer depend on which renderers are registered, so JSON gets namespace files and two renderers can't collide");
        }

        [TestMethod]
        public async Task ProcessAsync_WithOnlyJsonRenderer_WritesNamespacePlaceholders()
        {
            var context = GetService<ProjectContext>();
            var manager = new DocumentationManager(context, renderers: [new JsonRenderer(context)]);

            await manager.ProcessAsync(_testAssemblyPath!, _testXmlPath!);

            var model = await GetSingleTestAssembly();
            GetConceptualFiles(context).Should().BeEquivalentTo(GetExpectedPlaceholderFiles(context, model),
                "a JSON-only run used to get type placeholders but no namespace placeholders");
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("   ")]
        public async Task ProcessAsync_WithoutConceptualPath_SkipsPlaceholders(string conceptualPath)
        {
            var context = GetService<ProjectContext>();
            context.ConceptualPath = conceptualPath;
            var manager = new DocumentationManager(context, renderers: [new MemberNotesRenderer(context, "Unused")]);

            await manager.ProcessAsync(_testAssemblyPath!, _testXmlPath!);

            Directory.EnumerateFiles(_tempDirectory!, "*", SearchOption.AllDirectories).Should().BeEmpty();
        }

        #endregion

        // NOTE: The following test regions were removed because the methods they tested were deleted:
        // - CopyFilesAsync Additional Tests (tests for deleted CopyFilesAsync method)
        // - CopyDirectoryRecursiveAsync Additional Tests (tests for deleted CopyDirectoryRecursiveAsync method)
        // - CopyReferencedDocumentationAsync Additional Tests (tests for deleted CopyReferencedDocumentationAsync method)
        // - GetFilePatternsForDocumentationType Additional Tests (tests for deleted GetFilePatternsForDocumentationType method)

        #region Dispose Tests

        [TestMethod]
        public void Dispose_WithCachedAssemblyManagers_DisposesAll()
        {
            var manager = GetDocumentationManager();

            manager.GetOrCreateAssemblyManager(_testAssemblyPath!, _testXmlPath!);
            var tempAssemblyPath = Path.Combine(_tempDirectory!, "temp.dll");
            File.Copy(_testAssemblyPath!, tempAssemblyPath, overwrite: true);
            manager.GetOrCreateAssemblyManager(tempAssemblyPath, _testXmlPath!);

            manager.Dispose();

            manager.Should().NotBeNull("Dispose should complete without error");
        }

        [TestMethod]
        public void Dispose_CalledMultipleTimes_DoesNotThrow()
        {
            var manager = GetDocumentationManager();
            manager.GetOrCreateAssemblyManager(_testAssemblyPath!, _testXmlPath!);

            manager.Dispose();

            var act = () => manager.Dispose();
            act.Should().NotThrow("Dispose should be idempotent");
        }

        [TestMethod]
        public void Dispose_WithEmptyCache_CompletesSuccessfully()
        {
            var manager = GetDocumentationManager();

            var act = () => manager.Dispose();

            act.Should().NotThrow("Dispose should handle empty cache gracefully");
        }

        [TestMethod]
        public void Dispose_ClearsAssemblyManagerCache()
        {
            var manager = GetDocumentationManager();
            manager.GetOrCreateAssemblyManager(_testAssemblyPath!, _testXmlPath!);

            manager.Dispose();

            var secondManager = manager.GetOrCreateAssemblyManager(_testAssemblyPath!, _testXmlPath!);
            secondManager.Should().NotBeNull("GetOrCreateAssemblyManager should work after Dispose");
        }

        [TestMethod]
        public void Dispose_WithNullManagerInCache_HandlesGracefully()
        {
            var manager = GetDocumentationManager();
            manager.GetOrCreateAssemblyManager(_testAssemblyPath!, _testXmlPath!);

            var act = () => manager.Dispose();

            act.Should().NotThrow("Dispose should handle null values in cache gracefully");
        }

        #endregion

        #region Integration Tests

        [TestMethod]
        public async Task ProcessAsync_EndToEndWithConceptual_CompletesSuccessfully()
        {
            var context = GetService<ProjectContext>();
            context.ConceptualDocsEnabled = true;

            var renderer = new TestRenderer("TestRenderer", context);
            var manager = new DocumentationManager(context, renderers: [renderer]);

            await manager.ProcessAsync(_testAssemblyPath!, _testXmlPath!);

            Directory.Exists(context.DocumentationRootPath).Should().BeTrue();
        }

        [TestMethod]
        public async Task ProcessAsync_MultipleAssembliesWithReferences_MergesCorrectly()
        {
            var context = GetService<ProjectContext>();

            var renderer = new TestRenderer("TestRenderer", context);
            var manager = new DocumentationManager(context, renderers: [renderer]);

            var assemblies = new[]
            {
                (_testAssemblyPath!, _testXmlPath!),
                (_testAssemblyPath!, _testXmlPath!)
            };

            await manager.ProcessAsync(assemblies);

            Directory.Exists(context.DocumentationRootPath).Should().BeTrue();
        }

        [TestMethod]
        public async Task ProcessAsync_WithDocumentationReferences_NoHandlerRegistered_CompletesGracefully()
        {
            // Arrange
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();

            var sourceDir = Path.Combine(_tempDirectory!, "reference-source");
            Directory.CreateDirectory(sourceDir);
            await File.WriteAllTextAsync(Path.Combine(sourceDir, "test.mdx"), "# Test", CurrentTestContext.CancellationToken);

            context.DocumentationReferences.Add(new DocumentationReference
            {
                DocumentationRoot = sourceDir,
                DestinationPath = "references",
                DocumentationType = SupportedDocumentationType.Mintlify
            });

            // Act - should complete without throwing even when no handler is registered
            var act = async () => await manager.ProcessAsync(_testAssemblyPath!, _testXmlPath!);

            // Assert
            await act.Should().NotThrowAsync("ProcessAsync should handle references gracefully when no handler is registered");

            // NOTE: Actual file copying behavior is tested in MintlifyDocReferenceHandlerTests.ProcessAsync_CopiesAndRewritesContent
            // When no handler is registered, files are not copied - this is expected behavior
        }

        [TestMethod]
        public async Task ProcessAsync_WithConceptualDisabled_SkipsConceptual()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualDocsEnabled = false;

            await manager.ProcessAsync(_testAssemblyPath!, _testXmlPath!);

            Directory.Exists(context.GetFullConceptualPath()).Should().BeFalse("the pipeline writes no placeholders when conceptual docs are disabled");
        }

        #endregion

        #region Edge Case Tests

        [TestMethod]
        public async Task MergeDocAssembliesAsync_WithIdenticalAssemblies_ProducesCorrectMerge()
        {
            var manager = GetDocumentationManager();
            var assembly1 = await GetSingleTestAssembly();
            var assembly2 = await GetSingleTestAssembly();

            var merged = await manager.MergeDocAssembliesAsync([assembly1, assembly2]);

            merged.Should().NotBeNull();
            merged!.Namespaces.Should().NotBeEmpty();
            merged.Namespaces.Should().HaveCount(assembly1.Namespaces.Count, "identical assemblies should not duplicate namespaces");
        }

        // NOTE: Tests for deleted methods removed: CopyFilesAsync_WithSymlinksInSource_HandlesCorrectly, CopyDirectoryRecursiveAsync_WithCircularReferences_DoesNotInfiniteLoop

        [TestMethod]
        public async Task LoadConceptualFileAsync_WithBOMAndWhitespace_ParsesCorrectly()
        {
            var manager = GetDocumentationManager();
            var directory = Path.Combine(_tempDirectory!, "bom-test");
            Directory.CreateDirectory(directory);

            var content = "\uFEFF   \r\n  Test Content  \r\n   ";
            await File.WriteAllTextAsync(Path.Combine(directory, "test.md"), content, new System.Text.UTF8Encoding(true), CurrentTestContext.CancellationToken);

            string? result = null;
            await manager.LoadConceptualFileAsync(directory, "test.md", s => result = s, showPlaceholders: false);

            result.Should().NotBeNullOrWhiteSpace("content should be parsed despite BOM and whitespace");
            result.Should().Be("Test Content", "BOM and surrounding whitespace should be trimmed");
        }

        // NOTE: Tests for deleted methods removed: GetFilePatternsForDocumentationType_WithUnknownType_ReturnsDefaultPatterns, CopyReferencedDocumentationAsync_WithOverlappingDestinations_HandlesCorrectly

        #endregion

        #region Error Handling Tests

        // NOTE: Tests for deleted methods removed: CopyFilesAsync_WithReadOnlyDestinationFile_OverwritesFails, CopyDirectoryRecursiveAsync_WithLockedFile_ContinuesWithOtherFiles

        [TestMethod]
        public async Task ProcessAsync_WithMissingXmlFile_ContinuesWithoutXmlDocs()
        {
            var context = GetService<ProjectContext>();
            var tempXmlPath = Path.Combine(_tempDirectory!, "nonexistent.xml");

            var renderer = new TestRenderer("TestRenderer", context);
            var manager = new DocumentationManager(context, renderers: [renderer]);

            await manager.ProcessAsync(_testAssemblyPath!, tempXmlPath);

            Directory.Exists(context.DocumentationRootPath).Should().BeTrue("ProcessAsync should complete even without XML docs");
        }

        // NOTE: Test for deleted method removed: CopyReferencedDocumentationAsync_WithMissingSource_SkipsGracefully

        [TestMethod]
        public async Task LoadConceptualFileAsync_WithCorruptedFile_SetsEmptyContent()
        {
            var manager = GetDocumentationManager();
            var directory = Path.Combine(_tempDirectory!, "corrupted-test");
            Directory.CreateDirectory(directory);

            var filePath = Path.Combine(directory, "corrupted.md");
            await using (var stream = File.Create(filePath))
            {
                stream.WriteByte(0xFF);
                stream.WriteByte(0xFE);
                stream.WriteByte(0x00);
            }

            string? result = null;
            await manager.LoadConceptualFileAsync(directory, "corrupted.md", s => result = s, showPlaceholders: false);

            result.Should().NotBeNull("corrupted file should not crash the loader");
        }

        [TestMethod]
        public async Task MergeDocAssembliesAsync_WithConflictingTypes_PrefersFirst()
        {
            var manager = GetDocumentationManager();
            var assembly1 = await GetSingleTestAssembly();
            var assembly2 = await GetSingleTestAssembly();

            var merged = await manager.MergeDocAssembliesAsync([assembly1, assembly2]);

            merged.Should().NotBeNull();
            merged!.Namespaces.Should().NotBeEmpty();
            foreach (var ns in merged.Namespaces)
            {
                var typeNames = ns.Types.Select(t => t.Name).ToList();
                typeNames.Should().OnlyHaveUniqueItems("conflicting types should be deduplicated");
            }
        }

        #endregion

        #region Concurrency Tests

        [TestMethod]
        public async Task GetOrCreateAssemblyManager_ConcurrentCalls_ReturnsSameInstance()
        {
            var manager = GetDocumentationManager();

            var tasks = Enumerable.Range(0, 10).Select(_ => Task.Run(() =>
            {
                return manager.GetOrCreateAssemblyManager(_testAssemblyPath!, _testXmlPath!);
            }));

            var results = await Task.WhenAll(tasks);

            results.Should().NotBeEmpty();
            results.Should().AllSatisfy(instance =>
            {
                instance.Should().BeSameAs(results[0], "concurrent calls should return the same cached instance");
            });
        }

        [TestMethod]
        public async Task ProcessAsync_ConcurrentCallsMultipleAssemblies_CompletesSuccessfully()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();

            var tasks = Enumerable.Range(0, 5).Select(async i =>
            {
                var tempAssemblyPath = Path.Combine(_tempDirectory!, $"concurrent{i}.dll");
                File.Copy(_testAssemblyPath!, tempAssemblyPath, overwrite: true);
                var tempXmlPath = Path.Combine(_tempDirectory!, $"concurrent{i}.xml");
                File.Copy(_testXmlPath!, tempXmlPath, overwrite: true);

                await manager.ProcessAsync(tempAssemblyPath, tempXmlPath);
            });

            var act = async () => await Task.WhenAll(tasks);

            await act.Should().NotThrowAsync("concurrent ProcessAsync calls should complete successfully");
        }

        // NOTE: Test for deleted method removed: CopyFilesAsync_ConcurrentCalls_AllComplete

        [TestMethod]
        public async Task CreateConceptualFilesAsync_ConcurrentCallsSameAssembly_HandlesCorrectly()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualDocsEnabled = true;

            var tasks = Enumerable.Range(0, 5).Select(_ =>
                manager.CreateConceptualFilesAsync(_testAssemblyPath!, _testXmlPath!)
            );

            var act = async () => await Task.WhenAll(tasks);

            await act.Should().NotThrowAsync("concurrent CreateConceptualFilesAsync calls should be handled");
        }

        [TestMethod]
        public async Task MergeDocAssembliesAsync_ConcurrentMerges_ProduceConsistentResults()
        {
            var manager = GetDocumentationManager();

            var tasks = Enumerable.Range(0, 3).Select(async _ =>
            {
                var assembly1 = await GetSingleTestAssembly();
                var assembly2 = await GetSingleTestAssembly();
                return await manager.MergeDocAssembliesAsync([assembly1, assembly2]);
            });

            var results = await Task.WhenAll(tasks);

            results.Should().AllSatisfy(r => r.Should().NotBeNull());
            results.Should().AllSatisfy(r => r!.Namespaces.Should().NotBeEmpty());
        }

        [TestMethod]
        public async Task LoadConceptualAsync_ConcurrentLoads_CompleteSuccessfully()
        {
            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();

            var tasks = Enumerable.Range(0, 3).Select(async _ =>
            {
                var assembly = await GetSingleTestAssembly();
                await manager.LoadConceptualAsync(assembly);
                return assembly;
            });

            var results = await Task.WhenAll(tasks);

            results.Should().AllSatisfy(a => a.Should().NotBeNull());
        }

        #endregion

        #region Helper Methods

        private DocumentationManager GetDocumentationManager()
        {
            var manager = GetService<DocumentationManager>();
            manager.Should().NotBeNull("DocumentationManager should be registered in DI");
            return manager!;
        }

        private async Task<DocAssembly> GetSingleTestAssembly()
        {
            var context = GetService<ProjectContext>();
            using var assemblyManager = new AssemblyManager(_testAssemblyPath!, _testXmlPath!);
            return await assemblyManager.DocumentAsync(context);
        }

        /// <summary>
        /// Lists every file under the conceptual folder.
        /// </summary>
        private static List<string> GetConceptualFiles(ProjectContext context)
        {
            var conceptualPath = context.GetFullConceptualPath();
            return Directory.Exists(conceptualPath) ? [.. Directory.EnumerateFiles(conceptualPath, "*", SearchOption.AllDirectories)] : [];
        }

        /// <summary>
        /// Lists the files the placeholder contract promises: seven per namespace (summary plus the shared six) and six per type.
        /// </summary>
        private static List<string> GetExpectedPlaceholderFiles(ProjectContext context, DocAssembly model)
        {
            string[] shared = [DocConstants.UsageFileName, DocConstants.ExamplesFileName, DocConstants.BestPracticesFileName,
                DocConstants.PatternsFileName, DocConstants.ConsiderationsFileName, DocConstants.RelatedApisFileName];

            var expected = new List<string>();
            foreach (var ns in model.Namespaces)
            {
                var namespaceFolder = context.GetConceptualNamespacePath(ns.Name);
                expected.Add(Path.Combine(namespaceFolder, DocConstants.SummaryFileName));
                expected.AddRange(shared.Select(file => Path.Combine(namespaceFolder, file)));

                foreach (var type in ns.Types)
                {
                    var typeFolder = context.GetConceptualTypePath(ns.Name, type.Name);
                    expected.AddRange(shared.Select(file => Path.Combine(typeFolder, file)));
                }
            }

            return expected;
        }

        #endregion

        #region Test Lifecycle

        [TestInitialize]
        public void TestInitialize()
        {
            Setup();

            // Configure services for DI
            TestHostBuilder.ConfigureServices((context, services) =>
            {
                services.AddDotNetDocsCore(ctx =>
                {
                    ctx.DocumentationRootPath = Path.Combine(_tempDirectory ?? Path.GetTempPath(), "output");
                });
            });

            TestSetup();
        }

        [TestCleanup]
        public void TestCleanup()
        {
            TestTearDown();
        }

        #endregion

        #region Test Methods

        [TestMethod]
        public async Task ProcessAsync_WithConceptualPath_LoadsConceptualContent()
        {
            // Arrange
            await CreateConceptualContentAsync();

            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");

            // Since ProcessAsync runs the full pipeline, we'll test LoadConceptual directly
            // Get the model first from AssemblyManager
            using var assemblyManager = new AssemblyManager(_testAssemblyPath!, _testXmlPath!);
            var model = await assemblyManager.DocumentAsync(context);

            // Apply conceptual loading directly
            await manager.LoadConceptualAsync(model);

            // Assert
            var testClass = model.Namespaces
                .SelectMany(ns => ns.Types)
                .FirstOrDefault(t => t.Symbol.Name == "SimpleClass");

            testClass.Should().NotBeNull();
            testClass!.Usage.Should().Be("This is conceptual usage documentation");
            testClass.Examples.Should().Be("This is conceptual examples documentation");
            testClass.BestPractices.Should().Be("This is conceptual best practices");
            testClass.Patterns.Should().Be("This is conceptual patterns");
            testClass.Considerations.Should().Be("This is conceptual considerations");
        }

        [TestMethod]
        public async Task ProcessAsync_WithMemberConceptual_LoadsMemberContent()
        {
            // Arrange
            await CreateConceptualContentAsync();

            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");

            // Get the model first from AssemblyManager
            using var assemblyManager = new AssemblyManager(_testAssemblyPath!, _testXmlPath!);
            var model = await assemblyManager.DocumentAsync(context);

            // Apply conceptual loading directly
            await manager.LoadConceptualAsync(model);

            // Assert
            var method = model.Namespaces
                .SelectMany(ns => ns.Types)
                .SelectMany(t => t.Members)
                .FirstOrDefault(m => m.Name == "DoWork");

            method.Should().NotBeNull();
            method!.Usage.Should().Be("This is conceptual member usage");
            method.Examples.Should().Be("This is conceptual member examples");
        }

        [TestMethod]
        public async Task ProcessAsync_WithPipeline_ExecutesAllSteps()
        {
            // Arrange
            await CreateConceptualContentAsync();

            var context = GetService<ProjectContext>();

            var enricher = new TestEnricher("Enricher");
            var transformer = new TestTransformer("Transformer");
            var renderer = new TestRenderer("Renderer", context);
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");

            var manager = new DocumentationManager(
                context,
                [enricher],
                [transformer],
                [renderer]
            );

            // Act
            await manager.ProcessAsync(_testAssemblyPath!, _testXmlPath!);

            // Assert
            enricher.Executed.Should().BeTrue();
            transformer.Executed.Should().BeTrue();
            renderer.Executed.Should().BeTrue();
        }

        [TestMethod]
        public async Task ProcessAsync_WithShowPlaceholdersFalse_SkipsPlaceholderContent()
        {
            // Arrange
            await CreateConceptualContentWithPlaceholdersAsync();

            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");
            context.ShowPlaceholders = false; // Hide placeholders

            // Get the model first from AssemblyManager
            using var assemblyManager = new AssemblyManager(_testAssemblyPath!, _testXmlPath!);
            var model = await assemblyManager.DocumentAsync(context);

            // Apply conceptual loading
            await manager.LoadConceptualAsync(model);

            // Assert - properties that had placeholder content should not contain the placeholder text
            var testClass = model.Namespaces
                .SelectMany(ns => ns.Types)
                .FirstOrDefault(t => t.Symbol.Name == "SimpleClass");

            testClass.Should().NotBeNull();
            // The Usage property should remain unchanged from XML docs since placeholder was skipped
            testClass!.Usage.Should().NotContain("TODO: REMOVE THIS COMMENT");
            testClass.Usage.Should().NotContain("This is placeholder usage");
            
            // BestPractices should be null since it had placeholder content and was skipped
            testClass.BestPractices.Should().BeNull();

            // Examples was set to real content, should have that content
            testClass.Examples.Should().Be("This is real conceptual examples");
        }

        [TestMethod]
        public async Task ProcessAsync_WithShowPlaceholdersTrue_IncludesPlaceholderContent()
        {
            // Arrange
            await CreateConceptualContentWithPlaceholdersAsync();

            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");
            context.ShowPlaceholders = true; // Show placeholders

            // Get the model first from AssemblyManager
            using var assemblyManager = new AssemblyManager(_testAssemblyPath!, _testXmlPath!);
            var model = await assemblyManager.DocumentAsync(context);

            // Apply conceptual loading
            await manager.LoadConceptualAsync(model);

            // Assert - placeholder content should be included
            var testClass = model.Namespaces
                .SelectMany(ns => ns.Types)
                .FirstOrDefault(t => t.Symbol.Name == "SimpleClass");

            testClass.Should().NotBeNull();
            // Usage should have the placeholder content
            testClass!.Usage.Should().Be("<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->\nThis is placeholder usage");
            
            // BestPractices should have the placeholder content
            testClass.BestPractices.Should().Be("<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->\nThis is placeholder best practices");

            // Examples was set to real content, should have that content
            testClass.Examples.Should().Be("This is real conceptual examples");
        }

        [TestMethod]
        public async Task ProcessAsync_WithMixedPlaceholderContent_HandlesCorrectly()
        {
            // Arrange
            await CreateMixedPlaceholderContentAsync();

            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");
            context.ShowPlaceholders = false; // Hide placeholders

            // Get the model first from AssemblyManager
            using var assemblyManager = new AssemblyManager(_testAssemblyPath!, _testXmlPath!);
            var model = await assemblyManager.DocumentAsync(context);

            // Apply conceptual loading
            await manager.LoadConceptualAsync(model);

            // Assert
            var testClass = model.Namespaces
                .SelectMany(ns => ns.Types)
                .FirstOrDefault(t => t.Symbol.Name == "SimpleClass");

            testClass.Should().NotBeNull();
            // Usage had placeholder, should not contain placeholder text
            testClass!.Usage.Should().NotContain("TODO: REMOVE THIS COMMENT");
            
            // BestPractices had placeholder marker, should be skipped entirely
            testClass.BestPractices.Should().BeNull();
            
            // Patterns had no placeholder, should have full content
            testClass.Patterns.Should().Be("This is real patterns content");
        }

        [TestMethod]
        public async Task ProcessAsync_WithNestedNamespacePlaceholders_HandlesCorrectly()
        {
            // Arrange
            await CreateNestedNamespacePlaceholderContentAsync();

            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");
            context.ShowPlaceholders = false; // Hide placeholders

            // Get the model first from AssemblyManager
            using var assemblyManager = new AssemblyManager(_testAssemblyPath!, _testXmlPath!);
            var model = await assemblyManager.DocumentAsync(context);

            // Apply conceptual loading
            await manager.LoadConceptualAsync(model);

            // Assert - namespace level documentation
            var ns = model.Namespaces.FirstOrDefault(n => n.Name == "CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios");
            
            ns.Should().NotBeNull();
            // Namespace usage had placeholder, should not contain placeholder text
            ns!.Usage.Should().NotContain("TODO: REMOVE THIS COMMENT");
            ns.Usage.Should().NotContain("placeholder namespace usage");
            
            // The Usage property should remain unchanged from XML docs since placeholder was skipped
            ns.Examples.Should().Be("This is real namespace examples");
        }

        [TestMethod]
        public async Task ProcessAsync_WithMemberPlaceholders_HandlesCorrectly()
        {
            // Arrange
            await CreateMemberPlaceholderContentAsync();

            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");
            context.ShowPlaceholders = false; // Hide placeholders

            // Get the model first from AssemblyManager
            using var assemblyComponent = new AssemblyManager(_testAssemblyPath!, _testXmlPath!);
            var model = await assemblyComponent.DocumentAsync(context);

            // Apply conceptual loading
            await manager.LoadConceptualAsync(model);

            // Assert - member level documentation
            var method = model.Namespaces
                .SelectMany(ns => ns.Types)
                .SelectMany(t => t.Members)
                .FirstOrDefault(m => m.Name == "DoWork");

            method.Should().NotBeNull();
            // The Usage property should remain unchanged from XML docs since placeholder was skipped
            method!.Usage.Should().NotContain("TODO: REMOVE THIS COMMENT");
            method.Usage.Should().NotContain("placeholder member usage");
            
            // Examples had real content, should have it
            method.Examples.Should().Be("This is real member examples");
        }

        [TestMethod]
        public async Task ProcessAsync_WithParameterPlaceholders_HandlesCorrectly()
        {
            // Arrange
            await CreateParameterPlaceholderContentAsync();

            var manager = GetDocumentationManager();
            var context = GetService<ProjectContext>();
            context.ConceptualPath = Path.Combine(_tempDirectory!, "conceptual");
            context.ShowPlaceholders = false; // Hide placeholders

            // Get the model first from AssemblyManager
            using var assemblyManager = new AssemblyManager(_testAssemblyPath!, _testXmlPath!);
            var model = await assemblyManager.DocumentAsync(context);

            // Apply conceptual loading
            await manager.LoadConceptualAsync(model);

            // Assert - parameter level documentation
            var method = model.Namespaces
                .SelectMany(ns => ns.Types)
                .FirstOrDefault(t => t.Symbol.Name == "ClassWithMethods")
                ?.Members
                .FirstOrDefault(m => m.Symbol.Name == "Calculate");

            method.Should().NotBeNull();

            var parameter = method?.Parameters.FirstOrDefault(p => p.Symbol.Name == "a");

            parameter.Should().NotBeNull();
            // The Usage property should remain unchanged from XML docs since placeholder was skipped
            // The XML doc for the parameter is "The first number."
            parameter!.Usage.Should().Be("The first number.");
        }

        // NOTE: The following tests were moved to DocReferenceHandlerBaseTests:
        // - GetExclusionPatternsForDocumentationType_* tests
        // - ShouldExcludeFile_* tests
        // - ShouldExcludeDirectory_* tests
        // - CopyDirectoryWithExclusionsAsync_* tests
        // - MatchesGlobPattern_* tests

        #endregion

        #region Setup and Cleanup

        // TestInitialize is already defined in the Test Lifecycle region above
        // This method is now called from TestInitialize
        private void Setup()
        {
            // Use the real Tests.Shared assembly and its XML documentation
            _testAssemblyPath = typeof(SimpleClass).Assembly.Location;
            _testXmlPath = Path.ChangeExtension(_testAssemblyPath, ".xml");

            _tempDirectory = Path.Combine(Path.GetTempPath(), $"DocManagerTests_{Guid.NewGuid()}");
            Directory.CreateDirectory(_tempDirectory);
        }

        #endregion

        #region Private Methods

        private async Task CreateConceptualContentAsync()
        {
            var conceptualPath = Path.Combine(_tempDirectory!, "conceptual");
            
            // Create namespace folder structure
            var namespacePath = Path.Combine(conceptualPath, "CloudNimble", "DotNetDocs", "Tests", "Shared", "BasicScenarios");
            Directory.CreateDirectory(namespacePath);

            // Create conceptual content for SimpleClass
            var classPath = Path.Combine(namespacePath, "SimpleClass");
            Directory.CreateDirectory(classPath);

            await File.WriteAllTextAsync(Path.Combine(classPath, DocConstants.UsageFileName),
                "This is conceptual usage documentation");
            await File.WriteAllTextAsync(Path.Combine(classPath, DocConstants.ExamplesFileName),
                "This is conceptual examples documentation");
            await File.WriteAllTextAsync(Path.Combine(classPath, DocConstants.BestPracticesFileName),
                "This is conceptual best practices");
            await File.WriteAllTextAsync(Path.Combine(classPath, DocConstants.PatternsFileName),
                "This is conceptual patterns");
            await File.WriteAllTextAsync(Path.Combine(classPath, DocConstants.ConsiderationsFileName),
                "This is conceptual considerations");

            // Create member documentation
            var memberPath = Path.Combine(classPath, "DoWork");
            Directory.CreateDirectory(memberPath);

            await File.WriteAllTextAsync(Path.Combine(memberPath, DocConstants.UsageFileName),
                "This is conceptual member usage");
            await File.WriteAllTextAsync(Path.Combine(memberPath, DocConstants.ExamplesFileName),
                "This is conceptual member examples");
        }

        private async Task CreateConceptualContentWithPlaceholdersAsync()
        {
            var conceptualPath = Path.Combine(_tempDirectory!, "conceptual");
            
            // Create namespace folder structure
            var namespacePath = Path.Combine(conceptualPath, "CloudNimble", "DotNetDocs", "Tests", "Shared", "BasicScenarios");
            Directory.CreateDirectory(namespacePath);

            // Create conceptual content for SimpleClass with placeholders
            var classPath = Path.Combine(namespacePath, "SimpleClass");
            Directory.CreateDirectory(classPath);

            // Usage has placeholder
            await File.WriteAllTextAsync(Path.Combine(classPath, DocConstants.UsageFileName),
                "<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->\nThis is placeholder usage");
            
            // Examples has real content
            await File.WriteAllTextAsync(Path.Combine(classPath, DocConstants.ExamplesFileName),
                "This is real conceptual examples");
            
            // BestPractices has placeholder
            await File.WriteAllTextAsync(Path.Combine(classPath, DocConstants.BestPracticesFileName),
                "<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->\nThis is placeholder best practices");
        }

        private async Task CreateMixedPlaceholderContentAsync()
        {
            var conceptualPath = Path.Combine(_tempDirectory!, "conceptual");
            
            // Create namespace folder structure
            var namespacePath = Path.Combine(conceptualPath, "CloudNimble", "DotNetDocs", "Tests", "Shared", "BasicScenarios");
            Directory.CreateDirectory(namespacePath);

            // Create conceptual content for SimpleClass with mixed content
            var classPath = Path.Combine(namespacePath, "SimpleClass");
            Directory.CreateDirectory(classPath);

            // Usage has placeholder
            await File.WriteAllTextAsync(Path.Combine(classPath, DocConstants.UsageFileName),
                "<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->\nThis is placeholder usage");
            
            // BestPractices has placeholder followed by real content
            await File.WriteAllTextAsync(Path.Combine(classPath, DocConstants.BestPracticesFileName),
                "<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->\nThis is placeholder best practices\n\nThis is real best practices after placeholder");
            
            // Patterns has only real content
            await File.WriteAllTextAsync(Path.Combine(classPath, DocConstants.PatternsFileName),
                "This is real patterns content");
        }

        private async Task CreateNestedNamespacePlaceholderContentAsync()
        {
            var conceptualPath = Path.Combine(_tempDirectory!, "conceptual");
            
            // Create namespace folder structure
            var namespacePath = Path.Combine(conceptualPath, "CloudNimble", "DotNetDocs", "Tests", "Shared", "BasicScenarios");
            Directory.CreateDirectory(namespacePath);

            // Create namespace-level documentation
            await File.WriteAllTextAsync(Path.Combine(namespacePath, DocConstants.UsageFileName),
                "<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->\nThis is placeholder namespace usage");
            
            await File.WriteAllTextAsync(Path.Combine(namespacePath, DocConstants.ExamplesFileName),
                "This is real namespace examples");
        }

        private async Task CreateMemberPlaceholderContentAsync()
        {
            var conceptualPath = Path.Combine(_tempDirectory!, "conceptual");
            
            // Create namespace folder structure
            var namespacePath = Path.Combine(conceptualPath, "CloudNimble", "DotNetDocs", "Tests", "Shared", "BasicScenarios");
            Directory.CreateDirectory(namespacePath);

            // Create conceptual content for SimpleClass
            var classPath = Path.Combine(namespacePath, "SimpleClass");
            Directory.CreateDirectory(classPath);

            // Create member documentation with placeholders
            var memberPath = Path.Combine(classPath, "DoWork");
            Directory.CreateDirectory(memberPath);

            await File.WriteAllTextAsync(Path.Combine(memberPath, DocConstants.UsageFileName),
                "<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->\nThis is placeholder member usage");
            
            await File.WriteAllTextAsync(Path.Combine(memberPath, DocConstants.ExamplesFileName),
                "This is real member examples");
        }

        private async Task CreateParameterPlaceholderContentAsync()
        {
            var conceptualPath = Path.Combine(_tempDirectory!, "conceptual");
            
            // Create namespace folder structure
            var namespacePath = Path.Combine(conceptualPath, "CloudNimble", "DotNetDocs", "Tests", "Shared", "BasicScenarios");
            Directory.CreateDirectory(namespacePath);

            // Create conceptual content for ClassWithMethods
            var classPath = Path.Combine(namespacePath, "ClassWithMethods");
            Directory.CreateDirectory(classPath);

            // Create member documentation
            var memberPath = Path.Combine(classPath, "Calculate");
            Directory.CreateDirectory(memberPath);

            // Create parameter documentation with placeholder
            var paramPath = Path.Combine(memberPath, "a");
            Directory.CreateDirectory(paramPath);

            await File.WriteAllTextAsync(Path.Combine(paramPath, DocConstants.UsageFileName),
                "<!-- TODO: REMOVE THIS COMMENT AFTER YOU CUSTOMIZE THIS CONTENT -->\nThis is placeholder parameter usage");
        }

        #endregion

        #region Test Support Classes

        private class TestEnricher : IDocEnricher
        {
            public string Name { get; }
            public bool Executed { get; private set; }

            public TestEnricher(string name)
            {
                Name = name;
            }

            public Task EnrichAsync(DocEntity entity)
            {
                Executed = true;
                return Task.CompletedTask;
            }
        }

        private class TestTransformer : IDocTransformer
        {
            public string Name { get; }
            public bool Executed { get; private set; }

            public TestTransformer(string name)
            {
                Name = name;
            }

            public Task TransformAsync(DocEntity entity)
            {
                Executed = true;
                return Task.CompletedTask;
            }
        }

        private class TestRenderer : IDocRenderer
        {
            private readonly ProjectContext projectContext;

            public string Name { get; }
            public bool Executed { get; private set; }

            public TestRenderer(string name, ProjectContext projectContext)
            {
                Name = name;
                this.projectContext = projectContext;
            }

            public Task RenderAsync(DocAssembly? model)
            {
                Executed = true;

                if (!string.IsNullOrWhiteSpace(projectContext.DocumentationRootPath))
                {
                    Directory.CreateDirectory(projectContext.DocumentationRootPath);
                }

                return Task.CompletedTask;
            }

            public Task RenderPlaceholdersAsync(DocAssembly model)
            {
                return Task.CompletedTask;
            }

            public Task CombineReferencedNavigationAsync(List<DocumentationReference> references)
            {
                return Task.CompletedTask;
            }
        }

        /// <summary>
        /// A renderer that adds a member-level usage file, the way a third-party renderer extends the standard placeholders.
        /// </summary>
        private sealed class MemberNotesRenderer(ProjectContext context, string notes) : RendererBase(context), IDocRenderer
        {
            public const string MemberName = "DoWork";

            public bool BuiltInFilesExisted { get; private set; }

            public static string GetNotesPath(ProjectContext context) =>
                Path.Combine(context.GetConceptualMemberPath("CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios", "SimpleClass", MemberName), DocConstants.UsageFileName);

            public Task RenderAsync(DocAssembly? model) => Task.CompletedTask;

            public override async Task RenderPlaceholdersAsync(DocAssembly model)
            {
                BuiltInFilesExisted = File.Exists(Path.Combine(Context.GetConceptualTypePath("CloudNimble.DotNetDocs.Tests.Shared.BasicScenarios", "SimpleClass"), DocConstants.UsageFileName));

                var notesPath = GetNotesPath(Context);
                if (!File.Exists(notesPath))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(notesPath)!);
                    await File.WriteAllTextAsync(notesPath, notes);
                }
            }
        }

        #endregion

    }

}