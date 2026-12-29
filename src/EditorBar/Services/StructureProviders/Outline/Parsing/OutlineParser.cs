// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.IO;
using System.Threading;
using Microsoft.CodeAnalysis.Text;

namespace JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

internal static class OutlineParser
{
    public const int MaxLength = 2 * 1024 * 1024;
    internal const int MaxNodes = OutlineProtocol.MaxNodes;

    // Existing Roslyn and XML breadcrumbs stay on their specialized providers.
    internal static OutlineFormat? GetWindowFormat(string path, string? contentType = null) =>
        Path.GetExtension(path)?.ToLowerInvariant() switch
        {
            ".cs" => OutlineFormat.CSharp,
            ".vb" => OutlineFormat.VisualBasic,
            ".xml" or ".xaml" or ".axaml" or ".xsd" or ".xsl" or ".xslt" or ".resx" or ".svg" or
                ".csproj" or ".vbproj" or ".fsproj" or ".vcxproj" or ".shproj" or ".sqlproj" or ".wixproj" or
                ".proj" or ".props" or ".targets" or ".projitems" or ".pubxml" or ".slnx" or ".nuspec" or
                ".vsixmanifest" or ".appxmanifest" => OutlineFormat.Xml,
            _ => GetFormat(path, contentType) ?? (IsXml(contentType) ? OutlineFormat.Xml : null)
        };

    private static bool IsXml(string? contentType) => contentType?.ToLowerInvariant() is "xml" or "xaml" or "msbuild";

    public static OutlineFormat? GetFormat(string? path, string? contentType = null)
    {
        if (path is null or "")
        {
            return null;
        }

        // VS can open components, especially standalone Svelte files, in the XML editor.
        string? extension = Path.GetExtension(path)?.ToLowerInvariant();
        OutlineFormat? component = extension switch
        {
            ".razor" or ".cshtml" => OutlineFormat.Razor,
            ".vue" => OutlineFormat.Vue,
            ".svelte" => OutlineFormat.Svelte,
            _ => null
        };
        if (component.HasValue || IsXml(contentType))
        {
            return component;
        }

        var file = Path.GetFileName(path);
        if (file.Equals("CMakeLists.txt", StringComparison.OrdinalIgnoreCase) ||
            file.EndsWith(".cmake.in", StringComparison.OrdinalIgnoreCase))
        {
            return OutlineFormat.CMake;
        }

        if (file.EndsWith(".dockerignore", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        if (file.Equals("Dockerfile", StringComparison.OrdinalIgnoreCase) ||
            file.Equals("Containerfile", StringComparison.OrdinalIgnoreCase) ||
            file.StartsWith("Dockerfile.", StringComparison.OrdinalIgnoreCase) ||
            file.StartsWith("Containerfile.", StringComparison.OrdinalIgnoreCase))
        {
            return OutlineFormat.Dockerfile;
        }

        return extension switch
        {
            ".csx" => OutlineFormat.CSharpScript,
            ".fs" or ".fsi" or ".fsx" or ".fsscript" => OutlineFormat.FSharp,
            ".cmake" => OutlineFormat.CMake,
            ".dockerfile" or ".containerfile" => OutlineFormat.Dockerfile,
            ".proto" => OutlineFormat.Protobuf,
            ".blood" => OutlineFormat.Blood,
            ".bicep" or ".bicepparam" => OutlineFormat.Bicep,
            ".c" => OutlineFormat.C,
            ".h" when string.Equals(contentType, "C", StringComparison.OrdinalIgnoreCase) => OutlineFormat.C,
            ".cpp" or ".cc" or ".cxx" or ".c++" or ".ixx" or ".cppm" or
                ".h" or ".hpp" or ".hh" or ".hxx" or ".h++" or ".inl" or ".ipp" or ".tpp" => OutlineFormat.Cpp,
            ".html" or ".htm" or ".shtml" => OutlineFormat.Html,
            ".py" or ".pyw" or ".pyi" => OutlineFormat.Python,
            ".js" or ".jsx" or ".mjs" or ".cjs" => OutlineFormat.JavaScript,
            ".ts" or ".mts" or ".cts" => OutlineFormat.TypeScript,
            ".tsx" => OutlineFormat.Tsx,
            ".sh" or ".bash" => OutlineFormat.Bash,
            ".css" => OutlineFormat.Css,
            ".scss" => OutlineFormat.Scss,
            ".less" => OutlineFormat.Less,
            ".go" => OutlineFormat.Go,
            ".java" => OutlineFormat.Java,
            ".php" => OutlineFormat.Php,
            ".rb" => OutlineFormat.Ruby,
            ".rs" => OutlineFormat.Rust,
            ".yaml" or ".yml" => OutlineFormat.Yaml,
            ".ps1" or ".psm1" => OutlineFormat.PowerShell,
            ".psd1" => OutlineFormat.PowerShellData,
            ".sql" or ".ddl" or ".tsql" or ".pgsql" or ".psql" or ".mysql" => SqlDialect.FromFile(path, contentType),
            ".md" or ".markdown" => OutlineFormat.Markdown,
            ".json" or ".jsonc" => OutlineFormat.Json,
            ".ini" => OutlineFormat.Ini,
            ".toml" => OutlineFormat.Toml,
            ".editorconfig" or ".globalconfig" => OutlineFormat.EditorConfig,
            _ => contentType?.ToLowerInvariant() switch
            {
                "vs-markdown" or "markdown" => OutlineFormat.Markdown,
                "json" or "jsonc" => OutlineFormat.Json,
                "toml" or "code++.toml" => OutlineFormat.Toml,
                _ => null
            }
        };
    }

    internal static bool NeedsLocate(OutlineFormat format, OutlineNode root, OutlineNode? symbol, bool fromCaret)
    {
        // PowerShell data files enumerate sibling keys before visiting their nested values.
        return root.IsTruncated && (symbol == null || (fromCaret && (symbol.IsTruncated || format == OutlineFormat.PowerShellData)));
    }

    public static OutlineNode Parse(OutlineFormat format, string text, CancellationToken cancellationToken = default) =>
        Parse(format, text, cancellationToken, null);

    internal static OutlineNode Parse(OutlineFormat format, string text, CancellationToken cancellationToken, int? locatePosition)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var root = new OutlineNode(string.Empty, OutlineKind.Section, default, 0, text.Length);
        if (text.Length > MaxLength)
        {
            return root;
        }

        switch (format)
        {
            case OutlineFormat.CMake:
                CMakeOutlineParser.Parse(text, root, cancellationToken, locatePosition);
                break;
            case OutlineFormat.Dockerfile:
                DockerfileOutlineParser.Parse(text, root, cancellationToken, locatePosition);
                break;
            case OutlineFormat.Blood:
                new BloodOutlineParser(text, cancellationToken, locatePosition).Parse(root);
                break;
            case OutlineFormat.Protobuf:
                ProtobufOutlineParser.Parse(text, root, cancellationToken, locatePosition);
                break;
            case OutlineFormat.Bicep:
                BicepOutlineParser.Parse(text, root, cancellationToken, locatePosition);
                break;
            case OutlineFormat.Scss:
            case OutlineFormat.Less:
                StylesheetOutlineParser.Parse(text, root, format, cancellationToken, locatePosition);
                break;
            case OutlineFormat.FSharp:
                FSharpOutlineParser.Parse(text, root, cancellationToken, locatePosition);
                break;
            case OutlineFormat.Xml:
                XmlOutlineParser.Parse(text, root, cancellationToken);
                break;
            case OutlineFormat.Json:
                new JsonOutlineParser(text, cancellationToken, locatePosition).Parse(root);
                break;
            case OutlineFormat.Markdown:
                MarkdownOutlineParser.Parse(text, root, cancellationToken, locatePosition);
                break;
            case OutlineFormat.Ini:
            case OutlineFormat.Toml:
            case OutlineFormat.EditorConfig:
                ConfigurationOutlineParser.Parse(SourceText.From(text), root, format, cancellationToken, locatePosition);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(format));
        }

        return root;
    }
}
