// ------------------------------------------------------------
// Copyright (c) Jiří Polášek. All rights reserved.
// ------------------------------------------------------------

#nullable enable

using JPSoftworks.EditorBar.Services.StructureProviders.Outline.Parsing;

namespace JPSoftworks.EditorBar.Worker;

internal static class SymbolQueries
{
    private const string Python = """
        (class_definition name: (identifier) @name) @class
        (function_definition name: (identifier) @name) @function
        """;

    private const string Script = """
        (class_declaration name: (_) @name) @class
        (function_declaration name: (identifier) @name) @function
        (generator_function_declaration name: (identifier) @name) @function
        (method_definition name: (_) @name) @method
        (variable_declarator name: (identifier) @name value: [(arrow_function) (function_expression) (generator_function)]) @function
        (variable_declarator name: (identifier) @name value: (class)) @class
        (pair key: (_) @name value: [(arrow_function) (function_expression)]) @method
        """;

    private const string JavaScript = Script + "\n" + """
        (field_definition property: (_) @name value: [(arrow_function) (function_expression)]) @method
        """;

    private const string TypeScript = Script + "\n" + """
        (abstract_class_declaration name: (_) @name) @class
        (interface_declaration name: (_) @name) @interface
        (method_signature name: (_) @name) @method
        (abstract_method_signature name: (_) @name) @method
        (property_signature name: (_) @name) @property
        (public_field_definition name: (_) @name value: [(arrow_function) (function_expression)]) @method
        (function_signature name: (identifier) @name) @function
        (type_alias_declaration name: (_) @name) @type
        (enum_declaration name: (_) @name) @enum
        (internal_module name: (_) @name) @namespace
        """;

    private const string Bash = """
        (function_definition name: (_) @name) @function
        """;

    private const string CFamily = """
        (struct_specifier name: (_) @name) @struct
        (union_specifier name: (_) @name) @struct
        (enum_specifier name: (_) @name) @enum
        (enumerator name: (_) @name) @constant
        (type_definition declarator: (_) @name) @type
        (function_definition declarator: (_) @name) @function
        (field_declaration declarator: (_) @name) @field
        (declaration declarator: (_) @name) @field
        """;

    private const string Cpp = CFamily + "\n" + """
        (namespace_definition name: (_) @name) @namespace
        (class_specifier name: (_) @name) @class
        (alias_declaration name: (_) @name) @type
        """;

    private const string C = CFamily + "\n" + """
        (preproc_def name: (identifier) @name) @constant
        (preproc_function_def name: (identifier) @name) @function
        """;

    private const string Css = """
        (rule_set (selectors) @name) @rule
        (media_statement (block) @body) @rule
        (supports_statement (block) @body) @rule
        (keyframes_statement (keyframes_name) @name) @rule
        """;

    private const string Go = """
        (type_spec name: (_) @name) @type
        (type_alias name: (_) @name) @type
        (function_declaration name: (_) @name) @function
        (method_declaration name: (_) @name) @method
        (method_elem name: (_) @name) @method
        """;

    private const string Html = """
        (element (start_tag (tag_name) @name)) @element
        (element (self_closing_tag (tag_name) @name)) @element
        (script_element (start_tag (tag_name) @name)) @element
        (style_element (start_tag (tag_name) @name)) @element
        """;

    private const string Java = """
        (class_declaration name: (_) @name) @class
        (record_declaration name: (_) @name) @class
        (interface_declaration name: (_) @name) @interface
        (annotation_type_declaration name: (_) @name) @interface
        (annotation_type_element_declaration name: (_) @name) @method
        (enum_declaration name: (_) @name) @enum
        (constructor_declaration name: (_) @name) @method
        (compact_constructor_declaration name: (_) @name) @method
        (method_declaration name: (_) @name) @method
        """;

    private const string Php = """
        (namespace_definition name: (_) @name) @namespace
        (class_declaration name: (_) @name) @class
        (interface_declaration name: (_) @name) @interface
        (trait_declaration name: (_) @name) @class
        (enum_declaration name: (_) @name) @enum
        (function_definition name: (_) @name) @function
        (method_declaration name: (_) @name) @method
        """;

    private const string Ruby = """
        (module name: (_) @name) @namespace
        (class name: (_) @name) @class
        (method name: (_) @name) @method
        (singleton_method name: (_) @name) @method
        """;

    private const string Rust = """
        (mod_item name: (_) @name) @namespace
        (struct_item name: (_) @name) @struct
        (union_item name: (_) @name) @struct
        (enum_item name: (_) @name) @enum
        (trait_item name: (_) @name) @interface
        (impl_item type: (_) @name) @class
        (type_item name: (_) @name) @type
        (function_item name: (_) @name) @function
        (function_signature_item name: (_) @name) @method
        """;

    public static (string Language, string Query) For(OutlineFormat format) => format switch
    {
        OutlineFormat.Python => ("python", Python),
        OutlineFormat.JavaScript => ("javascript", JavaScript),
        OutlineFormat.TypeScript => ("typescript", TypeScript),
        OutlineFormat.Tsx => ("tsx", TypeScript),
        OutlineFormat.Bash => ("bash", Bash),
        OutlineFormat.C => ("c", C),
        OutlineFormat.Cpp => ("cpp", Cpp),
        OutlineFormat.Css => ("css", Css),
        OutlineFormat.Go => ("go", Go),
        OutlineFormat.Html or OutlineFormat.Vue => ("html", Html),
        OutlineFormat.Svelte => ("html", Html + "\n(text) @block"),
        OutlineFormat.Razor => ("razor", RazorSymbols.Query),
        OutlineFormat.Java => ("java", Java),
        OutlineFormat.Php => ("php", Php),
        OutlineFormat.Ruby => ("ruby", Ruby),
        OutlineFormat.Rust => ("rust", Rust),
        _ => throw new ArgumentOutOfRangeException(nameof(format))
    };

    public static OutlineKind GetKind(string capture) => capture switch
    {
        "function" => OutlineKind.Function,
        "method" => OutlineKind.Method,
        "class" => OutlineKind.Class,
        "interface" => OutlineKind.Interface,
        "type" => OutlineKind.TypeAlias,
        "enum" => OutlineKind.Enum,
        "namespace" => OutlineKind.Namespace,
        "property" => OutlineKind.Property,
        "struct" => OutlineKind.Struct,
        "rule" => OutlineKind.CssRule,
        "field" => OutlineKind.Field,
        "constant" => OutlineKind.Constant,
        "element" => OutlineKind.Element,
        _ => throw new InvalidDataException()
    };
}
