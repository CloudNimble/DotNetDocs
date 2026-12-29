using System;
using System.IO;
using System.Linq;
using CloudNimble.DotNetDocs.Sdk.Tasks;
using CloudNimble.DotNetDocs.Tests.Shared;
using FluentAssertions;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace CloudNimble.DotNetDocs.Tests.Sdk.Tasks
{

    /// <summary>
    /// Tests for <see cref="DiscoverDocumentedProjectsTask"/>: solution parsing, property filtering, and exclude patterns.
    /// </summary>
    [TestClass]
    public class DiscoverDocumentedProjectsTaskTests : DotNetDocsTestBase
    {

        #region Fields

        private DiscoverDocumentedProjectsTask _task = null!;
        private string _tempDirectory = null!;

        #endregion

        #region Test Lifecycle

        [TestInitialize]
        public void TestInitialize()
        {
            TestSetup();
            _task = new DiscoverDocumentedProjectsTask
            {
                BuildEngine = new TestBuildEngine()
            };

            _tempDirectory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString());
            Directory.CreateDirectory(_tempDirectory);
        }

        [TestCleanup]
        public void TestCleanup()
        {
            if (Directory.Exists(_tempDirectory))
            {
                Directory.Delete(_tempDirectory, true);
            }

            TestTearDown();
        }

        #endregion

        #region Solution Parsing Tests

        [TestMethod]
        public void GetProjectsFromSolution_WithSln_ReturnsProjectsListedInSolution()
        {
            var lib = WriteEvaluatableProject("Lib", isPackable: true);
            WriteEvaluatableProject("Orphan", isPackable: true);
            var solutionPath = WriteSln(("Lib", lib));

            var result = _task.GetProjectsFromSolution(solutionPath);

            result.Should().ContainSingle()
                .Which.Should().Be(Path.GetFullPath(lib));
        }

        [TestMethod]
        public void GetProjectsFromSolution_WithSlnx_ReturnsProjectsListedInSolution()
        {
            var lib = WriteEvaluatableProject("Lib", isPackable: true);
            WriteEvaluatableProject("Orphan", isPackable: true);
            var solutionPath = WriteSlnx(("Lib", lib));

            var result = _task.GetProjectsFromSolution(solutionPath);

            result.Should().ContainSingle()
                .Which.Should().Be(Path.GetFullPath(lib));
        }

        [TestMethod]
        public void GetProjectsFromSolution_DoesNotReturnProjectsOnDiskThatAreNotInTheSolution()
        {
            var lib = WriteEvaluatableProject("Lib", isPackable: true);
            var nestedDir = Path.Combine(_tempDirectory, "nested");
            Directory.CreateDirectory(nestedDir);
            File.WriteAllText(Path.Combine(nestedDir, "Planted.csproj"), MinimalProjectXml(isPackable: true));
            var solutionPath = WriteSln(("Lib", lib));

            var result = _task.GetProjectsFromSolution(solutionPath);

            result.Should().ContainSingle()
                .Which.Should().Be(Path.GetFullPath(lib));
        }

        [TestMethod]
        public void GetProjectsFromSolution_SkipsDocsprojAndSharedProjects()
        {
            var lib = WriteEvaluatableProject("Lib", isPackable: true);
            var docs = Path.Combine(_tempDirectory, "Site.docsproj");
            File.WriteAllText(docs, "<Project />");
            var shared = Path.Combine(_tempDirectory, "Shared.shproj");
            File.WriteAllText(shared, "<Project />");
            var solutionPath = WriteSln(("Lib", lib), ("Site", docs), ("Shared", shared));

            var result = _task.GetProjectsFromSolution(solutionPath);

            result.Should().ContainSingle()
                .Which.Should().Be(Path.GetFullPath(lib));
        }

        [TestMethod]
        public void GetProjectsFromSolution_IncludesGsprojAndOtherMsBuildLanguages()
        {
            var csharp = WriteEvaluatableProject("Lib", isPackable: true);
            var gsharp = WriteEvaluatableProject("Lib.GSharp", isPackable: true, extension: ".gsproj");
            var solutionPath = WriteSln(("Lib", csharp), ("Lib.GSharp", gsharp));

            var result = _task.GetProjectsFromSolution(solutionPath);

            result.Should().BeEquivalentTo(Path.GetFullPath(csharp), Path.GetFullPath(gsharp));
        }

        [TestMethod]
        public void GetProjectsFromSolution_WithSlnx_IncludesGsproj()
        {
            var gsharp = WriteEvaluatableProject("Lib.GSharp", isPackable: true, extension: ".gsproj");
            var relative = Path.GetRelativePath(_tempDirectory, gsharp).Replace('\\', '/');
            var solutionPath = Path.Combine(_tempDirectory, "App.slnx");
            File.WriteAllText(solutionPath, $"""
                <Solution>
                  <Project Path="{relative}" Type="C#" />
                </Solution>
                """);

            var result = _task.GetProjectsFromSolution(solutionPath);

            result.Should().ContainSingle()
                .Which.Should().Be(Path.GetFullPath(gsharp));
        }

        [TestMethod]
        public void GetProjectsFromSolution_WithSlnf_ReturnsOnlyProjectsInTheFilter()
        {
            var lib = WriteEvaluatableProject("Lib", isPackable: true);
            var extra = WriteEvaluatableProject("Extra", isPackable: true);
            var slnPath = WriteSln(("Lib", lib), ("Extra", extra));
            var slnfPath = Path.Combine(_tempDirectory, "Filter.slnf");
            var libRelative = Path.GetRelativePath(_tempDirectory, lib).Replace('\\', '/');
            File.WriteAllText(slnfPath, $$"""
                {
                  "solution": {
                    "path": "{{Path.GetFileName(slnPath)}}",
                    "projects": [ "{{libRelative}}" ]
                  }
                }
                """);

            var result = _task.GetProjectsFromSolution(slnfPath);

            result.Should().ContainSingle()
                .Which.Should().Be(Path.GetFullPath(lib));
        }

        [TestMethod]
        public void FindSolutionFile_PrefersSlnxInProjectDirectory()
        {
            File.WriteAllText(Path.Combine(_tempDirectory, "App.sln"), "Microsoft Visual Studio Solution File, Format Version 12.00\r\n");
            var slnx = Path.Combine(_tempDirectory, "App.slnx");
            File.WriteAllText(slnx, "<Solution></Solution>");

            var result = DiscoverDocumentedProjectsTask.FindSolutionFile(_tempDirectory);

            result.Should().Be(Path.GetFullPath(slnx));
        }

        [TestMethod]
        public void FindSolutionFile_LooksInParentWhenProjectDirectoryHasNone()
        {
            var slnx = Path.Combine(_tempDirectory, "App.slnx");
            File.WriteAllText(slnx, "<Solution></Solution>");
            var projectDir = Path.Combine(_tempDirectory, "docs");
            Directory.CreateDirectory(projectDir);

            var result = DiscoverDocumentedProjectsTask.FindSolutionFile(projectDir);

            result.Should().Be(Path.GetFullPath(slnx));
        }

        [TestMethod]
        public void FindSolutionFile_ReturnsNullWhenNoSolutionExists()
        {
            DiscoverDocumentedProjectsTask.FindSolutionFile(_tempDirectory).Should().BeNull();
        }

        [TestMethod]
        public void Execute_WithNoSolutionPathAndNoNearbySolution_ReturnsEmpty()
        {
            _task.ProjectDirectory = _tempDirectory;

            _task.Execute().Should().BeTrue();
            _task.DocumentedProjects.Should().BeEmpty();
        }

        [TestMethod]
        public void Execute_WithSolution_DoesNotIncludeOffSolutionProjects()
        {
            var lib = WriteEvaluatableProject("Lib", isPackable: true);
            WriteEvaluatableProject("Orphan", isPackable: true);
            _task.SolutionPath = WriteSln(("Lib", lib));

            _task.Execute().Should().BeTrue();

            _task.DocumentedProjects.Should().ContainSingle()
                .Which.ItemSpec.Should().Be(Path.GetFullPath(lib));
        }

        [TestMethod]
        public void Execute_StampsAssemblyNameAndTargetFrameworkOnDocumentedProjects()
        {
            var lib = WriteEvaluatableProject("Lib", isPackable: true);
            _task.SolutionPath = WriteSln(("Lib", lib));

            _task.Execute().Should().BeTrue();

            var item = _task.DocumentedProjects.Should().ContainSingle().Subject;
            item.GetMetadata("AssemblyName").Should().Be("Lib");
            item.GetMetadata("TargetFramework").Should().Be("net10.0");
        }

        [TestMethod]
        public void Execute_SkipsNonPackableAndTestAndExcludedProjects()
        {
            var lib = WriteEvaluatableProject("Lib", isPackable: true);
            var tests = WriteEvaluatableProject("Lib.Tests", isPackable: true, isTestProject: true);
            var tools = WriteEvaluatableProject("Tools", isPackable: false);
            var skipped = WriteEvaluatableProject("Skipped", isPackable: true, excludeFromDocumentation: true);
            _task.SolutionPath = WriteSln(
                ("Lib", lib),
                ("Lib.Tests", tests),
                ("Tools", tools),
                ("Skipped", skipped));

            _task.Execute().Should().BeTrue();

            _task.DocumentedProjects.Should().ContainSingle()
                .Which.ItemSpec.Should().Be(Path.GetFullPath(lib));
        }

        [TestMethod]
        public void Execute_AppliesExcludePatternsToSolutionProjects()
        {
            var lib = WriteEvaluatableProject("Lib", isPackable: true);
            var sdk = WriteEvaluatableProject("Lib.Sdk", isPackable: true);
            _task.SolutionPath = WriteSln(("Lib", lib), ("Lib.Sdk", sdk));
            _task.ExcludePatterns = ["Sdk"];

            _task.Execute().Should().BeTrue();

            _task.DocumentedProjects.Should().ContainSingle()
                .Which.ItemSpec.Should().Be(Path.GetFullPath(lib));
        }

        [TestMethod]
        public void GetProjectsFromSolution_WithNullSolutionPath_ThrowsArgumentException()
        {
            var action = () => _task.GetProjectsFromSolution(null!);

            action.Should().Throw<ArgumentException>();
        }

        [TestMethod]
        public void GetProjectsFromSolution_WithWhitespaceSolutionPath_ThrowsArgumentException()
        {
            var action = () => _task.GetProjectsFromSolution("   ");

            action.Should().Throw<ArgumentException>();
        }

        [TestMethod]
        public void FindSolutionFile_WithNullProjectDirectory_ThrowsArgumentException()
        {
            var action = () => DiscoverDocumentedProjectsTask.FindSolutionFile(null!);

            action.Should().Throw<ArgumentException>();
        }

        #endregion

        #region Project Filtering Tests

        [TestMethod]
        public void ShouldIncludeProject_WithNoExcludePatterns_ReturnsTrue()
        {
            var projectPath = Path.Combine(_tempDirectory, "TestProject.csproj");

            _task.ShouldIncludeProject(projectPath, null).Should().BeTrue();
        }

        [TestMethod]
        public void ShouldIncludeProject_WithNonMatchingPatterns_ReturnsTrue()
        {
            var projectPath = Path.Combine(_tempDirectory, "MyProject.csproj");

            _task.ShouldIncludeProject(projectPath, ["Tests", "Samples"]).Should().BeTrue();
        }

        [TestMethod]
        public void ShouldIncludeProject_WithMatchingPattern_ReturnsFalse()
        {
            var projectPath = Path.Combine(_tempDirectory, "MyProject.Tests.csproj");

            _task.ShouldIncludeProject(projectPath, ["Tests", "Samples"]).Should().BeFalse();
        }

        [TestMethod]
        public void ShouldIncludeProject_WithCaseInsensitiveMatch_ReturnsFalse()
        {
            var projectPath = Path.Combine(_tempDirectory, "MyProject.TESTS.csproj");

            _task.ShouldIncludeProject(projectPath, ["tests"]).Should().BeFalse();
        }

        [TestMethod]
        public void ShouldIncludeProject_WithWildcardPattern_HandlesCorrectly()
        {
            var projectPath = Path.Combine(_tempDirectory, "MyProject.Tests.csproj");

            _task.ShouldIncludeProject(projectPath, ["*Tests*"]).Should().BeFalse();
        }

        [TestMethod]
        public void ShouldIncludeProject_WithNullProjectPath_ThrowsArgumentException()
        {
            var action = () => _task.ShouldIncludeProject(null!, null);

            action.Should().Throw<ArgumentException>();
        }

        [TestMethod]
        public void ShouldIncludeProject_WithWhitespaceProjectPath_ThrowsArgumentException()
        {
            var action = () => _task.ShouldIncludeProject("   ", null);

            action.Should().Throw<ArgumentException>();
        }

        #endregion

        #region Properties Tests

        [TestMethod]
        public void PropertiesToEvaluate_ContainsExpectedProperties()
        {
            _task._propertiesToEvaluate.Should().ContainKey("IsTestProject")
                .WhoseValue.Should().BeFalse();
            _task._propertiesToEvaluate.Should().ContainKey("IsPackable")
                .WhoseValue.Should().BeTrue();
            _task._propertiesToEvaluate.Should().ContainKey("ExcludeFromDocumentation")
                .WhoseValue.Should().BeFalse();
        }

        [TestMethod]
        public void TaskProperties_HaveCorrectDefaults()
        {
            _task.Configuration.Should().Be("Release");
            _task.TargetFramework.Should().Be("net10.0");
            _task.DocumentedProjects.Should().BeEmpty();
        }

        [TestMethod]
        public void TaskProperties_CanBeSet()
        {
            _task.SolutionPath = "C:\\Test\\App.slnx";
            _task.ProjectDirectory = "C:\\Test\\docs";
            _task.Configuration = "Debug";
            _task.TargetFramework = "net11.0";
            _task.ExcludePatterns = ["Tests"];

            _task.SolutionPath.Should().Be("C:\\Test\\App.slnx");
            _task.ProjectDirectory.Should().Be("C:\\Test\\docs");
            _task.Configuration.Should().Be("Debug");
            _task.TargetFramework.Should().Be("net11.0");
            _task.ExcludePatterns.Should().ContainSingle("Tests");
        }

        #endregion

        #region Private Methods

        private static string MinimalProjectXml(bool isPackable, bool isTestProject = false, bool excludeFromDocumentation = false)
        {
            return $"""
                <Project>
                    <PropertyGroup>
                        <IsPackable>{isPackable}</IsPackable>
                        <IsTestProject>{isTestProject}</IsTestProject>
                        <ExcludeFromDocumentation>{excludeFromDocumentation}</ExcludeFromDocumentation>
                        <AssemblyName>Lib</AssemblyName>
                        <TargetFramework>net10.0</TargetFramework>
                    </PropertyGroup>
                </Project>
                """;
        }

        private string WriteEvaluatableProject(string name, bool isPackable, bool isTestProject = false, bool excludeFromDocumentation = false, string extension = ".csproj")
        {
            var path = Path.Combine(_tempDirectory, $"{name}{extension}");
            File.WriteAllText(path, MinimalProjectXml(isPackable, isTestProject, excludeFromDocumentation));
            return path;
        }

        private string WriteSln(params (string Name, string Path)[] projects)
        {
            var builder = new System.Text.StringBuilder();
            builder.AppendLine("Microsoft Visual Studio Solution File, Format Version 12.00");
            foreach (var project in projects)
            {
                var relative = Path.GetRelativePath(_tempDirectory, project.Path);
                var guid = Guid.NewGuid().ToString("B").ToUpperInvariant();
                builder.AppendLine($"Project(\"{{FAE04EC0-301F-11D3-BF4B-00C04F79EFBC}}\") = \"{project.Name}\", \"{relative}\", \"{guid}\"");
                builder.AppendLine("EndProject");
            }

            var solutionPath = Path.Combine(_tempDirectory, "App.sln");
            File.WriteAllText(solutionPath, builder.ToString());
            return solutionPath;
        }

        private string WriteSlnx(params (string Name, string Path)[] projects)
        {
            var builder = new System.Text.StringBuilder();
            builder.AppendLine("<Solution>");
            foreach (var project in projects)
            {
                var relative = Path.GetRelativePath(_tempDirectory, project.Path).Replace('\\', '/');
                builder.AppendLine($"  <Project Path=\"{relative}\" />");
            }

            builder.AppendLine("</Solution>");
            var solutionPath = Path.Combine(_tempDirectory, "App.slnx");
            File.WriteAllText(solutionPath, builder.ToString());
            return solutionPath;
        }

        #endregion

    }

}
