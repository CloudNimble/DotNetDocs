using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using CloudNimble.DotNetDocs.Sdk.Tasks;
using CloudNimble.DotNetDocs.Tests.Shared;
using FluentAssertions;
using Microsoft.Build.Construction;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Execution;
using Microsoft.Build.Framework;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace CloudNimble.DotNetDocs.Tests.Sdk.Tasks
{

    /// <summary>
    /// Evaluates a real <c>.docsproj</c> against the SDK's <c>Sdk.props</c> and <c>Sdk.targets</c> to verify that the SDK's
    /// MSBuild properties actually reach <see cref="GenerateDocumentationTask"/>.
    /// </summary>
    /// <remarks>
    /// The task's own tests can't catch a property the targets file forgets to pass, because they set task parameters directly.
    /// </remarks>
    [TestClass]
    [DoNotParallelize]
    public class SdkTargetsTests : DotNetDocsTestBase
    {

        #region Fields

        private ProjectCollection _projectCollection = null!;
        private string _testProjectPath = null!;

        #endregion

        #region Test Lifecycle

        [TestInitialize]
        public void TestInitialize()
        {
            _testProjectPath = Path.Combine(Path.GetTempPath(), $"SdkTargetsTest_{Guid.NewGuid()}");
            Directory.CreateDirectory(_testProjectPath);
            _projectCollection = new ProjectCollection();
        }

        [TestCleanup]
        public void TestCleanup()
        {
            _projectCollection.UnloadAllProjects();
            _projectCollection.Dispose();

            if (Directory.Exists(_testProjectPath))
            {
                Directory.Delete(_testProjectPath, true);
            }
        }

        #endregion

        #region Tests

        [TestMethod]
        public void GenerateDocumentation_PassesEverySdkPropertyThatMatchesATaskParameter()
        {
            var project = LoadDocsProject(string.Empty);
            var task = GetGenerateDocumentationTask(project);

            // A task parameter with an SDK property of the same name is a setting users expect to work from the .docsproj.
            var unwired = GetSettableTaskParameters()
                .Where(name => !string.IsNullOrWhiteSpace(project.GetPropertyValue(name)))
                .Where(name => !task.Parameters.ContainsKey(name))
                .ToList();

            unwired.Should().BeEmpty("every SDK property with a matching GenerateDocumentationTask parameter must be passed to the task");
        }

        [TestMethod]
        [DataRow("", "conceptual")]
        [DataRow("<ConceptualPath>content/concepts</ConceptualPath>", "content/concepts")]
        public void GenerateDocumentation_PassesConceptualPath(string propertyXml, string expected)
        {
            var project = LoadDocsProject(propertyXml);
            var task = GetGenerateDocumentationTask(project);

            task.Parameters.Should().ContainKey(nameof(GenerateDocumentationTask.ConceptualPath));
            project.ExpandString(task.Parameters[nameof(GenerateDocumentationTask.ConceptualPath)])
                .Should().Be(expected, "the task should receive the ConceptualPath set in the .docsproj, or the SDK default");
        }

        [TestMethod]
        public void GenerateDocumentation_WithDefaultDocumentationRoot_WritesToProjectDirectory()
        {
            var project = LoadDocsProject(string.Empty);
            var task = GetGenerateDocumentationTask(project);

            NormalizePath(project.ExpandString(task.Parameters[nameof(GenerateDocumentationTask.OutputPath)]))
                .Should().Be(NormalizePath(_testProjectPath), "DocumentationRoot defaults to the .docsproj folder");
        }

        [TestMethod]
        public void GenerateDocumentation_WithCustomDocumentationRoot_WritesToDocumentationRoot()
        {
            var documentationRoot = GetSiblingDocumentationRoot();
            var project = LoadDocsProject($"<DocumentationRoot>{documentationRoot}</DocumentationRoot>");
            var task = GetGenerateDocumentationTask(project);

            NormalizePath(project.ExpandString(task.Parameters[nameof(GenerateDocumentationTask.OutputPath)]))
                .Should().Be(NormalizePath(documentationRoot), "generated docs belong in the same folder the SDK reads the docs site from");
        }

        [TestMethod]
        public void GenerateDocumentation_WithCustomDocumentationRoot_PassesNoPathInsideProjectDirectory()
        {
            var project = LoadDocsProject($"<DocumentationRoot>{GetSiblingDocumentationRoot()}</DocumentationRoot>");
            var task = GetGenerateDocumentationTask(project);
            var projectDirectory = NormalizePath(_testProjectPath) + Path.DirectorySeparatorChar;

            // Docs-site paths come from DocumentationRoot. A path under the .docsproj folder here means a parameter skipped it.
            var misrouted = task.Parameters
                .SelectMany(parameter => project.ExpandString(parameter.Value)
                    .Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Where(Path.IsPathRooted)
                    .Where(path => (NormalizePath(path) + Path.DirectorySeparatorChar).StartsWith(projectDirectory, StringComparison.OrdinalIgnoreCase))
                    .Select(path => $"{parameter.Key}={path}"))
                .ToList();

            misrouted.Should().BeEmpty("no docs-site path should point into the .docsproj folder when DocumentationRoot is elsewhere");
        }

        [TestMethod]
        [DataRow(null)]
        [DataRow("*Undefined*")]
        public void DiscoverDocumentedProjects_WithoutSolutionPath_PassesProjectDirectory(string? solutionPath)
        {
            var globalProperties = solutionPath is null ? null : new Dictionary<string, string> { ["SolutionPath"] = solutionPath };
            var project = LoadDocsProject(string.Empty, globalProperties);
            var task = GetDiscoverDocumentedProjectsTask(project);

            task.Condition.Should().Contain("ProjectReference", "explicit ProjectReferences skip solution discovery");
            NormalizePath(project.ExpandString(task.Parameters[nameof(DiscoverDocumentedProjectsTask.ProjectDirectory)]))
                .Should().Be(NormalizePath(_testProjectPath), "the task looks next to the .docsproj for a solution file, not every csproj under the parent folder");
        }

        [TestMethod]
        public void DiscoverDocumentedProjects_WithSolutionPath_PassesSolutionPath()
        {
            var solutionPath = Path.Combine(Path.GetTempPath(), $"SdkTargetsTest_{Guid.NewGuid()}.slnx");
            var project = LoadDocsProject(string.Empty, new Dictionary<string, string> { ["SolutionPath"] = solutionPath });

            NormalizePath(project.ExpandString(GetDiscoverDocumentedProjectsTask(project).Parameters[nameof(DiscoverDocumentedProjectsTask.SolutionPath)]))
                .Should().Be(NormalizePath(solutionPath), "a solution build already knows the solution file");
        }

        [TestMethod]
        public void DiscoverDocumentedProjects_WithProjectReferences_DoesNotRunDiscoveryTask()
        {
            var project = LoadDocsProject(string.Empty, itemXml: """
                <ItemGroup>
                    <ProjectReference Include="..\Lib\Lib.csproj" />
                </ItemGroup>
                """);
            var task = GetDiscoverDocumentedProjectsTask(project);

            project.ExpandString(task.Condition).Replace(" ", string.Empty)
                .Should().Contain("==''", "author-specified ProjectReferences are the documented set");
            project.GetItems("ProjectReference").Should().ContainSingle()
                .Which.EvaluatedInclude.Should().Be(Path.Combine("..", "Lib", "Lib.csproj"));
        }

        [TestMethod]
        public void Build_DependsOnResolveReferences()
        {
            var project = LoadDocsProject(string.Empty);

            project.Targets["Build"].DependsOnTargets
                .Should().Contain("ResolveReferences", "explicit ProjectReferences must build (and build their own references) before documentation generation");
        }

        [TestMethod]
        public void SdkProps_ProjectReference_SetsOutputItemTypeToDocumentedProjectOutputs()
        {
            var project = LoadDocsProject(string.Empty, itemXml: """
                <ItemGroup>
                    <ProjectReference Include="..\Lib\Lib.csproj" />
                </ItemGroup>
                """);

            project.GetItems("ProjectReference").Should().ContainSingle()
                .Which.GetMetadataValue("OutputItemType")
                .Should().Be("DocumentedProjectOutputs", "ResolveProjectReferences captures TargetOutputs even when NoTargets sets ReferenceOutputAssembly=false");
        }

        [TestMethod]
        public void SdkProps_ProjectReference_DoesNotSkipGetTargetFrameworkProperties()
        {
            var project = LoadDocsProject(string.Empty, itemXml: """
                <ItemGroup>
                    <ProjectReference Include="..\Lib\Lib.csproj" />
                </ItemGroup>
                """);

            var reference = project.GetItems("ProjectReference").Should().ContainSingle().Subject;
            reference.GetMetadataValue("SkipGetTargetFrameworkProperties")
                .Should().Be("false", "multi-targeted ProjectReferences need SetTargetFramework so GetTargetPath returns a dll instead of an empty outer TargetPath");
            reference.GetMetadataValue("ReferenceOutputAssembly")
                .Should().Be("false", "the docs project must not compile against library outputs");
        }

        [TestMethod]
        public void GenerateDocumentation_QueriesGetTargetPathWhenDocumentedProjectOutputsAreEmpty()
        {
            var project = LoadDocsProject(string.Empty);
            var getTargetPath = project.Targets["GenerateDocumentation"].Tasks
                .Where(task => task.Name == "MSBuild")
                .SingleOrDefault(task => task.Parameters.TryGetValue("Targets", out var targets) && targets == "GetTargetPath");

            getTargetPath.Should().NotBeNull("command-line Build of a multi-targeted ref does not return TargetPath, so GenerateDocumentation must query GetTargetPath");
            getTargetPath!.Parameters["Projects"].Should().Contain("_MSBuildProjectReferenceExistent");
            getTargetPath.Parameters["Properties"].Should().Contain("SetTargetFramework");
            getTargetPath.Condition.Should().Contain("DocumentedProjectOutputs");
            getTargetPath.Outputs.OfType<ProjectTaskOutputItemInstance>()
                .Should().Contain(output => output.ItemType == "DocumentedProjectOutputs");
        }

        [TestMethod]
        public void GenerateDocumentation_FallbackAssemblyPaths_RequireTargetFrameworkAndAssemblyName()
        {
            var project = LoadDocsProject(string.Empty);
            var fallback = project.Targets["GenerateDocumentation"].Children
                .OfType<ProjectItemGroupTaskInstance>()
                .SelectMany(group => group.Items)
                .Where(item => item.ItemType == "AssemblyPaths" && item.Include.Contains("DocumentedProjects"))
                .ToList();

            fallback.Should().NotBeEmpty("solution-discovered projects still guess bin/$(Configuration)/$(TFM)/$(AssemblyName).dll");
            fallback.Should().OnlyContain(item =>
                    item.Condition.Contains("TargetFramework", StringComparison.OrdinalIgnoreCase)
                    && item.Condition.Contains("AssemblyName", StringComparison.OrdinalIgnoreCase),
                "ProjectReference items have no TFM or AssemblyName; guessing without them writes bin\\Debug\\.dll and drops api-reference");
        }

        [TestMethod]
        public void GenerateDocumentation_RecordsGeneratedFilesAsFileWrites()
        {
            var project = LoadDocsProject(string.Empty);

            project.Targets["GenerateDocumentation"].Children
                .OfType<ProjectItemGroupTaskInstance>()
                .SelectMany(group => group.Items)
                .Should().Contain(item => item.ItemType == "FileWrites" && item.Include.Contains("GeneratedDocumentationFiles"),
                    "dotnet clean should remove generated documentation");
        }

        [TestMethod]
        [DataRow("", true)]
        [DataRow("<ShowPlaceholders>false</ShowPlaceholders>", false)]
        public void GenerateDocumentation_ShowPlaceholders_DefaultsToTrue(string propertyXml, bool expected)
        {
            var project = LoadDocsProject(propertyXml);
            var task = GetGenerateDocumentationTask(project);
            var value = project.ExpandString(task.Parameters[nameof(GenerateDocumentationTask.ShowPlaceholders)]);

            // MSBuild doesn't set a task parameter whose value expands to empty, so the task's own default applies.
            var effective = string.IsNullOrWhiteSpace(value) ? new GenerateDocumentationTask().ShowPlaceholders : bool.Parse(value);

            effective.Should().Be(expected, "placeholders should appear by default, and a .docsproj can turn them off");
        }

        [TestMethod]
        public void SdkProps_WithCustomConceptualPath_IncludesConceptualFilesInProject()
        {
            // Use a .json file, because the SDK already globs .mdz, .md, .mdx, and image files anywhere in the project.
            var conceptualFile = Path.Combine(_testProjectPath, "content", "concepts", "MyNamespace", "metadata.json");
            Directory.CreateDirectory(Path.GetDirectoryName(conceptualFile)!);
            File.WriteAllText(conceptualFile, "{}");
            File.WriteAllText(Path.Combine(_testProjectPath, "docs.json"), "{}");

            var project = LoadDocsProject("<ConceptualPath>content/concepts</ConceptualPath>");

            project.GetItems("None")
                .Select(item => Path.GetFullPath(Path.Combine(_testProjectPath, item.EvaluatedInclude)))
                .Should().Contain(Path.GetFullPath(conceptualFile), "files in a custom ConceptualPath should appear in the project");
        }

        [TestMethod]
        public void SdkProps_RedirectsIntermediateOutput_ToPerUserCacheNotSharedTemp()
        {
            var project = LoadDocsProject(string.Empty);
            var intermediate = project.GetPropertyValue("BaseIntermediateOutputPath");
            var output = project.GetPropertyValue("BaseOutputPath");

            NormalizePath(intermediate).Should().Be(GetExpectedUserCachePath("Documentation", "Test", "obj"),
                "obj must live in a directory the current user already owns, not under shared temp");
            NormalizePath(output).Should().Be(GetExpectedUserCachePath("Documentation", "Test", "bin"),
                "bin must live next to obj in the per-user cache");
            if (OperatingSystem.IsWindows())
            {
                NormalizePath(intermediate).Should().StartWith(NormalizePath(Path.GetTempPath()),
                    "Windows GetTempPath is already per-user (%LOCALAPPDATA%\\Temp)");
            }
            else
            {
                NormalizePath(intermediate).Should().NotStartWith(NormalizePath(Path.GetTempPath()),
                    "Unix GetTempPath follows TMPDIR, which can be a shared scratch volume");
            }
        }

        [TestMethod]
        public void SdkProps_WhenOSIsUnix_DoesNotUseGetTempPath()
        {
            var project = LoadDocsProject(string.Empty, new Dictionary<string, string> { ["OS"] = "Unix" });
            var intermediate = NormalizePath(project.GetPropertyValue("BaseIntermediateOutputPath"));
            var xdgCacheHome = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
            var unixCacheRoot = !string.IsNullOrWhiteSpace(xdgCacheHome)
                ? xdgCacheHome
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");

            intermediate.Should().Be(NormalizePath(Path.Combine(unixCacheRoot, "DotNetDocs", "Documentation", "Test", "obj")),
                "$(OS) == Unix must use XDG_CACHE_HOME or ~/.cache even when GetTempPath is a private directory");
            intermediate.Should().NotStartWith(NormalizePath(Path.GetTempPath()),
                "Unix must not take GetTempPath; TMPDIR can be a world-writable volume that is not /tmp");
        }

        [TestMethod]
        public void SdkProps_MSBuildProjectExtensionsPath_MatchesIntermediateOutputWithTrailingSlash()
        {
            var project = LoadDocsProject(string.Empty);
            var extensions = project.GetPropertyValue("MSBuildProjectExtensionsPath");

            NormalizePath(extensions).Should().Be(GetExpectedUserCachePath("Documentation", "Test", "obj"),
                "NuGet writes $(MSBuildProjectFile).*.props here and Microsoft.Common.props wildcard-imports them");
            extensions.Should().EndWith(Path.DirectorySeparatorChar.ToString(),
                "Microsoft.Common.props concatenates MSBuildProjectExtensionsPath and the project file name");
        }

        [TestMethod]
        public void SdkProps_WithSolutionName_UsesSolutionNameInCachePath()
        {
            var project = LoadDocsProject(string.Empty, new Dictionary<string, string> { ["SolutionName"] = "Bar" });

            NormalizePath(project.GetPropertyValue("BaseIntermediateOutputPath"))
                .Should().Be(GetExpectedUserCachePath("Bar", "Test", "obj"));
        }

        [TestMethod]
        public void SdkProps_WithDotNetDocsCacheRoot_UsesOverride()
        {
            var cacheRoot = Path.Combine(_testProjectPath, "cache-root");
            var project = LoadDocsProject(string.Empty, new Dictionary<string, string> { ["DotNetDocsCacheRoot"] = cacheRoot });

            NormalizePath(project.GetPropertyValue("BaseIntermediateOutputPath"))
                .Should().Be(NormalizePath(Path.Combine(cacheRoot, "DotNetDocs", "Documentation", "Test", "obj")));
        }

        [TestMethod]
        public void SdkProps_WithCI_DoesNotRedirectOutputPaths()
        {
            var project = LoadDocsProject(string.Empty, new Dictionary<string, string> { ["CI"] = "true" });

            project.GetPropertyValue("BaseIntermediateOutputPath").Should().BeEmpty(
                "CI leaves obj next to the project so vulnerability scanners can find restore assets");
            project.GetPropertyValue("BaseOutputPath").Should().BeEmpty();
        }

        [TestMethod]
        public void SdkProps_RunnerCIEnvironment_DoesNotSkipRedirect()
        {
            var previous = Environment.GetEnvironmentVariable("CI");
            Environment.SetEnvironmentVariable("CI", "true");
            try
            {
                var project = LoadDocsProject(string.Empty);

                project.GetPropertyValue("BaseIntermediateOutputPath").Should().NotBeNullOrWhiteSpace(
                    "GitHub Actions sets CI=true in the environment; evaluation tests must not inherit it or the cache redirect never runs");
            }
            finally
            {
                Environment.SetEnvironmentVariable("CI", previous);
            }
        }

        [TestMethod]
        public void PushToLocalFeed_UnzipsPackageIntoNuGetGlobalPackagesCache()
        {
            var csproj = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, projectPath, "..", "CloudNimble.DotNetDocs.Sdk", "CloudNimble.DotNetDocs.Sdk.csproj"));
            File.Exists(csproj).Should().BeTrue($"the SDK project should be at '{csproj}'");

            var target = ProjectRootElement.Open(csproj).Targets.Single(t => t.Name == "PushToLocalFeed");
            target.AfterTargets.Should().Be("Pack");

            var cacheDir = target.PropertyGroups
                .SelectMany(group => group.Properties)
                .Should().ContainSingle(property => property.Name == "_DotNetDocsSdkCacheDir").Subject.Value;
            cacheDir.Should().Contain("NuGetPackageRoot");
            cacheDir.Should().Contain("PackageVersion");
            cacheDir.Should().Contain("ToLowerInvariant",
                "NuGet extracts to a lowercase package id folder; a cased path would miss the cache MSBuild already resolved");

            var unzip = target.Tasks.Should().ContainSingle(t => t.Name == "Unzip").Subject;
            unzip.GetParameter("SourceFiles").Should().Contain("PackageOutputPath");
            unzip.GetParameter("DestinationFolder").Should().Contain("_DotNetDocsSdkCacheDir");
        }

        #endregion

        #region Private Methods

        /// <summary>
        /// Gets the <see cref="DiscoverDocumentedProjectsTask"/> invocation from the <c>DiscoverDocumentedProjects</c> target.
        /// </summary>
        /// <param name="project">The evaluated project instance.</param>
        /// <returns>The task invocation with its unevaluated parameters.</returns>
        private static ProjectTaskInstance GetDiscoverDocumentedProjectsTask(ProjectInstance project)
        {
            project.Targets.Should().ContainKey("DiscoverDocumentedProjects");

            return project.Targets["DiscoverDocumentedProjects"].Tasks
                .Single(task => task.Name == typeof(DiscoverDocumentedProjectsTask).FullName);
        }

        /// <summary>
        /// Gets the <see cref="GenerateDocumentationTask"/> invocation from the <c>GenerateDocumentation</c> target.
        /// </summary>
        /// <param name="project">The evaluated project instance.</param>
        /// <returns>The task invocation with its unevaluated parameters.</returns>
        private static ProjectTaskInstance GetGenerateDocumentationTask(ProjectInstance project)
        {
            project.Targets.Should().ContainKey("GenerateDocumentation");

            return project.Targets["GenerateDocumentation"].Tasks
                .Single(task => task.Name == typeof(GenerateDocumentationTask).FullName);
        }

        /// <summary>
        /// Gets the names of the task parameters that MSBuild can set.
        /// </summary>
        /// <returns>The public settable properties declared by <see cref="GenerateDocumentationTask"/>, excluding outputs.</returns>
        private static IEnumerable<string> GetSettableTaskParameters()
        {
            return typeof(GenerateDocumentationTask)
                .GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
                .Where(property => property.CanWrite && property.GetCustomAttribute<OutputAttribute>() is null)
                .Select(property => property.Name);
        }

        /// <summary>
        /// Gets the reclaimable per-user cache root the SDK should use for redirected <c>bin</c>/<c>obj</c>.
        /// </summary>
        /// <returns>
        /// <see cref="Path.GetTempPath"/> on Windows; otherwise <c>XDG_CACHE_HOME</c> or <c>~/.cache</c>.
        /// Matches <c>$(OS) == Windows_NT</c> in <c>Sdk.props</c>, not a <c>/tmp</c> path prefix.
        /// </returns>
        private static string GetExpectedUserCacheRoot()
        {
            if (OperatingSystem.IsWindows())
            {
                return Path.GetTempPath();
            }

            var xdgCacheHome = Environment.GetEnvironmentVariable("XDG_CACHE_HOME");
            return !string.IsNullOrWhiteSpace(xdgCacheHome)
                ? xdgCacheHome
                : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".cache");
        }

        /// <summary>
        /// Gets the per-user cache path the SDK should use for redirected <c>bin</c>/<c>obj</c>.
        /// </summary>
        /// <param name="solutionName">The solution name segment.</param>
        /// <param name="projectName">The project name segment.</param>
        /// <param name="leaf">The <c>obj</c> or <c>bin</c> leaf folder.</param>
        /// <returns>The full path without a trailing separator.</returns>
        private static string GetExpectedUserCachePath(string solutionName, string projectName, string leaf)
        {
            return NormalizePath(Path.Combine(GetExpectedUserCacheRoot(), "DotNetDocs", solutionName, projectName, leaf));
        }

        /// <summary>
        /// Gets a documentation root next to the test project, outside its folder.
        /// </summary>
        /// <returns>An absolute path with a trailing separator. Nothing is created there, because only evaluation reads it.</returns>
        private string GetSiblingDocumentationRoot()
        {
            return $"{NormalizePath(_testProjectPath)}_site{Path.DirectorySeparatorChar}";
        }

        /// <summary>
        /// Normalizes a path for comparison.
        /// </summary>
        /// <param name="path">The path to normalize.</param>
        /// <returns>The full path without a trailing separator.</returns>
        private static string NormalizePath(string path)
        {
            return Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        }

        /// <summary>
        /// Copies the SDK's props and targets from this repository into a staging folder next to the test project.
        /// </summary>
        /// <returns>The staging folder containing <c>Sdk.props</c> and <c>Sdk.targets</c>.</returns>
        /// <remarks>
        /// The NoTargets SDK is bundled into the package at pack time, so it isn't next to the source files. These tests check only
        /// this SDK's own wiring, so the NoTargets imports are replaced with empty projects.
        /// </remarks>
        private string StageSdk()
        {
            var sourcePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, projectPath, "..", "CloudNimble.DotNetDocs.Sdk", "Sdk"));
            File.Exists(Path.Combine(sourcePath, "Sdk.props")).Should().BeTrue($"the SDK files should be at '{sourcePath}'");

            var sdkPath = Path.Combine(_testProjectPath, ".sdk");
            Directory.CreateDirectory(Path.Combine(sdkPath, "NoTargets"));
            File.Copy(Path.Combine(sourcePath, "Sdk.props"), Path.Combine(sdkPath, "Sdk.props"));
            File.Copy(Path.Combine(sourcePath, "Sdk.targets"), Path.Combine(sdkPath, "Sdk.targets"));
            File.WriteAllText(Path.Combine(sdkPath, "NoTargets", "Sdk.props"), "<Project />");
            File.WriteAllText(Path.Combine(sdkPath, "NoTargets", "Sdk.targets"), "<Project />");

            return sdkPath;
        }

        /// <summary>
        /// Writes and evaluates a <c>.docsproj</c> that imports the SDK files from this repository.
        /// </summary>
        /// <param name="propertyXml">Property elements to set in the project body, between the SDK imports.</param>
        /// <param name="globalProperties">Global properties to evaluate with, such as the <c>SolutionPath</c> a solution build sets.</param>
        /// <param name="itemXml">Optional item groups between the SDK imports, such as explicit <c>ProjectReference</c>s.</param>
        /// <returns>The evaluated project instance.</returns>
        private ProjectInstance LoadDocsProject(string propertyXml, IDictionary<string, string>? globalProperties = null, string itemXml = "")
        {
            var sdkPath = StageSdk();

            var projectFile = Path.Combine(_testProjectPath, "Test.docsproj");
            File.WriteAllText(projectFile, $"""
                <Project>
                    <Import Project="{Path.Combine(sdkPath, "Sdk.props")}" />
                    <PropertyGroup>
                        {propertyXml}
                    </PropertyGroup>
                    {itemXml}
                    <Import Project="{Path.Combine(sdkPath, "Sdk.targets")}" />
                </Project>
                """);

            // MSBuild copies environment variables into the property bag. GitHub Actions sets CI=true, which would
            // skip the cache redirect unless a test opts in with an explicit CI global property.
            var properties = globalProperties is null
                ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
                : new Dictionary<string, string>(globalProperties, StringComparer.OrdinalIgnoreCase);
            if (!properties.ContainsKey("CI"))
            {
                properties["CI"] = string.Empty;
            }

            return new Project(projectFile, properties, null, _projectCollection).CreateProjectInstance();
        }

        #endregion

    }

}
