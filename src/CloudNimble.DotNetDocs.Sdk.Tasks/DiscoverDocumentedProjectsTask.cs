using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text.Json;
using CloudNimble.EasyAF.Core;
using Microsoft.Build.Construction;
using Microsoft.Build.Evaluation;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;

namespace CloudNimble.DotNetDocs.Sdk.Tasks
{

    /// <summary>
    /// MSBuild task that discovers which projects in a solution should be documented based on their MSBuild properties.
    /// </summary>
    /// <remarks>
    /// Candidates come from <see cref="Microsoft.Build.Construction.SolutionFile.Parse"/> (<c>.sln</c>, <c>.slnx</c>,
    /// and <c>.slnf</c>), not from a recursive disk glob. Explicit <c>ProjectReference</c> items skip this task entirely
    /// in <c>Sdk.targets</c>. When no solution file is available, the documented set is empty.
    /// </remarks>
    public class DiscoverDocumentedProjectsTask : Task
    {

        #region Fields

        /// <summary>
        /// Project extensions that never produce a documentable assembly, even when listed in a solution.
        /// </summary>
        /// <remarks>
        /// Language-specific SDK projects (<c>.csproj</c>, <c>.vbproj</c>, <c>.fsproj</c>, <c>.gsproj</c>, and others
        /// layered on <c>Microsoft.NET.Sdk</c>) are included. Do not allowlist languages: the .NET SDK lets packages
        /// set <c>LanguageTargets</c> for additional project extensions.
        /// </remarks>
        private static readonly HashSet<string> NonDocumentableProjectExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".docsproj",
            ".shproj"
        };

        /// <summary>
        /// Matches <c>SolutionFile</c>'s path comparer: ordinal on Linux, ordinal-ignore-case elsewhere.
        /// </summary>
        /// <remarks>
        /// From <c>dotnet/msbuild</c> <c>src/Build/Construction/Solution/SolutionFile.cs</c>.
        /// </remarks>
        private static readonly StringComparer SolutionPathComparer = RuntimeInformation.IsOSPlatform(OSPlatform.Linux)
            ? StringComparer.Ordinal
            : StringComparer.OrdinalIgnoreCase;

        internal Dictionary<string, bool> _propertiesToEvaluate = new()
        {
            { "IsTestProject", false }, // Exclude test projects
            { "IsPackable", true }, // Include only packable projects (default is true)
            { "ExcludeFromDocumentation", false } // Exclude projects explicitly marked to be excluded
        };

        #endregion

        #region Properties

        /// <summary>
        /// Gets or sets the configuration to use when evaluating projects.
        /// </summary>
        public string Configuration { get; set; } = "Release";

        /// <summary>
        /// Gets or sets the discovered projects that should be documented.
        /// </summary>
        [Output]
        public ITaskItem[] DocumentedProjects { get; set; } = [];

        /// <summary>
        /// Gets or sets the exclude patterns for projects that should not be documented.
        /// </summary>
        public string[]? ExcludePatterns { get; set; }

        /// <summary>
        /// Gets or sets the directory of the <c>.docsproj</c>, used to locate a nearby solution when
        /// <see cref="SolutionPath"/> is unset.
        /// </summary>
        public string ProjectDirectory { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the solution file to parse (<c>.sln</c>, <c>.slnx</c>, or <c>.slnf</c>).
        /// </summary>
        /// <remarks>
        /// MSBuild sets <c>$(SolutionPath)</c> during a solution build. Isolated <c>dotnet build</c> of a
        /// <c>.docsproj</c> leaves it empty or <c>*Undefined*</c>; the task then calls <see cref="FindSolutionFile"/>.
        /// </remarks>
        public string SolutionPath { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the target framework to use when evaluating projects.
        /// </summary>
        public string TargetFramework { get; set; } = "net10.0";

        #endregion

        #region Public Methods

        /// <summary>
        /// Executes the task to discover documented projects.
        /// </summary>
        /// <returns>true if the task executed successfully; otherwise, false.</returns>
        public override bool Execute()
        {
            try
            {
                var resolvedSolutionPath = ResolveSolutionPath();
                if (resolvedSolutionPath is null)
                {
                    Log.LogMessage(MessageImportance.High, "🔍 No solution file found; documented project set is empty.");
                    DocumentedProjects = [];
                    return true;
                }

                Log.LogMessage(MessageImportance.High, $"🔍 Discovering documented projects from {resolvedSolutionPath}...");

                var documentedProjects = new List<ITaskItem>();
                var projectFiles = GetProjectsFromSolution(resolvedSolutionPath);
                var projectCollection = new ProjectCollection();
                var globalProperties = new Dictionary<string, string>
                {
                    { "Configuration", Configuration }
                };

                foreach (var projectFile in projectFiles)
                {
                    var projectName = Path.GetFileNameWithoutExtension(projectFile);

                    if (!ShouldIncludeProject(projectFile, ExcludePatterns))
                    {
                        Log.LogMessage(MessageImportance.Low, $"   ⏭️ Skipping project {projectName} due to ExcludePatterns");
                        continue;
                    }

                    try
                    {
                        var project = new Project(projectFile, globalProperties, null, projectCollection);

                        try
                        {
                            if (!ShouldDocumentProject(project))
                            {
                                foreach (var prop in _propertiesToEvaluate)
                                {
                                    var propValue = project.GetPropertyValue(prop.Key);
                                    if (string.Equals(propValue, "true", StringComparison.OrdinalIgnoreCase) != prop.Value)
                                    {
                                        Log.LogMessage(MessageImportance.Low, $"   ⏭️ Skipping project {projectName} due to property {prop.Key}={propValue}");
                                        break;
                                    }
                                }

                                continue;
                            }

                            documentedProjects.Add(CreateProjectTaskItem(project, projectFile));
                            Log.LogMessage(MessageImportance.High, $"   ✅ Found packable project: {projectName}");
                        }
                        finally
                        {
                            projectCollection.UnloadProject(project);
                        }
                    }
                    catch (Exception ex)
                    {
                        Log.LogWarning($"Could not evaluate project {projectFile}: {ex.Message}");
                    }
                }

                projectCollection.UnloadAllProjects();

                DocumentedProjects = [.. documentedProjects];
                Log.LogMessage(MessageImportance.High, $"📊 Found {DocumentedProjects.Length} documented projects");

                return true;
            }
            catch (Exception ex)
            {
                Log.LogError($"Failed to discover documented projects: {ex.Message}");
                return false;
            }
        }

        /// <summary>
        /// Locates a solution file next to the documentation project, then in its parent directory.
        /// </summary>
        /// <param name="projectDirectory">The <c>.docsproj</c> directory.</param>
        /// <returns>
        /// The full path to a <c>.slnx</c> if one exists in that search, otherwise a <c>.sln</c>, otherwise <see langword="null"/>.
        /// </returns>
        /// <exception cref="ArgumentException">Thrown when <paramref name="projectDirectory"/> is null or whitespace.</exception>
        /// <example>
        /// <code>
        /// var solution = DiscoverDocumentedProjectsTask.FindSolutionFile(@"D:\src\MyLib\docs");
        /// // Prefers D:\src\MyLib\docs\App.slnx, then D:\src\MyLib\docs\App.sln,
        /// // then the same names in D:\src\MyLib.
        /// </code>
        /// </example>
        /// <remarks>
        /// Does not recurse the tree and does not glob <c>*.csproj</c>. Matches <c>dotnet docs add</c>:
        /// <c>.slnx</c> then <c>.sln</c>, current directory then parent.
        /// </remarks>
        public static string? FindSolutionFile(string projectDirectory)
        {
            Ensure.ArgumentNotNullOrWhiteSpace(projectDirectory, nameof(projectDirectory));

            var directory = Path.GetFullPath(projectDirectory);
            var found = FindSolutionFileInDirectory(directory);
            if (found is not null)
            {
                return found;
            }

            var parent = Directory.GetParent(directory);
            return parent is null ? null : FindSolutionFileInDirectory(parent.FullName);
        }

        /// <summary>
        /// Returns the MSBuild project files listed in a solution, excluding folders, shared projects, web projects, and documentation projects.
        /// </summary>
        /// <param name="solutionPath">A <c>.sln</c>, <c>.slnx</c>, or <c>.slnf</c> path.</param>
        /// <returns>Full paths of documentable projects in the solution (or the solution filter's project list).</returns>
        /// <exception cref="ArgumentException">Thrown when <paramref name="solutionPath"/> is null or whitespace.</exception>
        /// <example>
        /// <code>
        /// var task = new DiscoverDocumentedProjectsTask();
        /// var projects = task.GetProjectsFromSolution(@"D:\src\MyLib\MyLib.slnx");
        /// </code>
        /// </example>
        /// <remarks>
        /// Uses <see cref="SolutionFile.Parse"/> from MSBuild 18, which reads <c>.sln</c>, <c>.slnx</c>, and <c>.slnf</c>.
        /// <c>ProjectShouldBuild</c> is internal, so <c>.slnf</c> filtering re-reads the public JSON schema
        /// (<c>solution.projects</c>) the same way <c>SolutionFile.ParseSolutionFilter</c> does.
        /// </remarks>
        public IReadOnlyList<string> GetProjectsFromSolution(string solutionPath)
        {
            Ensure.ArgumentNotNullOrWhiteSpace(solutionPath, nameof(solutionPath));

            var fullPath = Path.GetFullPath(solutionPath);
            var solution = SolutionFile.Parse(fullPath);
            var filter = TryGetSolutionFilterProjects(fullPath);

            var projects = new List<string>();
            foreach (var project in solution.ProjectsInOrder)
            {
                if (!IsDocumentableSolutionProject(project, filter))
                {
                    continue;
                }

                projects.Add(Path.GetFullPath(project.AbsolutePath));
            }

            return projects;
        }

        #endregion

        #region Internal Methods

        /// <summary>
        /// Creates a task item with metadata for a documented project.
        /// </summary>
        /// <param name="project">The MSBuild project.</param>
        /// <param name="projectFilePath">The project file path.</param>
        /// <returns>A task item with appropriate metadata.</returns>
        internal ITaskItem CreateProjectTaskItem(Project project, string projectFilePath)
        {
            Ensure.ArgumentNotNull(project, nameof(project));
            Ensure.ArgumentNotNullOrWhiteSpace(projectFilePath, nameof(projectFilePath));

            var projectName = Path.GetFileNameWithoutExtension(projectFilePath);
            var item = new TaskItem(projectFilePath);

            var assemblyName = project.GetPropertyValue("AssemblyName");
            if (string.IsNullOrEmpty(assemblyName))
            {
                assemblyName = projectName;
            }

            var targetFramework = GetProjectTargetFramework(project);

            item.SetMetadata("AssemblyName", assemblyName);
            item.SetMetadata("OutputPath", $"bin\\{Configuration}");
            item.SetMetadata("TargetFramework", targetFramework);
            item.SetMetadata("TargetPath", $"bin\\{Configuration}\\{targetFramework}\\{assemblyName}.dll");

            return item;
        }

        /// <summary>
        /// Gets the target framework for a project, handling both single and multi-targeted projects.
        /// </summary>
        /// <param name="project">The MSBuild project.</param>
        /// <returns>The target framework string.</returns>
        internal string GetProjectTargetFramework(Project project)
        {
            Ensure.ArgumentNotNull(project, nameof(project));

            var targetFramework = project.GetPropertyValue("TargetFramework");
            if (!string.IsNullOrEmpty(targetFramework))
            {
                return targetFramework;
            }

            var targetFrameworks = project.GetPropertyValue("TargetFrameworks");
            if (!string.IsNullOrEmpty(targetFrameworks))
            {
                return targetFrameworks.Split(';')[0].Trim();
            }

            return TargetFramework;
        }

        /// <summary>
        /// Evaluates if a project should be documented based on its properties.
        /// </summary>
        /// <param name="project">The MSBuild project to evaluate.</param>
        /// <returns>true if the project should be documented; otherwise, false.</returns>
        internal bool ShouldDocumentProject(Project project)
        {
            Ensure.ArgumentNotNull(project, nameof(project));

            foreach (var prop in _propertiesToEvaluate)
            {
                var propValue = project.GetPropertyValue(prop.Key);
                if (string.Equals(propValue, "true", StringComparison.OrdinalIgnoreCase) != prop.Value)
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Determines if a project file should be included based on exclude patterns.
        /// </summary>
        /// <param name="projectFilePath">The project file path.</param>
        /// <param name="excludePatterns">Patterns to exclude.</param>
        /// <returns>true if the project should be included; otherwise, false.</returns>
        internal bool ShouldIncludeProject(string projectFilePath, string[]? excludePatterns)
        {
            Ensure.ArgumentNotNullOrWhiteSpace(projectFilePath, nameof(projectFilePath));

            if (excludePatterns is null || excludePatterns.Length == 0)
            {
                return true;
            }

            var fileName = Path.GetFileNameWithoutExtension(projectFilePath);
            return !excludePatterns.Any(pattern =>
                fileName.Contains(pattern.Replace("*", ""), StringComparison.OrdinalIgnoreCase));
        }

        #endregion

        #region Private Methods

        /// <summary>
        /// Finds a <c>.slnx</c> then a <c>.sln</c> in a single directory, without recursing.
        /// </summary>
        /// <param name="directory">The directory to search.</param>
        /// <returns>The full path of the preferred solution file, or <see langword="null"/>.</returns>
        private static string? FindSolutionFileInDirectory(string directory)
        {
            if (!Directory.Exists(directory))
            {
                return null;
            }

            var slnx = Directory.GetFiles(directory, "*.slnx")
                .Where(path => string.Equals(Path.GetExtension(path), ".slnx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            if (slnx is not null)
            {
                return Path.GetFullPath(slnx);
            }

            var sln = Directory.GetFiles(directory, "*.sln")
                .Where(path => string.Equals(Path.GetExtension(path), ".sln", StringComparison.OrdinalIgnoreCase))
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .FirstOrDefault();
            return sln is null ? null : Path.GetFullPath(sln);
        }

        /// <summary>
        /// Returns whether a solution entry is an MSBuild project that should be considered for documentation.
        /// </summary>
        /// <param name="project">The parsed solution project.</param>
        /// <param name="filter">Relative paths from a <c>.slnf</c>, or <see langword="null"/> to include every listed project.</param>
        /// <returns>true if the project is a documentable MSBuild project in the filter.</returns>
        /// <remarks>
        /// MSBuild's <see cref="SolutionProjectType.KnownToBeMSBuildFormat"/> is a closed GUID list (C#, VB, F#, J#,
        /// and a few others). G# and other SDK-style languages often parse as <see cref="SolutionProjectType.Unknown"/>.
        /// Skip only types that cannot yield a managed assembly, then let <c>IsPackable</c> decide.
        /// </remarks>
        private static bool IsDocumentableSolutionProject(ProjectInSolution project, HashSet<string>? filter)
        {
            if (project.ProjectType is SolutionProjectType.SolutionFolder
                or SolutionProjectType.SharedProject
                or SolutionProjectType.WebProject
                or SolutionProjectType.WebDeploymentProject)
            {
                return false;
            }

            if (string.IsNullOrWhiteSpace(project.AbsolutePath)
                || NonDocumentableProjectExtensions.Contains(Path.GetExtension(project.AbsolutePath)))
            {
                return false;
            }

            if (filter is null)
            {
                return true;
            }

            return filter.Contains(NormalizePathSeparatorsToForwardSlash(project.RelativePath));
        }

        /// <summary>
        /// Replaces backslashes with forward slashes, matching MSBuild's
        /// <c>FileUtilities.NormalizePathSeparatorsToForwardSlash</c>.
        /// </summary>
        /// <param name="path">A solution-relative path.</param>
        /// <returns>The path with <c>/</c> separators.</returns>
        private static string NormalizePathSeparatorsToForwardSlash(string path)
        {
            return path.Replace('\\', '/');
        }

        /// <summary>
        /// Chooses <see cref="SolutionPath"/> when it is a real path, otherwise <see cref="FindSolutionFile"/>.
        /// </summary>
        /// <returns>An existing solution file path, or <see langword="null"/>.</returns>
        private string? ResolveSolutionPath()
        {
            if (!string.IsNullOrWhiteSpace(SolutionPath)
                && !string.Equals(SolutionPath, "*Undefined*", StringComparison.OrdinalIgnoreCase)
                && File.Exists(SolutionPath))
            {
                return Path.GetFullPath(SolutionPath);
            }

            if (string.IsNullOrWhiteSpace(ProjectDirectory))
            {
                return null;
            }

            var found = FindSolutionFile(ProjectDirectory);
            return found is not null && File.Exists(found) ? found : null;
        }

        /// <summary>
        /// Reads <c>solution.projects</c> from a <c>.slnf</c> using the same JSON options MSBuild uses.
        /// </summary>
        /// <param name="solutionPath">The full path that was passed to <see cref="SolutionFile.Parse"/>.</param>
        /// <returns>
        /// The filter set when <paramref name="solutionPath"/> is a <c>.slnf</c>; otherwise <see langword="null"/>.
        /// </returns>
        /// <remarks>
        /// From <c>dotnet/msbuild</c> <c>SolutionFile.ParseSolutionFilter</c>:
        /// <c>AllowTrailingCommas</c>, <c>CommentHandling.Skip</c>, and paths stored with forward slashes.
        /// <c>ProjectShouldBuild</c> is internal, so this task applies the same filter to <see cref="SolutionFile.ProjectsInOrder"/>.
        /// </remarks>
        private static HashSet<string>? TryGetSolutionFilterProjects(string solutionPath)
        {
            if (!string.Equals(Path.GetExtension(solutionPath), ".slnf", StringComparison.OrdinalIgnoreCase))
            {
                return null;
            }

            var options = new JsonDocumentOptions
            {
                AllowTrailingCommas = true,
                CommentHandling = JsonCommentHandling.Skip
            };

            using var document = JsonDocument.Parse(File.ReadAllText(solutionPath), options);
            var projects = document.RootElement.GetProperty("solution").GetProperty("projects");
            var filter = new HashSet<string>(SolutionPathComparer);
            foreach (var project in projects.EnumerateArray())
            {
                var relativePath = project.GetString();
                if (relativePath is null || string.IsNullOrWhiteSpace(relativePath))
                {
                    continue;
                }

                filter.Add(NormalizePathSeparatorsToForwardSlash(relativePath));
            }

            return filter;
        }

        #endregion

    }

}
