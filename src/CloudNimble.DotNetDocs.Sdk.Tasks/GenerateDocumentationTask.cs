using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;



#if NET8_0_OR_GREATER
using System.Text.Json;
using System.Xml.Linq;
using CloudNimble.DotNetDocs.Core;
using CloudNimble.DotNetDocs.Core.Configuration;
using CloudNimble.DotNetDocs.Core.Renderers;
using CloudNimble.DotNetDocs.Mintlify;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Mintlify.Core;
using Mintlify.Core.Models;
using Mintlify.Core.Models.Integrations;
#endif

namespace CloudNimble.DotNetDocs.Sdk.Tasks
{

    /// <summary>
    /// MSBuild task that generates documentation using DocumentationManager directly within the MSBuild process.
    /// </summary>
    public class GenerateDocumentationTask : Task
    {

        #region Fields

        /// <summary>
        /// The warning code logged when docs.json navigation lists a page whose file was not found.
        /// </summary>
        /// <remarks>
        /// Projects can suppress it with <c>NoWarn</c> or promote it with <c>WarningsAsErrors</c>.
        /// </remarks>
        internal const string MissingNavigationPageWarningCode = "DOTNETDOCS001";

        /// <summary>
        /// The warning code logged when a MintlifyTemplate navigation element contains XML the parser does not recognize.
        /// </summary>
        /// <remarks>
        /// Unrecognized XML is left out of docs.json, so the warning names the element and, for misplaced groups,
        /// the canonical <c>&lt;Pages&gt;&lt;Groups&gt;</c> form. Projects can suppress it with <c>NoWarn</c> or
        /// promote it with <c>WarningsAsErrors</c>.
        /// </remarks>
        internal const string UnrecognizedNavigationElementWarningCode = "DOTNETDOCS002";

#if NET8_0_OR_GREATER
        private static readonly HashSet<string> AnchorChildElements = ["Color", "Directory", "Graphql", "Icon", "Mcp", "Pages", "Tabs", "Thumbnail"];

        private static readonly HashSet<string> DropdownChildElements = ["Anchors", "Color", "Directory", "Graphql", "Icon", "Mcp", "Pages", "Tabs", "Thumbnail"];

        private static readonly HashSet<string> GroupChildElements = ["Directory", "Graphql", "Group", "Groups", "Icon", "Mcp", "Pages", "Thumbnail"];

        private static readonly HashSet<string> NavigationChildElements = ["Anchors", "Directory", "Dropdowns", "Graphql", "Mcp", "Pages", "Products", "Tabs"];

        private static readonly HashSet<string> ProductChildElements = ["Directory", "Graphql", "Icon", "Mcp", "Pages", "Thumbnail"];

        private static readonly HashSet<string> TabChildElements = ["Directory", "Graphql", "Icon", "Mcp", "Pages", "Thumbnail"];
#endif

        #endregion

        #region Properties

        /// <summary>
        /// Gets or sets the assemblies to generate documentation for.
        /// </summary>
        [Required]
        public ITaskItem[] Assemblies { get; set; } = [];

        /// <summary>
        /// Gets or sets the output path for the generated documentation.
        /// </summary>
        [Required]
        public string OutputPath { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the API reference path relative to the output path.
        /// </summary>
        public string ApiReferencePath { get; set; } = "api-reference";

        /// <summary>
        /// Gets or sets the namespace mode for organizing documentation files.
        /// </summary>
        public string NamespaceMode { get; set; } = "Folder";

        /// <summary>
        /// Gets or sets the documentation type to generate.
        /// </summary>
        public string DocumentationType { get; set; } = "Mintlify";

        /// <summary>
        /// Gets or sets the conceptual content path.
        /// </summary>
        /// <value>
        /// A path relative to <see cref="OutputPath"/>, or an absolute path. When not set, <c>conceptual</c> is used.
        /// </value>
        /// <remarks>
        /// The SDK passes the <c>ConceptualPath</c> MSBuild property, which defaults to <c>conceptual</c> and can be overridden in the <c>.docsproj</c>.
        /// </remarks>
        public string? ConceptualPath { get; set; }

        /// <summary>
        /// Gets or sets the list of generated files (output).
        /// </summary>
        [Output]
        public ITaskItem[] GeneratedFiles { get; set; } = [];

        /// <summary>
        /// Gets or sets the navigation mode for Mintlify documentation.
        /// </summary>
        public string? MintlifyNavigationMode { get; set; }

        /// <summary>
        /// Gets or sets the unified group name for Mintlify documentation.
        /// </summary>
        public string? MintlifyUnifiedGroupName { get; set; }

        /// <summary>
        /// Gets or sets the path to an external docs.json template file.
        /// </summary>
        public string? DocsJsonTemplatePath { get; set; }

        /// <summary>
        /// Gets or sets the inline Mintlify template XML.
        /// </summary>
        public string? MintlifyTemplate { get; set; }

        /// <summary>
        /// Gets or sets the solution name for use as a default in templates.
        /// </summary>
        public string? SolutionName { get; set; }

        /// <summary>
        /// Gets or sets whether conceptual documentation features are enabled.
        /// </summary>
        public bool ConceptualDocsEnabled { get; set; } = true;

        /// <summary>
        /// Gets or sets whether to show placeholder content in the documentation.
        /// </summary>
        public bool ShowPlaceholders { get; set; } = true;

        /// <summary>
        /// Gets or sets the resolved documentation references to combine with this documentation project.
        /// </summary>
        public ITaskItem[]? ResolvedDocumentationReferences { get; set; }

        /// <summary>
        /// Gets or sets whether a MintlifyTemplate is defined (inline or file-based).
        /// </summary>
        /// <value>
        /// When true, always generate docs.json regardless of assemblies.
        /// The presence of a template is an explicit signal that the user wants documentation output.
        /// </value>
        public bool HasMintlifyTemplate { get; set; } = false;

        #endregion

        #region Public Methods

        /// <summary>
        /// Executes the task to generate documentation.
        /// </summary>
        /// <returns>true if the task executed successfully; otherwise, false.</returns>
        public override bool Execute()
        {
#if NET8_0_OR_GREATER
            try
            {
                Log.LogMessage(MessageImportance.High, $"🚀 Generating {DocumentationType} documentation...");
                // Validate DocumentationType (renderer type)
                var validRendererTypes = new[] { RendererType.Mintlify, RendererType.Markdown, RendererType.Json, RendererType.Yaml };
                if (!validRendererTypes.Contains(DocumentationType, StringComparer.OrdinalIgnoreCase))
                {
                    var validValues = string.Join(", ", validRendererTypes);
                    Log.LogError($"Invalid DocumentationType '{DocumentationType}'. Valid values are: {validValues}");
                    return false;
                }


                // Validate DocumentationReferences before building service container
                var documentationReferences = new List<DocumentationReference>();
                if (ResolvedDocumentationReferences is not null && ResolvedDocumentationReferences.Length > 0)
                {
                    Log.LogMessage(MessageImportance.Normal, $"   📚 Processing {ResolvedDocumentationReferences.Length} documentation reference(s)");

                    foreach (var item in ResolvedDocumentationReferences)
                    {
                        var name = item.GetMetadata("Name");
                        var docTypeString = item.GetMetadata("DocumentationType");

                        if (!Enum.TryParse<SupportedDocumentationType>(docTypeString, true, out var docType))
                        {
                            var validValues = string.Join(", ", Enum.GetNames<SupportedDocumentationType>());
                            Log.LogError($"Invalid DocumentationType '{docTypeString}' for reference '{item.GetMetadata("ProjectPath")}'. Valid values are: {validValues}");
                            return false;
                        }

                        var reference = new DocumentationReference
                        {
                            ProjectPath = item.GetMetadata("ProjectPath"),
                            DocumentationRoot = item.GetMetadata("DocumentationRoot"),
                            DestinationPath = item.GetMetadata("DestinationPath"),
                            IntegrationType = item.GetMetadata("IntegrationType"),
                            DocumentationType = docType,
                            NavigationFilePath = item.GetMetadata("NavigationFilePath"),
                            Name = !string.IsNullOrWhiteSpace(name) ? name : null
                        };

                        documentationReferences.Add(reference);
                        var displayName = !string.IsNullOrWhiteSpace(reference.Name) ? $"{reference.Name} ({Path.GetFileName(reference.ProjectPath)})" : Path.GetFileName(reference.ProjectPath);
                        Log.LogMessage(MessageImportance.Normal, $"      Added reference: {displayName} → {reference.DestinationPath}");
                    }
                }

                // Set up dependency injection
                var services = new ServiceCollection();

                // Configure the project context
                services.AddDotNetDocsCore(context =>
                {
                    context.DocumentationRootPath = OutputPath;
                    context.ApiReferencePath = ApiReferencePath;
                    // ProjectContext.GetFullConceptualPath resolves a relative path against DocumentationRootPath (OutputPath) and keeps absolute paths.
                    context.ConceptualPath = string.IsNullOrWhiteSpace(ConceptualPath) ? "conceptual" : ConceptualPath;
                    context.FileNamingOptions.NamespaceMode = Enum.TryParse<NamespaceMode>(NamespaceMode, true, out var mode) ? mode : Core.Configuration.NamespaceMode.Folder;
                    context.ConceptualDocsEnabled = ConceptualDocsEnabled;
                    context.ShowPlaceholders = ShowPlaceholders;
                    context.HasMintlifyTemplate = HasMintlifyTemplate;

                    // Add the validated documentation references
                    foreach (var reference in documentationReferences)
                    {
                        context.DocumentationReferences.Add(reference);
                    }

                    // NamespaceFileMode will be set via the NamespaceMode property
                    // This is handled internally by the Core library
                });

                // Add the appropriate renderer based on documentation type
                switch (DocumentationType)
                {
                    case var _ when DocumentationType.Equals(RendererType.Mintlify, StringComparison.OrdinalIgnoreCase):
                        services.AddMintlifyServices(options =>
                        {
                            options.GenerateDocsJson = true;
                            options.GenerateNamespaceIndex = true;
                            options.IncludeIcons = true;

                            // Parse navigation mode from property (legacy support)
                            if (!string.IsNullOrWhiteSpace(MintlifyNavigationMode))
                            {
                                if (Enum.TryParse<NavigationMode>(MintlifyNavigationMode, true, out var navMode))
                                {
                                    options.Navigation.Mode = navMode;
                                    Log.LogMessage(MessageImportance.Normal, $"   Using navigation mode: {navMode}");
                                }
                                else
                                {
                                    Log.LogWarning($"Invalid MintlifyNavigationMode value: {MintlifyNavigationMode}. Using default.");
                                }
                            }

                            // Set unified group name
                            if (!string.IsNullOrWhiteSpace(MintlifyUnifiedGroupName))
                            {
                                options.UnifiedGroupName = MintlifyUnifiedGroupName;
                                Log.LogMessage(MessageImportance.Normal, $"   Using unified group name: {MintlifyUnifiedGroupName}");
                            }

                            // Load template from XML or file
                            DocsJsonConfig? template = null;
                            DocsNavigationConfig? docsNavConfig = null;

                            // First try inline XML template
                            if (!string.IsNullOrWhiteSpace(MintlifyTemplate))
                            {
                                var (parsedTemplate, parsedNavConfig) = ParseMintlifyTemplate(MintlifyTemplate);
                                template = parsedTemplate;
                                docsNavConfig = parsedNavConfig;
                                if (template is not null)
                                {
                                    Log.LogMessage(MessageImportance.Normal, "   Loaded Mintlify template from inline XML");
                                }
                            }
                            // Fall back to external file
                            else if (!string.IsNullOrWhiteSpace(DocsJsonTemplatePath) && File.Exists(DocsJsonTemplatePath))
                            {
                                try
                                {
                                    var json = File.ReadAllText(DocsJsonTemplatePath);
                                    template = JsonSerializer.Deserialize<DocsJsonConfig>(json, MintlifyConstants.JsonSerializerOptions);
                                    Log.LogMessage(MessageImportance.Normal, $"   Loaded Mintlify template from: {DocsJsonTemplatePath}");
                                }
                                catch (Exception ex)
                                {
                                    Log.LogWarning($"Failed to load Mintlify template from {DocsJsonTemplatePath}: {ex.Message}");
                                }
                            }

                            // If no template was provided, create a default with solution name
                            if (template is null && !string.IsNullOrWhiteSpace(SolutionName))
                            {
                                template = new DocsJsonConfig
                                {
                                    Name = SolutionName,
                                    Theme = "mint",
                                    Colors = new ColorsConfig { Primary = "#0D9373" }
                                };
                                Log.LogMessage(MessageImportance.Normal, $"   Using default template with solution name: {SolutionName}");
                            }
                            
                            if (template is not null)
                            {
                                options.Template = template;
                            }

                            // Apply DocsNavigationConfig if parsed from template
                            if (docsNavConfig is not null)
                            {
                                options.Navigation = docsNavConfig;
                                Log.LogMessage(MessageImportance.Normal, $"   Using navigation config: Mode={docsNavConfig.Mode}, Type={docsNavConfig.Type}");
                            }
                        });
                        break;
                    case var _ when DocumentationType.Equals(RendererType.Markdown, StringComparison.OrdinalIgnoreCase):
                        services.AddMarkdownRenderer();
                        break;
                    case var _ when DocumentationType.Equals(RendererType.Json, StringComparison.OrdinalIgnoreCase):
                        services.AddJsonRenderer();
                        break;
                    case var _ when DocumentationType.Equals(RendererType.Yaml, StringComparison.OrdinalIgnoreCase):
                        services.AddYamlRenderer();
                        break;
                    default:
                        // This should never happen due to validation above, but keeping for safety
                        var validValues = string.Join(", ", new[] { RendererType.Mintlify, RendererType.Markdown, RendererType.Json, RendererType.Yaml });
                        Log.LogError($"Unknown documentation type: {DocumentationType}. Valid values are: {validValues}");
                        return false;
                }

                var serviceProvider = services.BuildServiceProvider();
                var manager = serviceProvider.GetRequiredService<DocumentationManager>();

                // Check if we have DocumentationReferences
                var hasReferences = documentationReferences.Count > 0;

                // Collect all valid assembly paths, skipping malformed paths from empty MSBuild batching
                var assemblyPairs = new List<(string assemblyPath, string xmlPath)>();
                foreach (var assembly in Assemblies)
                {
                    var assemblyPath = assembly.ItemSpec;

                    if (!IsUsableAssemblyPath(assemblyPath))
                    {
                        Log.LogMessage(MessageImportance.Low, $"Skipping malformed assembly path: {assemblyPath}");
                        continue;
                    }

                    var xmlPath = Path.ChangeExtension(assemblyPath, ".xml");

                    if (!File.Exists(assemblyPath))
                    {
                        Log.LogWarning($"Assembly not found: {assemblyPath}");
                        continue;
                    }

                    Log.LogMessage(MessageImportance.High, $"   📖 Found {Path.GetFileName(assemblyPath)}");
                    assemblyPairs.Add((assemblyPath, xmlPath));
                }

                // Handle different scenarios based on what we have
                if (assemblyPairs.Count == 0)
                {
                    if (hasReferences)
                    {
                        Log.LogMessage(MessageImportance.High, "📚 Documentation-only mode: Processing DocumentationReferences without local assemblies");
                    }
                    else if (HasMintlifyTemplate)
                    {
                        Log.LogMessage(MessageImportance.High, "📄 Template mode: Generating docs.json from MintlifyTemplate without assemblies");
                    }
                    else
                    {
                        Log.LogMessage(MessageImportance.High, "No assemblies, documentation references, or template found. Nothing to process.");
                        return true;
                    }
                }

                // Process all assemblies together to properly merge navigation
                Log.LogMessage(MessageImportance.High, $"   📚 Processing {assemblyPairs.Count} assemblies together for merged output...");
                
                try
                {
                    manager.ProcessAsync(assemblyPairs).GetAwaiter().GetResult();
                }
                catch (Exception ex)
                {
                    Log.LogError($"Failed to process assemblies: {ex.Message}");
                    return false;
                }

                // Referenced documentation is copied during ProcessAsync, so every page file is in place by now
                if (DocumentationType.Equals(RendererType.Mintlify, StringComparison.OrdinalIgnoreCase)
                    && serviceProvider.GetService<DocsJsonManager>()?.Configuration is { } docsJsonConfig)
                {
                    var docsJsonPath = Path.Combine(OutputPath, "docs.json");
                    foreach (var missingPage in DocsJsonManager.FindMissingPages(docsJsonConfig, OutputPath))
                    {
                        Log.LogWarning(null, MissingNavigationPageWarningCode, null, docsJsonPath, 0, 0, 0, 0, DocsJsonManager.GetMissingPageMessage(missingPage));
                    }
                }

                // Collect statistics after processing
                var generatedFiles = new List<string>();

                if (DocumentationType.Equals(RendererType.Mintlify, StringComparison.OrdinalIgnoreCase))
                {
                    var mdFiles = Directory.GetFiles(OutputPath, "*.mdx", SearchOption.AllDirectories);
                    generatedFiles.AddRange(mdFiles);
                }
                else if (DocumentationType.Equals(RendererType.Markdown, StringComparison.OrdinalIgnoreCase))
                {
                    var mdFiles = Directory.GetFiles(OutputPath, "*.md", SearchOption.AllDirectories);
                    generatedFiles.AddRange(mdFiles);
                }
                else if (DocumentationType.Equals(RendererType.Json, StringComparison.OrdinalIgnoreCase))
                {
                    var jsonFiles = Directory.GetFiles(OutputPath, "*.json", SearchOption.AllDirectories);
                    generatedFiles.AddRange(jsonFiles);
                }
                else if (DocumentationType.Equals(RendererType.Yaml, StringComparison.OrdinalIgnoreCase))
                {
                    var yamlFiles = Directory.GetFiles(OutputPath, "*.yaml", SearchOption.AllDirectories);
                    generatedFiles.AddRange(yamlFiles);
                }

                // Log statistics
                Log.LogMessage(MessageImportance.High, "📊 Documentation Statistics:");
                Log.LogMessage(MessageImportance.High, $"   📄 Documentation type: {DocumentationType}");
                Log.LogMessage(MessageImportance.High, $"   📦 Assemblies processed: {assemblyPairs.Count}");
                
                if (generatedFiles.Count > 0)
                {
                    Log.LogMessage(MessageImportance.High, $"   📝 Files generated: {generatedFiles.Distinct().Count()}");
                }

                // Return generated files as output
                GeneratedFiles = [.. generatedFiles.Distinct().Select(f => new TaskItem(f))];

                return true;
            }
            catch (Exception ex)
            {
                Log.LogError($"Documentation generation failed: {ex.Message}");
                Log.LogMessage(MessageImportance.Low, ex.StackTrace);
                return false;
            }
#else
            // The net472 build loads only when the .NET tasks can't: on .NET Framework MSBuild before 18.0 (Visual Studio 2022 and
            // earlier), or on Visual Studio 2026 when global.json pins a .NET SDK older than 10. Visual Studio 2026 (MSBuild 18.0+)
            // otherwise runs the .NET tasks in the .NET TaskHost (see Sdk.targets).
            Log.LogWarning(
                "DotNetDocs skipped documentation generation because this build is running on the .NET Framework version of MSBuild, " +
                "which can't run the DotNetDocs .NET tasks. Upgrade to Visual Studio 2026 (MSBuild 18.0 or later) with the .NET 10 SDK " +
                "or later to generate documentation inside Visual Studio, or run 'dotnet build' from the command line.");
            return true;
#endif
        }

        #endregion

#if NET8_0_OR_GREATER
        #region Internal Methods

        /// <summary>
        /// Returns whether <paramref name="assemblyPath"/> is a real assembly path, not an empty MSBuild batch.
        /// </summary>
        /// <param name="assemblyPath">A candidate path from <c>@(AssemblyPaths)</c>.</param>
        /// <returns><see langword="true"/> when the path can be opened as an assembly.</returns>
        /// <remarks>
        /// Sdk.targets used to guess <c>bin\$(Configuration)\%(TargetFramework)\%(AssemblyName).dll</c> from
        /// ProjectReference items that have no TFM or AssemblyName metadata. That concatenates to
        /// <c>bin\Debug\\.dll</c>. Those paths must not be treated as assemblies or GenerateDocumentation
        /// rewrites docs.json from the MintlifyTemplate with no api-reference pages.
        /// </remarks>
        internal static bool IsUsableAssemblyPath(string? assemblyPath)
        {
            if (string.IsNullOrWhiteSpace(assemblyPath))
            {
                return false;
            }

            return !assemblyPath.EndsWith("\\.dll", StringComparison.OrdinalIgnoreCase)
                && !assemblyPath.EndsWith("/.dll", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Parses the Mintlify template from XML string.
        /// </summary>
        /// <param name="xmlTemplate">The XML template string.</param>
        /// <returns>A DocsJsonConfig instance, or null if parsing fails.</returns>
        internal (DocsJsonConfig? config, DocsNavigationConfig? navConfig) ParseMintlifyTemplate(string xmlTemplate)
        {
            try
            {
                var doc = XDocument.Parse($"<root>{xmlTemplate}</root>");
                var root = doc.Root;

                if (root is null)
                {
                    Log.LogWarning("Failed to parse MintlifyTemplate XML: root element is null");
                    return (null, null);
                }

                // Get the name with fallback to solution name
                var nameValue = root.Element(nameof(DocsJsonConfig.Name))?.Value;
                if (string.IsNullOrWhiteSpace(nameValue) && !string.IsNullOrWhiteSpace(SolutionName))
                {
                    nameValue = SolutionName;
                }

                var config = new DocsJsonConfig
                {
                    Name = nameValue ?? "API Documentation",
                    Description = root.Element(nameof(DocsJsonConfig.Description))?.Value,
                    Theme = root.Element(nameof(DocsJsonConfig.Theme))?.Value ?? "mint"
                };

                var publicElement = root.Element(nameof(DocsJsonConfig.Public));
                if (publicElement is not null && bool.TryParse(publicElement.Value.Trim(), out var isPublic))
                {
                    config.Public = isPublic;
                }

                var themeVersionElement = root.Element(nameof(DocsJsonConfig.ThemeVersion));
                if (themeVersionElement is not null && int.TryParse(themeVersionElement.Value.Trim(), out var themeVersion))
                {
                    config.ThemeVersion = themeVersion;
                }

                // Parse DocsNavigationConfig from Navigation element attributes and legacy elements
                var docsNavConfig = ParseDocsNavigationConfig(root);

                // Parse Colors
                var colorsElement = root.Element(nameof(DocsJsonConfig.Colors));
                if (colorsElement is not null)
                {
                    config.Colors = new ColorsConfig
                    {
                        Primary = colorsElement.Element(nameof(ColorsConfig.Primary))?.Value ?? "#000000",
                        Light = colorsElement.Element(nameof(ColorsConfig.Light))?.Value,
                        Dark = colorsElement.Element(nameof(ColorsConfig.Dark))?.Value
                    };
                }

                // Parse Logo
                var logoElement = root.Element(nameof(DocsJsonConfig.Logo));
                if (logoElement is not null)
                {
                    config.Logo = new LogoConfig
                    {
                        Light = logoElement.Element(nameof(LogoConfig.Light))?.Value,
                        Dark = logoElement.Element(nameof(LogoConfig.Dark))?.Value,
                        Href = logoElement.Element(nameof(LogoConfig.Href))?.Value
                    };
                }

                // Parse Favicon
                var faviconElement = root.Element(nameof(DocsJsonConfig.Favicon));
                if (faviconElement is not null)
                {
                    // Check if it has Light/Dark sub-elements
                    var lightFavicon = faviconElement.Element(nameof(FaviconConfig.Light))?.Value;
                    var darkFavicon = faviconElement.Element(nameof(FaviconConfig.Dark))?.Value;

                    if (lightFavicon is not null || darkFavicon is not null)
                    {
                        config.Favicon = new FaviconConfig
                        {
                            Light = lightFavicon,
                            Dark = darkFavicon
                        };
                    }
                    else if (!string.IsNullOrWhiteSpace(faviconElement.Value))
                    {
                        // Simple string format - both light and dark use same icon
                        config.Favicon = new FaviconConfig
                        {
                            Light = faviconElement.Value,
                            Dark = faviconElement.Value
                        };
                    }
                }

                // Parse Navigation structure
                var navigationElement = root.Element(nameof(DocsJsonConfig.Navigation));
                if (navigationElement is not null)
                {
                    config.Navigation = ParseNavigationConfig(navigationElement, docsNavConfig);
                }

                // Parse Styling
                var stylingElement = root.Element(nameof(DocsJsonConfig.Styling));
                if (stylingElement is not null)
                {
                    config.Styling = ParseStylingConfig(stylingElement);
                }

                // Parse Appearance
                var appearanceElement = root.Element(nameof(DocsJsonConfig.Appearance));
                if (appearanceElement is not null)
                {
                    config.Appearance = ParseAppearanceConfig(appearanceElement);
                }

                // Parse Integrations
                var integrationsElement = root.Element(nameof(DocsJsonConfig.Integrations));
                if (integrationsElement is not null)
                {
                    config.Integrations = ParseIntegrationsConfig(integrationsElement);
                }

                // Parse Interaction
                var interactionElement = root.Element(nameof(DocsJsonConfig.Interaction));
                if (interactionElement is not null)
                {
                    config.Interaction = ParseInteractionConfig(interactionElement);
                }

                // Parse Api
                var apiElement = root.Element(nameof(DocsJsonConfig.Api));
                if (apiElement is not null)
                {
                    config.Api = ParseApiConfig(apiElement);
                }

                // Parse Contextual
                var contextualElement = root.Element(nameof(DocsJsonConfig.Contextual));
                if (contextualElement is not null)
                {
                    config.Contextual = ParseContextualConfig(contextualElement);
                }

                // Parse Fonts
                var fontsElement = root.Element(nameof(DocsJsonConfig.Fonts));
                if (fontsElement is not null)
                {
                    config.Fonts = ParseFontsConfig(fontsElement);
                }

                // Parse Thumbnails
                var thumbnailsElement = root.Element(nameof(DocsJsonConfig.Thumbnails));
                if (thumbnailsElement is not null)
                {
                    config.Thumbnails = ParseThumbnailsConfig(thumbnailsElement);
                }

                // Parse Metadata
                var metadataElement = root.Element(nameof(DocsJsonConfig.Metadata));
                if (metadataElement is not null)
                {
                    config.Metadata = ParseMetadataConfig(metadataElement);
                }

                // Parse Errors
                var errorsElement = root.Element(nameof(DocsJsonConfig.Errors));
                if (errorsElement is not null)
                {
                    config.Errors = ParseErrorsConfig(errorsElement);
                }

                var bannerElement = root.Element(nameof(DocsJsonConfig.Banner));
                if (bannerElement is not null)
                {
                    config.Banner = ParseBannerConfig(bannerElement);
                }

                var seoElement = root.Element(nameof(DocsJsonConfig.Seo));
                if (seoElement is not null)
                {
                    config.Seo = ParseSeoConfig(seoElement);
                }

                var markdownElement = root.Element(nameof(DocsJsonConfig.Markdown));
                if (markdownElement is not null)
                {
                    config.Markdown = ParseMarkdownConfig(markdownElement);
                }

                var packagesElement = root.Element(nameof(DocsJsonConfig.Packages));
                if (packagesElement is not null)
                {
                    config.Packages = ParsePackagesConfig(packagesElement);
                }

                var variablesElement = root.Element(nameof(DocsJsonConfig.Variables));
                if (variablesElement is not null)
                {
                    config.Variables = ParseNamedValues(variablesElement, "Variable");
                }

                return (config, docsNavConfig);
            }
            catch (Exception ex)
            {
                Log.LogWarning($"Failed to parse MintlifyTemplate XML: {ex.Message}");
                return (null, null);
            }
        }

        /// <summary>
        /// Parses the DocsNavigationConfig from the root element.
        /// Supports both new attribute-based format and legacy element-based format.
        /// </summary>
        /// <param name="root">The root XML element.</param>
        /// <returns>A DocsNavigationConfig instance.</returns>
        internal DocsNavigationConfig ParseDocsNavigationConfig(XElement root)
        {
            var navConfig = new DocsNavigationConfig();
            var navigationElement = root.Element(nameof(DocsJsonConfig.Navigation));

            // Try new attribute-based format first
            if (navigationElement is not null)
            {
                // Parse Mode attribute
                var modeAttr = navigationElement.Attribute("Mode")?.Value;
                if (!string.IsNullOrWhiteSpace(modeAttr))
                {
                    if (Enum.TryParse<NavigationMode>(modeAttr, true, out var mode))
                    {
                        navConfig.Mode = mode;
                    }
                }

                // Parse Type attribute
                var typeAttr = navigationElement.Attribute("Type")?.Value;
                if (!string.IsNullOrWhiteSpace(typeAttr))
                {
                    if (Enum.TryParse<NavigationType>(typeAttr, true, out var type))
                    {
                        navConfig.Type = type;
                    }
                }

                // Parse Name attribute
                var nameAttr = navigationElement.Attribute("Name")?.Value;
                if (!string.IsNullOrWhiteSpace(nameAttr))
                {
                    navConfig.Name = nameAttr;
                }
            }

            // Fall back to legacy element-based format for backward compatibility
            if (navigationElement is null || (navigationElement.Attribute("Mode") is null &&
                                              navigationElement.Attribute("Type") is null &&
                                              navigationElement.Attribute("Name") is null))
            {
                // Try NavigationType legacy element
                var navTypeElement = root.Element("NavigationType");
                if (navTypeElement is not null && !string.IsNullOrWhiteSpace(navTypeElement.Value))
                {
                    if (Enum.TryParse<NavigationType>(navTypeElement.Value, true, out var type))
                    {
                        navConfig.Type = type;
                    }
                }

                // Try NavigationName legacy element
                var navNameElement = root.Element("NavigationName");
                if (navNameElement is not null && !string.IsNullOrWhiteSpace(navNameElement.Value))
                {
                    navConfig.Name = navNameElement.Value;
                }

                // Note: NavigationMode was previously handled separately via MintlifyNavigationMode property,
                // so we don't need a legacy element for it here
            }

            return navConfig;
        }

        /// <summary>
        /// Parses the Navigation element from the MintlifyTemplate XML.
        /// </summary>
        /// <param name="navigationElement">The navigation XML element.</param>
        /// <returns>A NavigationConfig instance.</returns>
        internal NavigationConfig ParseNavigationConfig(XElement navigationElement)
        {
            return ParseNavigationConfig(navigationElement, null);
        }

        /// <summary>
        /// Parses the Navigation element from the MintlifyTemplate XML.
        /// </summary>
        /// <param name="navigationElement">The navigation XML element.</param>
        /// <param name="docsNavConfig">
        /// Optional DotNetDocs navigation metadata. When provided, tabs with
        /// <c>Position="End"</c> are stored on <see cref="DocsNavigationConfig.TrailingTabs"/>
        /// instead of <see cref="NavigationConfig.Tabs"/>.
        /// </param>
        /// <returns>A NavigationConfig instance.</returns>
        internal NavigationConfig ParseNavigationConfig(XElement navigationElement, DocsNavigationConfig? docsNavConfig)
        {
            var navConfig = new NavigationConfig
            {
                Graphql = ParseSpecRefConfig(navigationElement, nameof(NavigationConfig.Graphql)),
                Mcp = ParseSpecRefConfig(navigationElement, nameof(NavigationConfig.Mcp)),
                Directory = NullIfWhiteSpace(navigationElement.Attribute("Directory")?.Value)
                    ?? NullIfWhiteSpace(navigationElement.Element("Directory")?.Value)
            };
            WarnOnUnrecognizedChildren(navigationElement, NavigationChildElements);

            // Parse Tabs
            var tabsElement = navigationElement.Element("Tabs");
            if (tabsElement is not null)
            {
                navConfig.Tabs = [];
                foreach (var tabElement in GetCollectionItems(tabsElement, "Tab"))
                {
                    var tab = ParseTabConfig(tabElement);
                    if (tab is null)
                    {
                        continue;
                    }

                    var position = ParseTabPosition(tabElement, tab.Tab);
                    if (position == NavigationPosition.End && docsNavConfig is not null)
                    {
                        docsNavConfig.TrailingTabs.Add(tab);
                    }
                    else
                    {
                        navConfig.Tabs.Add(tab);
                    }
                }
            }

            // Parse Anchors
            var anchorsElement = navigationElement.Element("Anchors");
            if (anchorsElement is not null)
            {
                navConfig.Anchors = [];
                foreach (var anchorElement in GetCollectionItems(anchorsElement, "Anchor"))
                {
                    var anchor = ParseAnchorConfig(anchorElement);
                    if (anchor is not null)
                    {
                        navConfig.Anchors.Add(anchor);
                    }
                }
            }

            // Parse Dropdowns
            var dropdownsElement = navigationElement.Element("Dropdowns");
            if (dropdownsElement is not null)
            {
                navConfig.Dropdowns = [];
                foreach (var dropdownElement in GetCollectionItems(dropdownsElement, "Dropdown"))
                {
                    var dropdown = ParseDropdownConfig(dropdownElement);
                    if (dropdown is not null)
                    {
                        navConfig.Dropdowns.Add(dropdown);
                    }
                }
            }

            // Parse Products
            var productsElement = navigationElement.Element("Products");
            if (productsElement is not null)
            {
                navConfig.Products = [];
                foreach (var productElement in GetCollectionItems(productsElement, "Product"))
                {
                    var product = ParseProductConfig(productElement);
                    if (product is not null)
                    {
                        navConfig.Products.Add(product);
                    }
                }
            }

            // Parse Pages (only if explicitly provided alongside or instead of structured section types)
            if (navigationElement.Element(nameof(NavigationConfig.Pages)) is not null)
            {
                navConfig.Pages = [];
                ParseNavigationSectionPages(navigationElement, navConfig.Pages);
            }

            return navConfig;
        }

        /// <summary>
        /// Parses a Group element from the navigation XML.
        /// </summary>
        /// <param name="groupElement">The group XML element.</param>
        /// <returns>A GroupConfig instance, or null if parsing fails.</returns>
        /// <remarks>
        /// Requires a <c>Name</c> attribute. Optional attributes include <c>Icon</c>, <c>Tag</c>,
        /// <c>Root</c> (the default page shown when the group is selected), <c>Hidden</c>, and <c>Expanded</c>
        /// (<c>true</c>/<c>false</c>, controlling the group's default expand/collapse state). An <c>&lt;Icon&gt;</c>
        /// child element carries the icon's <c>Library</c> and <c>Style</c>.
        /// Child <c>&lt;Pages&gt;</c> and nested <c>&lt;Group&gt;</c> elements (optionally wrapped in
        /// <c>&lt;Groups&gt;</c>) are also parsed.
        /// </remarks>
        /// <example>
        /// <code>
        /// &lt;Group Name="Episodes" Icon="microphone" Root="Brands/WhatsYourStory/Episodes/index" Expanded="false"&gt;
        ///     &lt;Pages&gt;Brands/WhatsYourStory/Episodes/index;Brands/WhatsYourStory/Episodes/analysis&lt;/Pages&gt;
        /// &lt;/Group&gt;
        /// </code>
        /// </example>
        internal GroupConfig? ParseGroupConfig(XElement groupElement)
        {
            var groupName = groupElement.Attribute("Name")?.Value;
            if (string.IsNullOrWhiteSpace(groupName))
            {
                Log.LogWarning("Group element missing Name attribute, skipping");
                return null;
            }

            var group = new GroupConfig
            {
                Group = groupName,
                Icon = ParseNavIcon(groupElement),
                Tag = groupElement.Attribute("Tag")?.Value,
                Root = groupElement.Attribute("Root")?.Value,
                Graphql = ParseSpecRefConfig(groupElement, nameof(GroupConfig.Graphql)),
                Mcp = ParseSpecRefConfig(groupElement, nameof(GroupConfig.Mcp)),
                Pages = []
            };
            ApplyNavXmlAttributes(groupElement, group);
            WarnOnUnrecognizedChildren(groupElement, GroupChildElements);

            // Parse the optional Expanded attribute, which controls the group's default expand/collapse state.
            var expandedAttr = groupElement.Attribute("Expanded")?.Value;
            if (!string.IsNullOrWhiteSpace(expandedAttr) && bool.TryParse(expandedAttr, out var expanded))
            {
                group.Expanded = expanded;
            }

            var pagesElement = groupElement.Element(nameof(GroupConfig.Pages));
            if (pagesElement is not null)
            {
                AddParsedPageEntries(pagesElement, group.Pages);
            }

            // Parse nested groups - check both <Groups> wrapper and direct <Group> children
            var nestedGroupsElement = groupElement.Element("Groups");
            if (nestedGroupsElement is not null)
            {
                foreach (var nestedGroupElement in GetCollectionItems(nestedGroupsElement, "Group"))
                {
                    var nestedGroup = ParseGroupConfig(nestedGroupElement);
                    if (nestedGroup is not null)
                    {
                        group.Pages.Add(nestedGroup);
                    }
                }

                foreach (var directGroupElement in groupElement.Elements("Group"))
                {
                    LogUnrecognizedElement(directGroupElement, groupElement,
                        $"<{groupElement.Name.LocalName}> also has a <Groups> element, so only groups inside <Groups> are read. Move it inside <Groups>.");
                }
            }
            else
            {
                // Also check for direct Group children (when Groups wrapper is not used)
                foreach (var directGroupElement in groupElement.Elements("Group"))
                {
                    var nestedGroup = ParseGroupConfig(directGroupElement);
                    if (nestedGroup is not null)
                    {
                        group.Pages.Add(nestedGroup);
                    }
                }
            }

            return group;
        }

        /// <summary>
        /// Parses an Anchor element from the navigation XML.
        /// </summary>
        /// <param name="anchorElement">The anchor XML element.</param>
        /// <returns>An <see cref="AnchorConfig"/> instance, or <see langword="null"/> if parsing fails.</returns>
        /// <remarks>
        /// Expects a <c>Name</c> attribute on the element. Optional attributes include <c>Href</c>, <c>Icon</c>,
        /// <c>Color</c>, and <c>Hidden</c>; <c>&lt;Icon&gt;</c> and <c>&lt;Color&gt;</c> child elements carry the object
        /// forms. Child <c>&lt;Pages&gt;</c> and <c>&lt;Tabs&gt;</c> elements are also parsed if present.
        /// </remarks>
        /// <example>
        /// <code>
        /// &lt;Anchor Name="API Reference" Href="/api" Icon="code"&gt;
        ///     &lt;Pages&gt;
        ///         &lt;Groups&gt;
        ///             &lt;Group Name="Endpoints" Icon="bolt"&gt;
        ///                 &lt;Pages&gt;api/index;api/auth&lt;/Pages&gt;
        ///             &lt;/Group&gt;
        ///         &lt;/Groups&gt;
        ///     &lt;/Pages&gt;
        /// &lt;/Anchor&gt;
        /// </code>
        /// </example>
        internal AnchorConfig? ParseAnchorConfig(XElement anchorElement)
        {
            var anchorName = anchorElement.Attribute("Name")?.Value;
            if (string.IsNullOrWhiteSpace(anchorName))
            {
                Log.LogWarning("Anchor element missing Name attribute, skipping");
                return null;
            }

            var anchor = new AnchorConfig
            {
                Anchor = anchorName,
                Href = anchorElement.Attribute("Href")?.Value,
                Icon = ParseNavIcon(anchorElement),
                Color = ParseNavColor(anchorElement),
                Graphql = ParseSpecRefConfig(anchorElement, nameof(AnchorConfig.Graphql)),
                Mcp = ParseSpecRefConfig(anchorElement, nameof(AnchorConfig.Mcp)),
                Pages = []
            };
            ApplyNavXmlAttributes(anchorElement, anchor);
            WarnOnUnrecognizedChildren(anchorElement, AnchorChildElements);

            ParseNavigationSectionPages(anchorElement, anchor.Pages);

            // Parse nested Tabs within Anchor
            var tabsElement = anchorElement.Element("Tabs");
            if (tabsElement is not null)
            {
                anchor.Tabs = [];
                foreach (var tabElement in GetCollectionItems(tabsElement, "Tab"))
                {
                    var tab = ParseTabConfig(tabElement);
                    if (tab is not null)
                    {
                        anchor.Tabs.Add(tab);
                    }
                }
            }

            return anchor;
        }

        /// <summary>
        /// Parses a Dropdown element from the navigation XML.
        /// </summary>
        /// <param name="dropdownElement">The dropdown XML element.</param>
        /// <returns>A <see cref="DropdownConfig"/> instance, or <see langword="null"/> if parsing fails.</returns>
        /// <remarks>
        /// Expects a <c>Name</c> attribute on the element. Optional attributes include <c>Href</c>, <c>Icon</c>,
        /// <c>Color</c>, <c>Description</c>, and <c>Hidden</c>; <c>&lt;Icon&gt;</c> and <c>&lt;Color&gt;</c> child elements
        /// carry the object forms. Child <c>&lt;Pages&gt;</c>, <c>&lt;Tabs&gt;</c>, and <c>&lt;Anchors&gt;</c> elements are
        /// also parsed if present.
        /// </remarks>
        /// <example>
        /// <code>
        /// &lt;Dropdown Name="Products" Icon="grid"&gt;
        ///     &lt;Anchors&gt;
        ///         &lt;Anchor Name="Core" Icon="star"&gt;
        ///             &lt;Pages&gt;&lt;Groups&gt;&lt;Group Name="Basics"&gt;&lt;Pages&gt;core/index&lt;/Pages&gt;&lt;/Group&gt;&lt;/Groups&gt;&lt;/Pages&gt;
        ///         &lt;/Anchor&gt;
        ///     &lt;/Anchors&gt;
        /// &lt;/Dropdown&gt;
        /// </code>
        /// </example>
        internal DropdownConfig? ParseDropdownConfig(XElement dropdownElement)
        {
            var dropdownName = dropdownElement.Attribute("Name")?.Value;
            if (string.IsNullOrWhiteSpace(dropdownName))
            {
                Log.LogWarning("Dropdown element missing Name attribute, skipping");
                return null;
            }

            var dropdown = new DropdownConfig
            {
                Dropdown = dropdownName,
                Href = dropdownElement.Attribute("Href")?.Value,
                Icon = ParseNavIcon(dropdownElement),
                Color = ParseNavColor(dropdownElement),
                Description = NullIfWhiteSpace(dropdownElement.Attribute("Description")?.Value),
                Graphql = ParseSpecRefConfig(dropdownElement, nameof(DropdownConfig.Graphql)),
                Mcp = ParseSpecRefConfig(dropdownElement, nameof(DropdownConfig.Mcp)),
                Pages = []
            };
            ApplyNavXmlAttributes(dropdownElement, dropdown);
            WarnOnUnrecognizedChildren(dropdownElement, DropdownChildElements);

            ParseNavigationSectionPages(dropdownElement, dropdown.Pages);

            // Parse nested Tabs within Dropdown
            var tabsElement = dropdownElement.Element("Tabs");
            if (tabsElement is not null)
            {
                dropdown.Tabs = [];
                foreach (var tabElement in GetCollectionItems(tabsElement, "Tab"))
                {
                    var tab = ParseTabConfig(tabElement);
                    if (tab is not null)
                    {
                        dropdown.Tabs.Add(tab);
                    }
                }
            }

            // Parse nested Anchors within Dropdown
            var anchorsElement = dropdownElement.Element("Anchors");
            if (anchorsElement is not null)
            {
                dropdown.Anchors = [];
                foreach (var anchorElement in GetCollectionItems(anchorsElement, "Anchor"))
                {
                    var anchor = ParseAnchorConfig(anchorElement);
                    if (anchor is not null)
                    {
                        dropdown.Anchors.Add(anchor);
                    }
                }
            }

            return dropdown;
        }

        /// <summary>
        /// Parses a Product element from the navigation XML.
        /// </summary>
        /// <param name="productElement">The product XML element.</param>
        /// <returns>A <see cref="ProductConfig"/> instance, or <see langword="null"/> if parsing fails.</returns>
        /// <remarks>
        /// Expects a <c>Name</c> attribute on the element. Optional attributes include <c>Href</c>, <c>Icon</c>,
        /// <c>Description</c>, and <c>Hidden</c>; an <c>&lt;Icon&gt;</c> child element carries the icon's <c>Library</c>
        /// and <c>Style</c>. Child <c>&lt;Pages&gt;</c> elements are also parsed if present.
        /// </remarks>
        /// <example>
        /// <code>
        /// &lt;Product Name="CloudNimble Core" Href="/core" Icon="box" Description="Core platform features"&gt;
        ///     &lt;Pages&gt;
        ///         &lt;Groups&gt;
        ///             &lt;Group Name="Getting Started" Icon="stars"&gt;
        ///                 &lt;Pages&gt;core/index;core/quickstart&lt;/Pages&gt;
        ///             &lt;/Group&gt;
        ///         &lt;/Groups&gt;
        ///     &lt;/Pages&gt;
        /// &lt;/Product&gt;
        /// </code>
        /// </example>
        internal ProductConfig? ParseProductConfig(XElement productElement)
        {
            var productName = productElement.Attribute("Name")?.Value;
            if (string.IsNullOrWhiteSpace(productName))
            {
                Log.LogWarning("Product element missing Name attribute, skipping");
                return null;
            }

            var product = new ProductConfig
            {
                Product = productName,
                Name = NullIfWhiteSpace(productElement.Attribute("DisplayName")?.Value),
                Href = productElement.Attribute("Href")?.Value,
                Icon = ParseNavIcon(productElement),
                Description = productElement.Attribute("Description")?.Value,
                Graphql = ParseSpecRefConfig(productElement, nameof(ProductConfig.Graphql)),
                Mcp = ParseSpecRefConfig(productElement, nameof(ProductConfig.Mcp)),
                Pages = []
            };
            ApplyNavXmlAttributes(productElement, product);
            WarnOnUnrecognizedChildren(productElement, ProductChildElements);

            ParseNavigationSectionPages(productElement, product.Pages);

            return product;
        }

        /// <summary>
        /// Parses a Tab element from the navigation XML.
        /// </summary>
        /// <param name="tabElement">The tab XML element.</param>
        /// <returns>A <see cref="TabConfig"/> instance, or <see langword="null"/> if parsing fails.</returns>
        /// <remarks>
        /// Expects a <c>Name</c> attribute on the element. Optional attributes include <c>Href</c>, <c>Icon</c>,
        /// <c>Hidden</c>, and <c>Position</c> (handled by <see cref="ParseNavigationConfig(XElement, DocsNavigationConfig?)"/>);
        /// an <c>&lt;Icon&gt;</c> child element carries the icon's <c>Library</c> and <c>Style</c>.
        /// Child <c>&lt;Pages&gt;</c> elements are also parsed if present. Href-only tabs leave
        /// <see cref="NavigationItemBase.Pages"/> null so an empty pages array is not written to docs.json.
        /// </remarks>
        /// <example>
        /// <code>
        /// &lt;Tab Name="Guides" Href="/guides" Icon="book"&gt;
        ///     &lt;Pages&gt;
        ///         &lt;Groups&gt;
        ///             &lt;Group Name="Getting Started" Icon="stars"&gt;
        ///                 &lt;Pages&gt;guides/index;guides/quickstart&lt;/Pages&gt;
        ///             &lt;/Group&gt;
        ///         &lt;/Groups&gt;
        ///     &lt;/Pages&gt;
        /// &lt;/Tab&gt;
        /// </code>
        /// </example>
        internal TabConfig? ParseTabConfig(XElement tabElement)
        {
            var tabName = tabElement.Attribute("Name")?.Value;
            if (string.IsNullOrWhiteSpace(tabName))
            {
                Log.LogWarning("Tab element missing Name attribute, skipping");
                return null;
            }

            var tab = new TabConfig
            {
                Tab = tabName,
                Href = tabElement.Attribute("Href")?.Value,
                Icon = ParseNavIcon(tabElement),
                Align = NullIfWhiteSpace(tabElement.Attribute("Align")?.Value),
                Graphql = ParseSpecRefConfig(tabElement, nameof(TabConfig.Graphql)),
                Mcp = ParseSpecRefConfig(tabElement, nameof(TabConfig.Mcp))
            };
            ApplyNavXmlAttributes(tabElement, tab);
            WarnOnUnrecognizedChildren(tabElement, TabChildElements);

            if (tabElement.Element("Pages") is not null)
            {
                tab.Pages = [];
                ParseNavigationSectionPages(tabElement, tab.Pages);
                if (tab.Pages.Count == 0)
                {
                    tab.Pages = null;
                }
            }

            return tab;
        }

        /// <summary>
        /// Parses the optional <c>Position</c> attribute on a Tab element.
        /// </summary>
        /// <param name="tabElement">The tab XML element.</param>
        /// <param name="tabName">The tab name, used in warning messages.</param>
        /// <returns>
        /// The parsed <see cref="NavigationPosition"/>, or <see cref="NavigationPosition.Start"/>
        /// when the attribute is omitted or invalid.
        /// </returns>
        internal NavigationPosition ParseTabPosition(XElement tabElement, string tabName)
        {
            var positionAttr = tabElement.Attribute("Position")?.Value;
            if (string.IsNullOrWhiteSpace(positionAttr))
            {
                return NavigationPosition.Start;
            }

            if (Enum.TryParse<NavigationPosition>(positionAttr, true, out var position))
            {
                return position;
            }

            Log.LogWarning($"Invalid Position value '{positionAttr}' on Tab '{tabName}'. Using {nameof(NavigationPosition.Start)}.");
            return NavigationPosition.Start;
        }

        /// <summary>
        /// Parses the <c>&lt;Pages&gt;</c> child element of a navigation section element and populates the provided
        /// <paramref name="pages"/> list with page strings and nested <see cref="GroupConfig"/> objects.
        /// </summary>
        /// <param name="parentElement">The parent XML element that may contain a <c>&lt;Pages&gt;</c> child.</param>
        /// <param name="pages">The list to populate with parsed page entries.</param>
        private void ParseNavigationSectionPages(XElement parentElement, List<object> pages)
        {
            var pagesElement = parentElement.Element("Pages");
            if (pagesElement is null)
            {
                return;
            }

            var groupsElement = pagesElement.Element("Groups");
            if (groupsElement is not null)
            {
                foreach (var groupElement in GetCollectionItems(groupsElement, "Group"))
                {
                    var group = ParseGroupConfig(groupElement);
                    if (group is not null)
                    {
                        pages.Add(group);
                    }
                }
            }

            AddParsedPageEntries(pagesElement, pages);
        }

        /// <summary>
        /// Parses the Integrations element from the MintlifyTemplate XML using attributes.
        /// </summary>
        /// <param name="integrationsElement">The integrations XML element.</param>
        /// <returns>An IntegrationsConfig instance.</returns>
        internal IntegrationsConfig ParseIntegrationsConfig(XElement integrationsElement)
        {
            var config = new IntegrationsConfig();

            // Parse Amplitude
            var amplitudeElement = integrationsElement.Element(nameof(IntegrationsConfig.Amplitude));
            if (amplitudeElement is not null)
            {
                config.Amplitude = new AmplitudeConfig
                {
                    ApiKey = amplitudeElement.Attribute(nameof(AmplitudeConfig.ApiKey))?.Value
                };
            }

            // Parse Clearbit
            var clearbitElement = integrationsElement.Element(nameof(IntegrationsConfig.Clearbit));
            if (clearbitElement is not null)
            {
                config.Clearbit = new ClearbitConfig
                {
                    PublicApiKey = clearbitElement.Attribute(nameof(ClearbitConfig.PublicApiKey))?.Value
                };
            }

            // Parse Fathom
            var fathomElement = integrationsElement.Element(nameof(IntegrationsConfig.Fathom));
            if (fathomElement is not null)
            {
                config.Fathom = new FathomConfig
                {
                    SiteId = fathomElement.Attribute(nameof(FathomConfig.SiteId))?.Value
                };
            }

            // Parse Google Analytics 4
            var ga4Element = integrationsElement.Element(nameof(IntegrationsConfig.GoogleAnalytics4));
            if (ga4Element is not null)
            {
                config.GoogleAnalytics4 = new GoogleAnalytics4Config
                {
                    MeasurementId = ga4Element.Attribute(nameof(GoogleAnalytics4Config.MeasurementId))?.Value
                };
            }

            // Parse Google Tag Manager
            var gtmElement = integrationsElement.Element(nameof(IntegrationsConfig.Gtm));
            if (gtmElement is not null)
            {
                config.Gtm = new GtmConfig
                {
                    TagId = gtmElement.Attribute(nameof(GtmConfig.TagId))?.Value
                };
            }

            // Parse Heap
            var heapElement = integrationsElement.Element(nameof(IntegrationsConfig.Heap));
            if (heapElement is not null)
            {
                config.Heap = new HeapConfig
                {
                    AppId = heapElement.Attribute(nameof(HeapConfig.AppId))?.Value
                };
            }

            // Parse Hightouch
            var hightouchElement = integrationsElement.Element(nameof(IntegrationsConfig.Hightouch));
            if (hightouchElement is not null)
            {
                config.Hightouch = new HightouchConfig
                {
                    ApiKey = hightouchElement.Attribute(nameof(HightouchConfig.ApiKey))?.Value
                };
            }

            // Parse Hotjar
            var hotjarElement = integrationsElement.Element(nameof(IntegrationsConfig.Hotjar));
            if (hotjarElement is not null)
            {
                config.Hotjar = new HotjarConfig
                {
                    Hjid = hotjarElement.Attribute(nameof(HotjarConfig.Hjid))?.Value,
                    Hjsv = hotjarElement.Attribute(nameof(HotjarConfig.Hjsv))?.Value
                };
            }

            // Parse LogRocket
            var logrocketElement = integrationsElement.Element(nameof(IntegrationsConfig.LogRocket));
            if (logrocketElement is not null)
            {
                config.LogRocket = new LogRocketConfig
                {
                    AppId = logrocketElement.Attribute(nameof(LogRocketConfig.AppId))?.Value
                };
            }

            // Parse Mixpanel
            var mixpanelElement = integrationsElement.Element(nameof(IntegrationsConfig.Mixpanel));
            if (mixpanelElement is not null)
            {
                config.Mixpanel = new MixpanelConfig
                {
                    ProjectToken = mixpanelElement.Attribute(nameof(MixpanelConfig.ProjectToken))?.Value,
                    Region = mixpanelElement.Attribute(nameof(MixpanelConfig.Region))?.Value
                };
            }

            // Parse Pirsch
            var pirschElement = integrationsElement.Element(nameof(IntegrationsConfig.Pirsch));
            if (pirschElement is not null)
            {
                config.Pirsch = new PirschConfig
                {
                    Id = pirschElement.Attribute(nameof(PirschConfig.Id))?.Value
                };
            }

            // Parse Plausible
            var plausibleElement = integrationsElement.Element(nameof(IntegrationsConfig.Plausible));
            if (plausibleElement is not null)
            {
                config.Plausible = new PlausibleConfig
                {
                    Domain = plausibleElement.Attribute(nameof(PlausibleConfig.Domain))?.Value,
                    Server = plausibleElement.Attribute(nameof(PlausibleConfig.Server))?.Value
                };
            }

            // Parse PostHog
            var posthogElement = integrationsElement.Element(nameof(IntegrationsConfig.PostHog));
            if (posthogElement is not null)
            {
                config.PostHog = new PostHogConfig
                {
                    ApiKey = posthogElement.Attribute(nameof(PostHogConfig.ApiKey))?.Value,
                    ApiHost = posthogElement.Attribute(nameof(PostHogConfig.ApiHost))?.Value
                };

                var sessionRecordingAttr = posthogElement.Attribute(nameof(PostHogConfig.SessionRecording))?.Value;
                if (!string.IsNullOrWhiteSpace(sessionRecordingAttr) && bool.TryParse(sessionRecordingAttr, out var sessionRecording))
                {
                    config.PostHog.SessionRecording = sessionRecording;
                }
            }

            // Parse Adobe
            var adobeElement = integrationsElement.Element(nameof(IntegrationsConfig.Adobe));
            if (adobeElement is not null)
            {
                config.Adobe = new AdobeConfig
                {
                    LaunchUrl = adobeElement.Attribute(nameof(AdobeConfig.LaunchUrl))?.Value
                };
            }

            // Parse Clarity
            var clarityElement = integrationsElement.Element(nameof(IntegrationsConfig.Clarity));
            if (clarityElement is not null)
            {
                config.Clarity = new ClarityConfig
                {
                    ProjectId = clarityElement.Attribute(nameof(ClarityConfig.ProjectId))?.Value
                };
            }

            // Parse Cookies
            var cookiesElement = integrationsElement.Element(nameof(IntegrationsConfig.Cookies));
            if (cookiesElement is not null)
            {
                config.Cookies = new CookiesConfig
                {
                    Key = cookiesElement.Attribute(nameof(CookiesConfig.Key))?.Value,
                    Value = cookiesElement.Attribute(nameof(CookiesConfig.Value))?.Value
                };
            }

            // Parse FrontChat
            var frontChatElement = integrationsElement.Element(nameof(IntegrationsConfig.FrontChat));
            if (frontChatElement is not null)
            {
                config.FrontChat = new FrontChatConfig
                {
                    SnippetId = frontChatElement.Attribute(nameof(FrontChatConfig.SnippetId))?.Value
                };
            }

            // Parse Intercom
            var intercomElement = integrationsElement.Element(nameof(IntegrationsConfig.Intercom));
            if (intercomElement is not null)
            {
                config.Intercom = new IntercomConfig
                {
                    AppId = intercomElement.Attribute(nameof(IntercomConfig.AppId))?.Value
                };
            }

            // Parse Koala
            var koalaElement = integrationsElement.Element(nameof(IntegrationsConfig.Koala));
            if (koalaElement is not null)
            {
                config.Koala = new KoalaConfig
                {
                    PublicApiKey = koalaElement.Attribute(nameof(KoalaConfig.PublicApiKey))?.Value
                };
            }

            // Parse Telemetry
            var telemetryElement = integrationsElement.Element(nameof(IntegrationsConfig.Telemetry));
            if (telemetryElement is not null)
            {
                config.Telemetry = new TelemetryConfig();

                var enabledAttr = telemetryElement.Attribute(nameof(TelemetryConfig.Enabled))?.Value;
                if (!string.IsNullOrWhiteSpace(enabledAttr) && bool.TryParse(enabledAttr, out var telemetryEnabled))
                {
                    config.Telemetry.Enabled = telemetryEnabled;
                }
            }

            // Parse Segment
            var segmentElement = integrationsElement.Element(nameof(IntegrationsConfig.Segment));
            if (segmentElement is not null)
            {
                config.Segment = new SegmentConfig
                {
                    Key = segmentElement.Attribute(nameof(SegmentConfig.Key))?.Value,
                    CdnUrl = segmentElement.Attribute(nameof(SegmentConfig.CdnUrl))?.Value
                };
            }

            var oneTrustElement = integrationsElement.Element(nameof(IntegrationsConfig.OneTrust));
            if (oneTrustElement is not null)
            {
                config.OneTrust = new OneTrustConfig
                {
                    DomainScript = oneTrustElement.Attribute(nameof(OneTrustConfig.DomainScript))?.Value,
                    CategoryId = oneTrustElement.Attribute(nameof(OneTrustConfig.CategoryId))?.Value,
                    ScriptSource = oneTrustElement.Attribute(nameof(OneTrustConfig.ScriptSource))?.Value
                };
            }

            var transcendElement = integrationsElement.Element(nameof(IntegrationsConfig.Transcend));
            if (transcendElement is not null)
            {
                config.Transcend = new TranscendConfig
                {
                    BundleId = transcendElement.Attribute(nameof(TranscendConfig.BundleId))?.Value,
                    AnalyticsPurpose = transcendElement.Attribute(nameof(TranscendConfig.AnalyticsPurpose))?.Value
                };
            }

            return config;
        }

        /// <summary>
        /// Parses the Styling element from the MintlifyTemplate XML.
        /// </summary>
        /// <param name="stylingElement">The styling XML element.</param>
        /// <returns>A StylingConfig instance.</returns>
        internal StylingConfig ParseStylingConfig(XElement stylingElement)
        {
            var config = new StylingConfig();

            var codeBlocksElement = stylingElement.Element(nameof(StylingConfig.Codeblocks));
            if (codeBlocksElement is not null)
            {
                config.Codeblocks = ParseCodeblocksConfig(codeBlocksElement);
            }

            // Parse Eyebrows
            var eyebrowsElement = stylingElement.Element(nameof(StylingConfig.Eyebrows));
            if (eyebrowsElement is not null && !string.IsNullOrWhiteSpace(eyebrowsElement.Value))
            {
                config.Eyebrows = eyebrowsElement.Value.Trim();
            }

            // Parse Latex
            var latexElement = stylingElement.Element(nameof(StylingConfig.Latex));
            if (latexElement is not null && !string.IsNullOrWhiteSpace(latexElement.Value))
            {
                if (bool.TryParse(latexElement.Value.Trim(), out var latex))
                {
                    config.Latex = latex;
                }
            }

            return config;
        }

        /// <summary>
        /// Parses the Appearance element from the MintlifyTemplate XML.
        /// </summary>
        /// <param name="appearanceElement">The appearance XML element.</param>
        /// <returns>An AppearanceConfig instance.</returns>
        internal AppearanceConfig ParseAppearanceConfig(XElement appearanceElement)
        {
            var config = new AppearanceConfig();

            // Parse Default
            var defaultElement = appearanceElement.Element(nameof(AppearanceConfig.Default));
            if (defaultElement is not null && !string.IsNullOrWhiteSpace(defaultElement.Value))
            {
                config.Default = defaultElement.Value.Trim();
            }

            // Parse Strict
            var strictElement = appearanceElement.Element(nameof(AppearanceConfig.Strict));
            if (strictElement is not null && !string.IsNullOrWhiteSpace(strictElement.Value))
            {
                if (bool.TryParse(strictElement.Value.Trim(), out var strict))
                {
                    config.Strict = strict;
                }
            }

            return config;
        }

        /// <summary>
        /// Parses the Interaction element from the MintlifyTemplate XML.
        /// </summary>
        /// <param name="interactionElement">The interaction XML element.</param>
        /// <returns>An InteractionConfig instance.</returns>
        internal InteractionConfig ParseInteractionConfig(XElement interactionElement)
        {
            var config = new InteractionConfig();

            // Parse Drilldown
            var drilldownElement = interactionElement.Element(nameof(InteractionConfig.Drilldown));
            if (drilldownElement is not null && !string.IsNullOrWhiteSpace(drilldownElement.Value))
            {
                if (bool.TryParse(drilldownElement.Value.Trim(), out var drilldown))
                {
                    config.Drilldown = drilldown;
                }
            }

            return config;
        }

        /// <summary>
        /// Parses the Api element from the MintlifyTemplate XML.
        /// </summary>
        /// <param name="apiElement">The API XML element.</param>
        /// <returns>An ApiConfig instance.</returns>
        internal ApiConfig ParseApiConfig(XElement apiElement)
        {
            var config = new ApiConfig();

            // Parse Url
            var urlElement = apiElement.Element(nameof(ApiConfig.Url));
            if (urlElement is not null && !string.IsNullOrWhiteSpace(urlElement.Value))
            {
                config.Url = urlElement.Value.Trim();
            }

            var optionalElement = apiElement.Element(nameof(ApiConfig.Optional));
            if (optionalElement is not null && !string.IsNullOrWhiteSpace(optionalElement.Value))
            {
                config.Optional = optionalElement.Value.Trim();
            }

            config.OpenApi = CombineApiSpecs(apiElement.Elements(nameof(ApiConfig.OpenApi)));
            config.AsyncApi = CombineApiSpecs(apiElement.Elements(nameof(ApiConfig.AsyncApi)));

            // Parse Playground
            var playgroundElement = apiElement.Element(nameof(ApiConfig.Playground));
            if (playgroundElement is not null)
            {
                config.Playground = new ApiPlaygroundConfig();

                var displayElement = playgroundElement.Element(nameof(ApiPlaygroundConfig.Display));
                if (displayElement is not null && !string.IsNullOrWhiteSpace(displayElement.Value))
                {
                    config.Playground.Display = displayElement.Value.Trim();
                }

                var playgroundProxyElement = playgroundElement.Element(nameof(ApiPlaygroundConfig.Proxy));
                if (playgroundProxyElement is not null && !string.IsNullOrWhiteSpace(playgroundProxyElement.Value))
                {
                    if (bool.TryParse(playgroundProxyElement.Value.Trim(), out var playgroundProxy))
                    {
                        config.Playground.Proxy = playgroundProxy;
                    }
                }

                var credentialsElement = playgroundElement.Element(nameof(ApiPlaygroundConfig.Credentials));
                if (credentialsElement is not null && bool.TryParse(credentialsElement.Value.Trim(), out var credentials))
                {
                    config.Playground.Credentials = credentials;
                }
            }

            // Mintlify 2.0 dropped api.proxy. Map the old template element onto playground.proxy.
            var proxyElement = apiElement.Element("Proxy");
            if (proxyElement is not null && bool.TryParse(proxyElement.Value.Trim(), out var proxy))
            {
                config.Playground ??= new ApiPlaygroundConfig();
                config.Playground.Proxy ??= proxy;
            }

            // Parse Params
            var paramsElement = apiElement.Element(nameof(ApiConfig.Params));
            if (paramsElement is not null)
            {
                config.Params = new ApiParamsConfig();

                var expandedElement = paramsElement.Element(nameof(ApiParamsConfig.Expanded));
                if (expandedElement is not null && !string.IsNullOrWhiteSpace(expandedElement.Value))
                {
                    config.Params.Expanded = expandedElement.Value.Trim();
                }

                var postElement = paramsElement.Element(nameof(ApiParamsConfig.Post));
                if (postElement is not null)
                {
                    config.Params.Post = ParseDelimitedList(postElement.Value);
                }
            }

            // Parse Examples
            var examplesElement = apiElement.Element(nameof(ApiConfig.Examples));
            if (examplesElement is not null)
            {
                config.Examples = new ApiExamplesConfig();

                var defaultsElement = examplesElement.Element(nameof(ApiExamplesConfig.Defaults));
                if (defaultsElement is not null && !string.IsNullOrWhiteSpace(defaultsElement.Value))
                {
                    config.Examples.Defaults = defaultsElement.Value.Trim();
                }

                var prefillElement = examplesElement.Element(nameof(ApiExamplesConfig.Prefill));
                if (prefillElement is not null && !string.IsNullOrWhiteSpace(prefillElement.Value))
                {
                    if (bool.TryParse(prefillElement.Value.Trim(), out var prefill))
                    {
                        config.Examples.Prefill = prefill;
                    }
                }

                var autogenerateElement = examplesElement.Element(nameof(ApiExamplesConfig.Autogenerate));
                if (autogenerateElement is not null && !string.IsNullOrWhiteSpace(autogenerateElement.Value))
                {
                    if (bool.TryParse(autogenerateElement.Value.Trim(), out var autogenerate))
                    {
                        config.Examples.Autogenerate = autogenerate;
                    }
                }

                var languagesElement = examplesElement.Element(nameof(ApiExamplesConfig.Languages));
                if (languagesElement is not null && !string.IsNullOrWhiteSpace(languagesElement.Value))
                {
                    config.Examples.Languages = ParseDelimitedList(languagesElement.Value);
                }
            }

            // Parse Mdx
            var mdxElement = apiElement.Element(nameof(ApiConfig.Mdx));
            if (mdxElement is not null)
            {
                config.Mdx = new MdxConfig();

                var serverElement = mdxElement.Element(nameof(MdxConfig.Server));
                if (serverElement is not null && !string.IsNullOrWhiteSpace(serverElement.Value))
                {
                    config.Mdx.Server = new ServerConfig { Url = serverElement.Value.Trim() };
                }

                var authElement = mdxElement.Element(nameof(MdxConfig.Auth));
                if (authElement is not null)
                {
                    config.Mdx.Auth = new MdxAuthConfig();

                    var methodElement = authElement.Element(nameof(MdxAuthConfig.Method));
                    if (methodElement is not null && !string.IsNullOrWhiteSpace(methodElement.Value))
                    {
                        config.Mdx.Auth.Method = methodElement.Value.Trim();
                    }

                    var nameElement = authElement.Element(nameof(MdxAuthConfig.Name));
                    if (nameElement is not null && !string.IsNullOrWhiteSpace(nameElement.Value))
                    {
                        config.Mdx.Auth.Name = nameElement.Value.Trim();
                    }
                }
            }

            return config;
        }

        /// <summary>
        /// Parses the Contextual element from the MintlifyTemplate XML.
        /// </summary>
        /// <param name="contextualElement">The contextual XML element.</param>
        /// <returns>A ContextualConfig instance.</returns>
        internal ContextualConfig ParseContextualConfig(XElement contextualElement)
        {
            var config = new ContextualConfig();

            var optionsElement = contextualElement.Element(nameof(ContextualConfig.Options));
            if (optionsElement is not null)
            {
                List<object>? options = null;
                foreach (var optionElement in optionsElement.Elements("Option"))
                {
                    options ??= [];
                    var parsed = ParseContextualOption(optionElement);
                    if (parsed is not null)
                    {
                        options.Add(parsed);
                    }
                }

                if (options is not null)
                {
                    config.Options = options;
                }
                else if (!string.IsNullOrWhiteSpace(optionsElement.Value))
                {
                    var names = ParseDelimitedList(optionsElement.Value);
                    if (names is not null)
                    {
                        config.Options = new List<object>(names.Count);
                        foreach (var name in names)
                        {
                            config.Options.Add(name);
                        }
                    }
                }
            }

            var displayElement = contextualElement.Element(nameof(ContextualConfig.Display));
            if (displayElement is not null && !string.IsNullOrWhiteSpace(displayElement.Value))
            {
                config.Display = displayElement.Value.Trim();
            }

            return config;
        }

        /// <summary>
        /// Parses the Fonts element from the MintlifyTemplate XML.
        /// </summary>
        /// <param name="fontsElement">The fonts XML element.</param>
        /// <returns>A FontsConfig instance.</returns>
        internal FontsConfig ParseFontsConfig(XElement fontsElement)
        {
            var config = new FontsConfig();

            // Parse top-level font properties
            var familyElement = fontsElement.Element(nameof(FontsConfig.Family));
            if (familyElement is not null && !string.IsNullOrWhiteSpace(familyElement.Value))
            {
                config.Family = familyElement.Value.Trim();
            }

            var formatElement = fontsElement.Element(nameof(FontsConfig.Format));
            if (formatElement is not null && !string.IsNullOrWhiteSpace(formatElement.Value))
            {
                config.Format = formatElement.Value.Trim();
            }

            var sourceElement = fontsElement.Element(nameof(FontsConfig.Source));
            if (sourceElement is not null && !string.IsNullOrWhiteSpace(sourceElement.Value))
            {
                config.Source = sourceElement.Value.Trim();
            }

            var weightElement = fontsElement.Element(nameof(FontsConfig.Weight));
            if (weightElement is not null && !string.IsNullOrWhiteSpace(weightElement.Value))
            {
                if (int.TryParse(weightElement.Value.Trim(), out var weight))
                {
                    config.Weight = weight;
                }
            }

            // Parse Heading
            var headingElement = fontsElement.Element(nameof(FontsConfig.Heading));
            if (headingElement is not null)
            {
                config.Heading = ParseFontConfig(headingElement);
            }

            // Parse Body
            var bodyElement = fontsElement.Element(nameof(FontsConfig.Body));
            if (bodyElement is not null)
            {
                config.Body = ParseFontConfig(bodyElement);
            }

            return config;
        }

        /// <summary>
        /// Parses a FontConfig element from the MintlifyTemplate XML.
        /// </summary>
        /// <param name="fontElement">The font XML element.</param>
        /// <returns>A FontConfig instance.</returns>
        internal FontConfig ParseFontConfig(XElement fontElement)
        {
            var config = new FontConfig();

            var familyElement = fontElement.Element(nameof(FontConfig.Family));
            if (familyElement is not null && !string.IsNullOrWhiteSpace(familyElement.Value))
            {
                config.Family = familyElement.Value.Trim();
            }

            var weightElement = fontElement.Element(nameof(FontConfig.Weight));
            if (weightElement is not null && !string.IsNullOrWhiteSpace(weightElement.Value))
            {
                if (int.TryParse(weightElement.Value.Trim(), out var weight))
                {
                    config.Weight = weight;
                }
            }

            var sourceElement = fontElement.Element(nameof(FontConfig.Source));
            if (sourceElement is not null && !string.IsNullOrWhiteSpace(sourceElement.Value))
            {
                config.Source = sourceElement.Value.Trim();
            }

            var formatElement = fontElement.Element(nameof(FontConfig.Format));
            if (formatElement is not null && !string.IsNullOrWhiteSpace(formatElement.Value))
            {
                config.Format = formatElement.Value.Trim();
            }

            return config;
        }

        /// <summary>
        /// Parses the Thumbnails element from the MintlifyTemplate XML.
        /// </summary>
        /// <param name="thumbnailsElement">The thumbnails XML element.</param>
        /// <returns>A ThumbnailsConfig instance.</returns>
        internal ThumbnailsConfig ParseThumbnailsConfig(XElement thumbnailsElement)
        {
            var config = new ThumbnailsConfig();

            var appearanceElement = thumbnailsElement.Element(nameof(ThumbnailsConfig.Appearance));
            if (appearanceElement is not null && !string.IsNullOrWhiteSpace(appearanceElement.Value))
            {
                config.Appearance = appearanceElement.Value.Trim();
            }

            var backgroundElement = thumbnailsElement.Element(nameof(ThumbnailsConfig.Background));
            if (backgroundElement is not null && !string.IsNullOrWhiteSpace(backgroundElement.Value))
            {
                config.Background = backgroundElement.Value.Trim();
            }

            var fontsElement = thumbnailsElement.Element(nameof(ThumbnailsConfig.Fonts));
            if (fontsElement is not null)
            {
                config.Fonts = new ThumbnailFontsConfig();

                var familyElement = fontsElement.Element(nameof(ThumbnailFontsConfig.Family));
                if (familyElement is not null && !string.IsNullOrWhiteSpace(familyElement.Value))
                {
                    config.Fonts.Family = familyElement.Value.Trim();
                }

                var sourceElement = fontsElement.Element(nameof(ThumbnailFontsConfig.Source));
                if (sourceElement is not null && !string.IsNullOrWhiteSpace(sourceElement.Value))
                {
                    config.Fonts.Source = sourceElement.Value.Trim();
                }

                var formatElement = fontsElement.Element(nameof(ThumbnailFontsConfig.Format));
                if (formatElement is not null && !string.IsNullOrWhiteSpace(formatElement.Value))
                {
                    config.Fonts.Format = formatElement.Value.Trim();
                }
            }

            var presetElement = thumbnailsElement.Element(nameof(ThumbnailsConfig.Preset));
            if (presetElement is not null && !string.IsNullOrWhiteSpace(presetElement.Value))
            {
                config.Preset = presetElement.Value.Trim();
            }

            var surfaceElement = thumbnailsElement.Element(nameof(ThumbnailsConfig.Surface));
            if (surfaceElement is not null && !string.IsNullOrWhiteSpace(surfaceElement.Value))
            {
                config.Surface = surfaceElement.Value.Trim();
            }

            var eyebrowElement = thumbnailsElement.Element(nameof(ThumbnailsConfig.Eyebrow));
            if (eyebrowElement is not null)
            {
                config.Eyebrow = new ThumbnailEyebrowConfig
                {
                    Source = eyebrowElement.Element(nameof(ThumbnailEyebrowConfig.Source))?.Value?.Trim(),
                    Style = eyebrowElement.Element(nameof(ThumbnailEyebrowConfig.Style))?.Value?.Trim(),
                    Color = eyebrowElement.Element(nameof(ThumbnailEyebrowConfig.Color))?.Value?.Trim()
                };
            }

            return config;
        }

        /// <summary>
        /// Parses the Metadata element from the MintlifyTemplate XML.
        /// </summary>
        /// <param name="metadataElement">The metadata XML element.</param>
        /// <returns>A MetadataConfig instance.</returns>
        internal MetadataConfig ParseMetadataConfig(XElement metadataElement)
        {
            var config = new MetadataConfig();

            var timestampElement = metadataElement.Element(nameof(MetadataConfig.Timestamp));
            if (timestampElement is not null && !string.IsNullOrWhiteSpace(timestampElement.Value))
            {
                if (bool.TryParse(timestampElement.Value.Trim(), out var timestamp))
                {
                    config.Timestamp = timestamp;
                }
            }

            return config;
        }

        /// <summary>
        /// Parses the Errors element from the MintlifyTemplate XML.
        /// </summary>
        /// <param name="errorsElement">The errors XML element.</param>
        /// <returns>An ErrorsConfig instance.</returns>
        internal ErrorsConfig ParseErrorsConfig(XElement errorsElement)
        {
            var config = new ErrorsConfig();

            // The XML element name is "NotFound" but serializes as "404"
            var notFoundElement = errorsElement.Element(nameof(ErrorsConfig.NotFound));
            if (notFoundElement is not null)
            {
                config.NotFound = new Error404Config();

                var redirectElement = notFoundElement.Element(nameof(Error404Config.Redirect));
                if (redirectElement is not null && !string.IsNullOrWhiteSpace(redirectElement.Value))
                {
                    if (bool.TryParse(redirectElement.Value.Trim(), out var redirect))
                    {
                        config.NotFound.Redirect = redirect;
                    }
                }

                var titleElement = notFoundElement.Element(nameof(Error404Config.Title));
                if (titleElement is not null && !string.IsNullOrWhiteSpace(titleElement.Value))
                {
                    config.NotFound.Title = titleElement.Value.Trim();
                }

                var descriptionElement = notFoundElement.Element(nameof(Error404Config.Description));
                if (descriptionElement is not null && !string.IsNullOrWhiteSpace(descriptionElement.Value))
                {
                    config.NotFound.Description = descriptionElement.Value.Trim();
                }
            }

            return config;
        }

        /// <summary>
        /// Parses the Banner element from the MintlifyTemplate XML.
        /// </summary>
        /// <param name="bannerElement">The banner XML element.</param>
        /// <returns>A <see cref="BannerConfig"/> instance.</returns>
        internal BannerConfig ParseBannerConfig(XElement bannerElement)
        {
            var config = new BannerConfig
            {
                Content = NullIfWhiteSpace(bannerElement.Element(nameof(BannerConfig.Content))?.Value),
                Type = NullIfWhiteSpace(bannerElement.Element(nameof(BannerConfig.Type))?.Value)
            };

            var dismissibleElement = bannerElement.Element(nameof(BannerConfig.Dismissible));
            if (dismissibleElement is not null && bool.TryParse(dismissibleElement.Value.Trim(), out var dismissible))
            {
                config.Dismissible = dismissible;
            }

            var colorElement = bannerElement.Element(nameof(BannerConfig.Color));
            if (colorElement is not null)
            {
                config.Color = new ColorPairConfig
                {
                    Light = NullIfWhiteSpace(colorElement.Element(nameof(ColorPairConfig.Light))?.Value),
                    Dark = NullIfWhiteSpace(colorElement.Element(nameof(ColorPairConfig.Dark))?.Value)
                };
            }

            return config;
        }

        /// <summary>
        /// Parses the Seo element from the MintlifyTemplate XML.
        /// </summary>
        /// <param name="seoElement">The SEO XML element.</param>
        /// <returns>A <see cref="SeoConfig"/> instance.</returns>
        internal SeoConfig ParseSeoConfig(XElement seoElement)
        {
            var config = new SeoConfig
            {
                Indexing = NullIfWhiteSpace(seoElement.Element(nameof(SeoConfig.Indexing))?.Value),
                Metatags = ParseNamedValues(seoElement.Element(nameof(SeoConfig.Metatags)), "Meta")
            };

            var trailingSlashElement = seoElement.Element(nameof(SeoConfig.TrailingSlash));
            if (trailingSlashElement is not null && bool.TryParse(trailingSlashElement.Value.Trim(), out var trailingSlash))
            {
                config.TrailingSlash = trailingSlash;
            }

            var organizationElement = seoElement.Element(nameof(SeoConfig.Organization));
            if (organizationElement is not null)
            {
                config.Organization = new SeoOrganizationConfig
                {
                    Id = NullIfWhiteSpace(organizationElement.Element(nameof(SeoOrganizationConfig.Id))?.Value),
                    Name = NullIfWhiteSpace(organizationElement.Element(nameof(SeoOrganizationConfig.Name))?.Value),
                    LegalName = NullIfWhiteSpace(organizationElement.Element(nameof(SeoOrganizationConfig.LegalName))?.Value),
                    Url = NullIfWhiteSpace(organizationElement.Element(nameof(SeoOrganizationConfig.Url))?.Value),
                    Logo = NullIfWhiteSpace(organizationElement.Element(nameof(SeoOrganizationConfig.Logo))?.Value),
                    SameAs = ParseDelimitedList(organizationElement.Element(nameof(SeoOrganizationConfig.SameAs))?.Value)
                };
            }

            var pathsElement = seoElement.Element(nameof(SeoConfig.Paths));
            if (pathsElement is not null)
            {
                config.Paths = [];
                foreach (var pathElement in pathsElement.Elements("Path"))
                {
                    var pathValue = NullIfWhiteSpace(pathElement.Attribute("Value")?.Value)
                        ?? NullIfWhiteSpace(pathElement.Attribute(nameof(SeoPathConfig.Path))?.Value);
                    if (pathValue is null)
                    {
                        continue;
                    }

                    config.Paths.Add(new SeoPathConfig
                    {
                        Path = pathValue,
                        Metatags = ParseNamedValues(pathElement.Element(nameof(SeoPathConfig.Metatags)), "Meta")
                    });
                }
            }

            return config;
        }

        /// <summary>
        /// Parses the Markdown element from the MintlifyTemplate XML.
        /// </summary>
        /// <param name="markdownElement">The markdown XML element.</param>
        /// <returns>A <see cref="MarkdownConfig"/> instance.</returns>
        internal MarkdownConfig ParseMarkdownConfig(XElement markdownElement)
        {
            var config = new MarkdownConfig
            {
                Instructions = ParseDelimitedList(markdownElement.Element(nameof(MarkdownConfig.Instructions))?.Value)
            };

            var schemaElement = markdownElement.Element(nameof(MarkdownConfig.Schema));
            if (schemaElement is not null && bool.TryParse(schemaElement.Value.Trim(), out var schema))
            {
                config.Schema = schema;
            }

            return config;
        }

        /// <summary>
        /// Parses the Packages element from the MintlifyTemplate XML.
        /// </summary>
        /// <param name="packagesElement">The packages XML element.</param>
        /// <returns>A <see cref="PackagesConfig"/> instance.</returns>
        internal PackagesConfig ParsePackagesConfig(XElement packagesElement)
        {
            var config = new PackagesConfig
            {
                Provider = NullIfWhiteSpace(packagesElement.Element(nameof(PackagesConfig.Provider))?.Value),
                Css = ParseDelimitedList(packagesElement.Element(nameof(PackagesConfig.Css))?.Value)
            };

            var ssrElement = packagesElement.Element(nameof(PackagesConfig.Ssr));
            if (ssrElement is not null && bool.TryParse(ssrElement.Value.Trim(), out var ssr))
            {
                config.Ssr = ssr;
            }

            var registriesElement = packagesElement.Element(nameof(PackagesConfig.Registries));
            if (registriesElement is not null)
            {
                config.Registries = new Dictionary<string, string>(StringComparer.Ordinal);
                foreach (var registryElement in registriesElement.Elements("Registry"))
                {
                    var scope = NullIfWhiteSpace(registryElement.Attribute("Scope")?.Value);
                    var url = NullIfWhiteSpace(registryElement.Attribute("Url")?.Value);
                    if (scope is not null && url is not null)
                    {
                        config.Registries[scope] = url;
                    }
                }
            }

            return config;
        }

        /// <summary>
        /// Parses an OpenAPI or AsyncAPI specification element.
        /// </summary>
        /// <param name="element">The OpenAPI or AsyncAPI XML element.</param>
        /// <returns>An <see cref="ApiSpecConfig"/> when source, directory, overlays, or nested specs are present; otherwise null.</returns>
        internal ApiSpecConfig? ParseApiSpecConfig(XElement element)
        {
            if (element.Element("Spec") is not null)
            {
                return CombineApiSpecs(element.Elements("Spec"));
            }

            return ParseSingleApiSpec(element);
        }

        /// <summary>
        /// Parses a GraphQL or MCP specification reference from an attribute or child element.
        /// </summary>
        /// <param name="parentElement">The parent XML element.</param>
        /// <param name="propertyName">The property name, used as both attribute and child element name.</param>
        /// <returns>A <see cref="SpecRefConfig"/> when present; otherwise null.</returns>
        internal SpecRefConfig? ParseSpecRefConfig(XElement parentElement, string propertyName)
        {
            var attributeValue = NullIfWhiteSpace(parentElement.Attribute(propertyName)?.Value);
            if (attributeValue is not null)
            {
                return new SpecRefConfig { Source = attributeValue };
            }

            var specElement = parentElement.Element(propertyName);
            if (specElement is null)
            {
                return null;
            }

            var source = NullIfWhiteSpace(specElement.Attribute(nameof(SpecRefConfig.Source))?.Value)
                ?? NullIfWhiteSpace(specElement.Value);
            var directory = NullIfWhiteSpace(specElement.Attribute(nameof(SpecRefConfig.Directory))?.Value)
                ?? NullIfWhiteSpace(specElement.Element(nameof(SpecRefConfig.Directory))?.Value);

            if (source is null && directory is null)
            {
                return null;
            }

            return new SpecRefConfig
            {
                Source = source,
                Directory = directory
            };
        }

        #endregion

        #region Private Methods

        private ApiSpecConfig? CombineApiSpecs(IEnumerable<XElement> elements)
        {
            var parsed = new List<ApiSpecConfig>();
            foreach (var element in elements)
            {
                var spec = ParseApiSpecConfig(element);
                if (spec is null)
                {
                    continue;
                }

                if (spec.Specs is not null)
                {
                    parsed.AddRange(spec.Specs);
                }
                else
                {
                    parsed.Add(spec);
                }
            }

            if (parsed.Count == 0)
            {
                return null;
            }

            if (parsed.Count == 1)
            {
                return parsed[0];
            }

            return new ApiSpecConfig { Specs = parsed };
        }

        private static ApiSpecConfig? ParseSingleApiSpec(XElement element)
        {
            var source = NullIfWhiteSpace(element.Attribute(nameof(ApiSpecConfig.Source))?.Value)
                ?? NullIfWhiteSpace(element.Element(nameof(ApiSpecConfig.Source))?.Value);
            if (source is null && !element.HasElements)
            {
                source = NullIfWhiteSpace(element.Value);
            }

            var directory = NullIfWhiteSpace(element.Attribute(nameof(ApiSpecConfig.Directory))?.Value)
                ?? NullIfWhiteSpace(element.Element(nameof(ApiSpecConfig.Directory))?.Value);

            var overlays = ParseDelimitedList(element.Element(nameof(ApiSpecConfig.Overlays))?.Value);
            foreach (var overlayElement in element.Elements("Overlay"))
            {
                var overlay = NullIfWhiteSpace(overlayElement.Value);
                if (overlay is null)
                {
                    continue;
                }

                overlays ??= [];
                overlays.Add(overlay);
            }

            if (source is null && directory is null && overlays is null)
            {
                return null;
            }

            return new ApiSpecConfig
            {
                Source = source,
                Directory = directory,
                Overlays = overlays
            };
        }

        private static void ApplyNavXmlAttributes(XElement element, NavigationItemBase item)
        {
            var directory = NullIfWhiteSpace(element.Attribute("Directory")?.Value)
                ?? NullIfWhiteSpace(element.Element("Directory")?.Value);
            if (directory is not null)
            {
                item.Directory = directory;
            }

            var hiddenAttr = element.Attribute("Hidden")?.Value;
            if (!string.IsNullOrWhiteSpace(hiddenAttr) && bool.TryParse(hiddenAttr, out var hidden))
            {
                item.Hidden = hidden;
            }

            var searchableAttr = element.Attribute("Searchable")?.Value;
            if (!string.IsNullOrWhiteSpace(searchableAttr) && bool.TryParse(searchableAttr, out var searchable))
            {
                item.Searchable = searchable;
            }

            var thumbnailElement = element.Element("Thumbnail");
            if (thumbnailElement is not null)
            {
                item.Thumbnail = new NavThumbnailConfig
                {
                    Appearance = NullIfWhiteSpace(thumbnailElement.Attribute("Appearance")?.Value)
                        ?? NullIfWhiteSpace(thumbnailElement.Element("Appearance")?.Value),
                    Background = NullIfWhiteSpace(thumbnailElement.Attribute("Background")?.Value)
                        ?? NullIfWhiteSpace(thumbnailElement.Element("Background")?.Value),
                    Eyebrow = NullIfWhiteSpace(thumbnailElement.Attribute("Eyebrow")?.Value)
                        ?? NullIfWhiteSpace(thumbnailElement.Element("Eyebrow")?.Value),
                    Preset = NullIfWhiteSpace(thumbnailElement.Attribute("Preset")?.Value)
                        ?? NullIfWhiteSpace(thumbnailElement.Element("Preset")?.Value),
                    Surface = NullIfWhiteSpace(thumbnailElement.Attribute("Surface")?.Value)
                        ?? NullIfWhiteSpace(thumbnailElement.Element("Surface")?.Value)
                };
            }
        }

        /// <summary>
        /// Parses the color of an anchor or dropdown from a <c>Color</c> attribute or a <c>&lt;Color&gt;</c> child element.
        /// </summary>
        /// <param name="element">The anchor or dropdown XML element.</param>
        /// <returns>The parsed <see cref="ColorPairConfig"/>, or <see langword="null"/> when no color is set.</returns>
        /// <remarks>
        /// A <c>Color</c> attribute applies one hex color to both light and dark mode and takes precedence over the element.
        /// The element sets each mode with <c>Light</c> and <c>Dark</c> attributes or child elements, or both modes with text.
        /// </remarks>
        /// <example>
        /// <code>
        /// &lt;Anchor Name="Blog" Href="/blog" Color="#419AC5" /&gt;
        /// &lt;Anchor Name="Docs" Href="/docs"&gt;&lt;Color Light="#419AC5" Dark="#3CD0E2" /&gt;&lt;/Anchor&gt;
        /// </code>
        /// </example>
        private ColorPairConfig? ParseNavColor(XElement element)
        {
            var colorAttr = NullIfWhiteSpace(element.Attribute("Color")?.Value);
            if (colorAttr is not null)
            {
                return colorAttr;
            }

            var colorElement = element.Element("Color");
            if (colorElement is null)
            {
                return null;
            }

            var light = NullIfWhiteSpace(colorElement.Attribute(nameof(ColorPairConfig.Light))?.Value)
                ?? NullIfWhiteSpace(colorElement.Element(nameof(ColorPairConfig.Light))?.Value);
            var dark = NullIfWhiteSpace(colorElement.Attribute(nameof(ColorPairConfig.Dark))?.Value)
                ?? NullIfWhiteSpace(colorElement.Element(nameof(ColorPairConfig.Dark))?.Value);
            if (light is not null || dark is not null)
            {
                return new ColorPairConfig { Light = light, Dark = dark };
            }

            var bothModes = colorElement.HasElements ? null : NullIfWhiteSpace(colorElement.Value);
            if (bothModes is null)
            {
                LogEmptyNavElement(colorElement, element, "Light or Dark color");
            }

            return bothModes;
        }

        /// <summary>
        /// Parses the icon of a navigation item from an <c>Icon</c> attribute and an optional <c>&lt;Icon&gt;</c> child element.
        /// </summary>
        /// <param name="element">The navigation item XML element.</param>
        /// <returns>The parsed <see cref="IconConfig"/>, or <see langword="null"/> when no icon is set.</returns>
        /// <remarks>
        /// The <c>Icon</c> attribute sets the name and takes precedence over the element's name. The element adds the
        /// <c>Library</c> (<c>fontawesome</c>/<c>lucide</c>/<c>tabler</c>) and <c>Style</c> as attributes or child elements,
        /// and can carry the name as a <c>Name</c> attribute, a <c>&lt;Name&gt;</c> child, or its text.
        /// </remarks>
        /// <example>
        /// <code>
        /// &lt;Tab Name="Learn" Icon="book-open" /&gt;
        /// &lt;Tab Name="Build"&gt;&lt;Icon Name="hammer" Library="lucide" /&gt;&lt;/Tab&gt;
        /// &lt;Group Name="Overview" Icon="house"&gt;&lt;Icon Style="duotone" /&gt;&lt;/Group&gt;
        /// </code>
        /// </example>
        private IconConfig? ParseNavIcon(XElement element)
        {
            var iconAttr = element.Attribute("Icon")?.Value;
            var iconElement = element.Element("Icon");
            if (iconElement is null)
            {
                return iconAttr;
            }

            var name = NullIfWhiteSpace(iconAttr)
                ?? NullIfWhiteSpace(iconElement.Attribute(nameof(IconConfig.Name))?.Value)
                ?? NullIfWhiteSpace(iconElement.Element(nameof(IconConfig.Name))?.Value)
                ?? (iconElement.HasElements ? null : NullIfWhiteSpace(iconElement.Value));
            if (name is null)
            {
                LogEmptyNavElement(iconElement, element, "Name");
                return iconAttr;
            }

            return new IconConfig
            {
                Name = name,
                Library = NullIfWhiteSpace(iconElement.Attribute(nameof(IconConfig.Library))?.Value)
                    ?? NullIfWhiteSpace(iconElement.Element(nameof(IconConfig.Library))?.Value),
                Style = NullIfWhiteSpace(iconElement.Attribute(nameof(IconConfig.Style))?.Value)
                    ?? NullIfWhiteSpace(iconElement.Element(nameof(IconConfig.Style))?.Value)
            };
        }

        /// <summary>
        /// Logs a <see cref="UnrecognizedNavigationElementWarningCode"/> warning for a recognized element that has no usable value.
        /// </summary>
        /// <param name="element">The empty element.</param>
        /// <param name="parentElement">The element that contains it.</param>
        /// <param name="requirement">The value the element needs, such as <c>Name</c>.</param>
        private void LogEmptyNavElement(XElement element, XElement parentElement, string requirement)
        {
            Log.LogWarning(null, UnrecognizedNavigationElementWarningCode, null, null, 0, 0, 0, 0,
                $"MintlifyTemplate: {DescribeTag(element)} inside {DescribeElement(parentElement)} has no {requirement} and was ignored.");
        }

        private static object? ParseContextualOption(XElement optionElement)
        {
            var title = NullIfWhiteSpace(optionElement.Attribute("Title")?.Value)
                ?? NullIfWhiteSpace(optionElement.Element("Title")?.Value);
            var description = NullIfWhiteSpace(optionElement.Attribute("Description")?.Value)
                ?? NullIfWhiteSpace(optionElement.Element("Description")?.Value);
            var href = NullIfWhiteSpace(optionElement.Attribute("Href")?.Value);
            var hrefElement = optionElement.Element("Href");

            if (title is null && description is null && href is null && hrefElement is null)
            {
                return NullIfWhiteSpace(optionElement.Value);
            }

            ContextualHrefConfig? hrefConfig = href;
            if (hrefElement is not null)
            {
                var query = new List<ContextualHrefQueryConfig>();
                foreach (var queryElement in hrefElement.Elements("Query"))
                {
                    var key = NullIfWhiteSpace(queryElement.Attribute("Key")?.Value);
                    var value = NullIfWhiteSpace(queryElement.Attribute("Value")?.Value)
                        ?? NullIfWhiteSpace(queryElement.Value);
                    if (key is not null)
                    {
                        query.Add(new ContextualHrefQueryConfig { Key = key, Value = value });
                    }
                }

                hrefConfig = new ContextualHrefConfig
                {
                    Base = NullIfWhiteSpace(hrefElement.Attribute("Base")?.Value)
                        ?? NullIfWhiteSpace(hrefElement.Value),
                    Query = query.Count == 0 ? null : query
                };
            }

            return new ContextualOptionConfig
            {
                Title = title,
                Description = description,
                Href = hrefConfig,
                Icon = NullIfWhiteSpace(optionElement.Attribute("Icon")?.Value)
                    ?? NullIfWhiteSpace(optionElement.Element("Icon")?.Value)
            };
        }

        private void AddParsedPageEntries(XElement pagesElement, List<object> pages)
        {
            var hasStructuredChildren = false;
            var hasGroups = false;
            foreach (var child in pagesElement.Elements())
            {
                switch (child.Name.LocalName)
                {
                    case "Groups":
                        hasGroups = true;
                        continue;
                    case "Group":
                        hasGroups = true;
                        LogUnrecognizedElement(child, pagesElement,
                            $"Wrap it in <Groups>: <{pagesElement.Name.LocalName}><Groups><Group Name=\"...\">...</Group></Groups></{pagesElement.Name.LocalName}>.");
                        continue;
                }

                if (!IsPageEntryElement(child))
                {
                    LogUnrecognizedElement(child, pagesElement,
                        "Recognized children are <Groups>, <Page>, <Link>, <SourceRef>, and elements with Type=\"link\".");
                    continue;
                }

                var entry = ParsePageEntry(child);
                if (entry is null)
                {
                    continue;
                }

                hasStructuredChildren = true;
                pages.Add(entry);
            }

            if (hasStructuredChildren || hasGroups)
            {
                var ignoredText = string.Concat(pagesElement.Nodes().OfType<XText>().Select(text => text.Value)).Trim();
                if (ignoredText.Length > 0)
                {
                    Log.LogWarning(null, UnrecognizedNavigationElementWarningCode, null, null, 0, 0, 0, 0,
                        $"MintlifyTemplate: the text '{ignoredText}' inside {DescribeElement(pagesElement)} was ignored because it also contains child elements. Use <Page> elements for pages that sit alongside <Groups>.");
                }

                return;
            }

            if (string.IsNullOrWhiteSpace(pagesElement.Value))
            {
                return;
            }

            foreach (var page in pagesElement.Value.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var trimmedPage = page.Trim();
                if (!string.IsNullOrWhiteSpace(trimmedPage))
                {
                    pages.Add(trimmedPage);
                }
            }
        }

        private static object? ParsePageEntry(XElement element)
        {
            var name = element.Name.LocalName;
            if (name is "Link" || string.Equals(element.Attribute("Type")?.Value, "link", StringComparison.OrdinalIgnoreCase))
            {
                var href = NullIfWhiteSpace(element.Attribute("Href")?.Value)
                    ?? NullIfWhiteSpace(element.Element("Href")?.Value);
                var title = NullIfWhiteSpace(element.Attribute("Title")?.Value)
                    ?? NullIfWhiteSpace(element.Element("Title")?.Value)
                    ?? NullIfWhiteSpace(element.Value);
                if (href is null && title is null)
                {
                    return null;
                }

                return new NavigationLinkConfig
                {
                    Href = href,
                    Title = title
                };
            }

            if (name is "SourceRef")
            {
                var sourceRef = NullIfWhiteSpace(element.Attribute("SourceRef")?.Value)
                    ?? NullIfWhiteSpace(element.Value);
                return sourceRef is null ? null : new SourceRefConfig { SourceRef = sourceRef };
            }

            if (name is "Page")
            {
                var sourceRef = NullIfWhiteSpace(element.Attribute("SourceRef")?.Value);
                if (sourceRef is not null)
                {
                    return new SourceRefConfig { SourceRef = sourceRef };
                }

                var pageName = NullIfWhiteSpace(element.Value);
                return pageName;
            }

            return null;
        }

        /// <summary>
        /// Determines whether an element is one <see cref="ParsePageEntry(XElement)"/> knows how to read.
        /// </summary>
        /// <param name="element">The child element of a <c>&lt;Pages&gt;</c> element.</param>
        /// <returns><see langword="true"/> for <c>Page</c>, <c>Link</c>, <c>SourceRef</c>, and elements with <c>Type="link"</c>.</returns>
        private static bool IsPageEntryElement(XElement element)
        {
            return element.Name.LocalName is "Page" or "Link" or "SourceRef"
                || string.Equals(element.Attribute("Type")?.Value, "link", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Describes an element for a warning message, including its <c>Name</c> attribute and, for unnamed
        /// elements, the nearest named ancestor.
        /// </summary>
        /// <param name="element">The element to describe.</param>
        /// <returns>A description such as <c>&lt;Tab Name="Learn"&gt;</c> or <c>&lt;Pages&gt; in &lt;Tab Name="Learn"&gt;</c>.</returns>
        private static string DescribeElement(XElement element)
        {
            if (element.Attribute("Name") is not null)
            {
                return DescribeTag(element);
            }

            var parent = element.Parent;
            return parent is null || parent.Parent is null && parent.Name.LocalName == "root"
                ? DescribeTag(element)
                : $"{DescribeTag(element)} in {DescribeElement(parent)}";
        }

        /// <summary>
        /// Describes a single element tag for a warning message.
        /// </summary>
        /// <param name="element">The element to describe.</param>
        /// <returns>The tag with its <c>Name</c> attribute when present, such as <c>&lt;Group Name="Overview"&gt;</c>.</returns>
        private static string DescribeTag(XElement element)
        {
            var name = NullIfWhiteSpace(element.Attribute("Name")?.Value);
            return name is null ? $"<{element.Name.LocalName}>" : $"<{element.Name.LocalName} Name=\"{name}\">";
        }

        /// <summary>
        /// Returns the item elements of a collection wrapper such as <c>&lt;Tabs&gt;</c> or <c>&lt;Groups&gt;</c>,
        /// warning about any other child element because it will not reach docs.json.
        /// </summary>
        /// <param name="collectionElement">The collection wrapper element.</param>
        /// <param name="itemName">The only child element name the collection holds, such as <c>Tab</c>.</param>
        /// <returns>The child elements named <paramref name="itemName"/>.</returns>
        private IEnumerable<XElement> GetCollectionItems(XElement collectionElement, string itemName)
        {
            foreach (var child in collectionElement.Elements())
            {
                if (child.Name.LocalName != itemName)
                {
                    LogUnrecognizedElement(child, collectionElement,
                        $"Only <{itemName}> elements are recognized inside <{collectionElement.Name.LocalName}>.");
                }
            }

            return collectionElement.Elements(itemName);
        }

        /// <summary>
        /// Logs a <see cref="UnrecognizedNavigationElementWarningCode"/> warning for an element that was left out of docs.json.
        /// </summary>
        /// <param name="element">The ignored element.</param>
        /// <param name="parentElement">The element that contains it.</param>
        /// <param name="guidance">A sentence explaining the supported form.</param>
        private void LogUnrecognizedElement(XElement element, XElement parentElement, string guidance)
        {
            Log.LogWarning(null, UnrecognizedNavigationElementWarningCode, null, null, 0, 0, 0, 0,
                $"MintlifyTemplate: {DescribeTag(element)} inside {DescribeElement(parentElement)} is not supported there and was ignored. {guidance}");
        }

        /// <summary>
        /// Warns about every child element of a navigation element that the parser does not read.
        /// </summary>
        /// <param name="element">The navigation element, such as a <c>&lt;Tab&gt;</c>.</param>
        /// <param name="recognizedChildren">The child element names the parser reads for this element.</param>
        /// <remarks>
        /// A misplaced <c>&lt;Groups&gt;</c> or <c>&lt;Group&gt;</c> gets the canonical <c>&lt;Pages&gt;&lt;Groups&gt;</c> form
        /// as guidance, because every navigation level nests groups the same way.
        /// </remarks>
        private void WarnOnUnrecognizedChildren(XElement element, HashSet<string> recognizedChildren)
        {
            foreach (var child in element.Elements())
            {
                var childName = child.Name.LocalName;
                if (recognizedChildren.Contains(childName))
                {
                    continue;
                }

                var parentName = element.Name.LocalName;
                var guidance = childName is "Groups" or "Group"
                    ? $"Wrap groups in <Pages>: <{parentName}><Pages><Groups><Group Name=\"...\">...</Group></Groups></Pages></{parentName}>."
                    : $"Recognized child elements of <{parentName}> are {string.Join(", ", recognizedChildren.Order(StringComparer.Ordinal).Select(name => $"<{name}>"))}.";
                LogUnrecognizedElement(child, element, guidance);
            }
        }

        private static CodeblocksConfig? ParseCodeblocksConfig(XElement element)
        {
            if (!element.HasElements)
            {
                var theme = NullIfWhiteSpace(element.Value);
                return theme is null ? null : new CodeblocksConfig { Theme = theme };
            }

            var config = new CodeblocksConfig();
            var themeElement = element.Element("Theme");
            if (themeElement is not null)
            {
                if (themeElement.HasElements)
                {
                    config.ThemePair = new ThemePairConfig
                    {
                        Light = NullIfWhiteSpace(themeElement.Element(nameof(ThemePairConfig.Light))?.Value),
                        Dark = NullIfWhiteSpace(themeElement.Element(nameof(ThemePairConfig.Dark))?.Value)
                    };
                }
                else
                {
                    config.Theme = NullIfWhiteSpace(themeElement.Value);
                }
            }

            var languagesElement = element.Element("Languages");
            if (languagesElement is not null)
            {
                var custom = ParseDelimitedList(languagesElement.Element("Custom")?.Value);
                if (custom is null)
                {
                    custom = [];
                    foreach (var customElement in languagesElement.Elements("Custom"))
                    {
                        var path = NullIfWhiteSpace(customElement.Value);
                        if (path is not null)
                        {
                            custom.Add(path);
                        }
                    }

                    if (custom.Count == 0)
                    {
                        custom = null;
                    }
                }

                if (custom is not null)
                {
                    config.Languages = new CodeblockLanguagesConfig { Custom = custom };
                }
            }

            if (config.Theme is null && config.ThemePair is null && config.Languages is null)
            {
                return null;
            }

            return config;
        }

        private static readonly char[] ListDelimiters = { ';', ',' };

        private static List<string>? ParseDelimitedList(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
            {
                return null;
            }

            var parts = value.Split(ListDelimiters, StringSplitOptions.RemoveEmptyEntries);
            List<string>? items = null;
            foreach (var part in parts)
            {
                var trimmed = part.Trim();
                if (trimmed.Length == 0)
                {
                    continue;
                }

                items ??= [];
                items.Add(trimmed);
            }

            return items;
        }

        private static Dictionary<string, string>? ParseNamedValues(XElement? parent, string childName)
        {
            if (parent is null)
            {
                return null;
            }

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var child in parent.Elements(childName))
            {
                var name = NullIfWhiteSpace(child.Attribute("Name")?.Value);
                var value = NullIfWhiteSpace(child.Attribute("Value")?.Value) ?? NullIfWhiteSpace(child.Value);
                if (name is not null && value is not null)
                {
                    values[name] = value;
                }
            }

            return values.Count == 0 ? null : values;
        }

        private static string? NullIfWhiteSpace(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        #endregion
#endif

    }

}