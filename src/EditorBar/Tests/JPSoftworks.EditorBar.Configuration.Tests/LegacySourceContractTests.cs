// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using System.Drawing;
using System.Reflection;
using JPSoftworks.EditorBar.Configuration;
using JPSoftworks.EditorBar.Configuration.Migration;
using JPSoftworks.EditorBar.Options;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Xunit;

namespace JPSoftworks.EditorBar.Configuration.Tests;

public sealed class LegacySourceContractTests
{
    [Fact]
    public void EveryPersistedModelPropertyHasExactlyOneMigrationEntry()
    {
        var model = ReadClass("GeneralOptionsModel");
        var properties = PersistedProperties(model).ToArray();
        Assert.Equal(
            properties.Select(property => property.Identifier.ValueText).OrderBy(name => name),
            LegacySettingsCatalog.Settings.Select(setting => setting.Name).OrderBy(name => name));
        Assert.Equal(69, properties.Length);
        Assert.Equal(LegacySettingsCatalog.Settings.Length, LegacySettingsCatalog.ByName.Count);
    }

    [Fact]
    public void EveryProfilePropertyAndAliasMatchesTheActualLegacyCopyContract()
    {
        var profile = ReadClass("GeneralOptionPageSettings");
        var properties = PersistedProperties(profile);
        var definitions = LegacySettingsCatalog.Settings.Where(setting => setting.ProfileName != null).ToArray();
        Assert.Equal(
            properties.Select(property => property.Identifier.ValueText).OrderBy(name => name),
            definitions.Select(setting => setting.ProfileName!).OrderBy(name => name));

        var copyMethod = profile.Members.OfType<MethodDeclarationSyntax>().Single(method => method.Identifier.ValueText == "CopyFromModel");
        var assignments = copyMethod.DescendantNodes().OfType<AssignmentExpressionSyntax>()
            .ToDictionary(
                assignment => ((MemberAccessExpressionSyntax)assignment.Left).Name.Identifier.ValueText,
                assignment => ((MemberAccessExpressionSyntax)assignment.Right).Name.Identifier.ValueText);

        foreach (var setting in definitions)
        {
            Assert.Equal(setting.Name, assignments[setting.ProfileName!]);
        }
    }

    [Fact]
    public void FrozenDefaultsMatchActualLegacyConstructorInitializers()
    {
        // Compile only the existing declarations/default expressions, not BaseOptionModel or any VS services.
        // This detects drift without replacing the source defaults with hand-written test doubles.
        var model = ReadClass("GeneralOptionsModel");
        var properties = PersistedProperties(model).Select(property => CleanDeclaration(property.WithAttributeLists(default)));
        var colorFields = model.Members.OfType<FieldDeclarationSyntax>()
            .Where(field => field.Declaration.Type.ToString() == "Color" && field.Modifiers.Any(SyntaxKind.StaticKeyword))
            .Select(field => CleanDeclaration(field.WithAttributeLists(default)));
        var launcher = ReadClass("Launcher");
        var constants = launcher.Members.OfType<FieldDeclarationSyntax>()
            .Where(field => field.Modifiers.Any(SyntaxKind.ConstKeyword))
            .Select(field => CleanDeclaration(field.WithAttributeLists(default)));
        var text = "#nullable enable\nusing System; using System.Drawing; using JPSoftworks.EditorBar.Options;\n" +
            "public sealed class LegacyDefaults {\n" + string.Join("\n", colorFields.Concat(properties)) + "\n}\n" +
            "internal static class Launcher {\n" + string.Join("\n", constants) + "\n}\n";
        var references = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Append(typeof(BarPosition).Assembly.Location)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(path => MetadataReference.CreateFromFile(path));
        var compilation = CSharpCompilation.Create(
            "LegacyDefaultsContract",
            new[] { CSharpSyntaxTree.ParseText(text) },
            references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));
        using var assemblyStream = new MemoryStream();
        var emitted = compilation.Emit(assemblyStream);
        Assert.True(emitted.Success, string.Join(Environment.NewLine, emitted.Diagnostics));
        var type = Assembly.Load(assemblyStream.ToArray()).GetType("LegacyDefaults")!;
        var instance = Activator.CreateInstance(type)!;

        foreach (var setting in LegacySettingsCatalog.Settings)
        {
            var property = type.GetProperty(setting.Name)!;
            Assert.Equal(setting.ValueType, property.PropertyType);
            Assert.Equal(property.GetValue(instance), setting.DefaultValue);
        }
    }

    [Fact]
    public void EverySettingHasAnExplicitDestinationScopeAndPage()
    {
        foreach (var setting in LegacySettingsCatalog.Settings)
        {
            Assert.False(string.IsNullOrWhiteSpace(setting.Destination));
            Assert.False(string.IsNullOrWhiteSpace(setting.OptionsPage));
        }

        Assert.Equal(ConfigurationScope.ApplicationState, LegacySettingsCatalog.ByName["VsixVersion"].Scope);
        Assert.Equal(ConfigurationScope.MigrationMetadata, LegacySettingsCatalog.ByName["Version"].Scope);
        Assert.Equal(ConfigurationScope.Machine, LegacySettingsCatalog.ByName["DebugMode"].Scope);
        Assert.Equal(ConfigurationScope.Portable, LegacySettingsCatalog.ByName["Enabled"].Scope);
    }

    private static string CleanDeclaration(SyntaxNode declaration)
    {
        return declaration.ReplaceTrivia(declaration.DescendantTrivia(), static (_, _) => default).NormalizeWhitespace().ToFullString();
    }

    private static ClassDeclarationSyntax ReadClass(string name)
    {
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "LegacySource", name + ".cs"));
        return CSharpSyntaxTree.ParseText(source).GetRoot().DescendantNodes()
            .OfType<ClassDeclarationSyntax>().Single(declaration => declaration.Identifier.ValueText == name);
    }

    private static IEnumerable<PropertyDeclarationSyntax> PersistedProperties(ClassDeclarationSyntax declaration)
    {
        return declaration.Members.OfType<PropertyDeclarationSyntax>()
            .Where(property => property.Modifiers.Any(SyntaxKind.PublicKeyword) &&
                property.AccessorList?.Accessors.Any(accessor => accessor.IsKind(SyntaxKind.SetAccessorDeclaration)) == true);
    }
}
