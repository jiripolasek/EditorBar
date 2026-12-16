**Editor Bar** adds file and code breadcrumbs to Visual Studio 2022 and 2026. See the path from your solution to the current file. As you move the cursor, the bar follows the current type or member in C# and VB&period;NET, or the current node in XML.

![Visual Studio 2026 with Editor Bar below the document tabs showing Find(int) in Orders.cs. Solution Explorer highlights Orders.cs in the Web project under Services.](screenshot.png)

## Features

- **Breadcrumb navigation**
  - Show the solution, project, folders and file name. Outside a solution, show the parent folder.
  - Follow the cursor to a type or member in **C#** and **VB&period;NET**, or a node in **XML**.
  - Browse child items and use context menus on breadcrumbs, including solution folders and folders opened without a solution.

- **File and member search**
  - Filter files, types and members by name or with `*` and `?` wildcards.
  - Choose a tree or a flat list as the default view. Right-click a result for more commands.
  - Show the filter box immediately or when you start typing. It follows the Visual Studio theme.

- **Quick actions**
  - Copy a full or relative path, or locate the file in Solution Explorer.
  - Open the file in your default or custom external editor, or open its folder in File Explorer or a terminal.
  - Switch the active target framework for IntelliSense in multi-targeted projects.

- **Layouts and appearance**
  - Assign layouts by extension, file name, wildcard pattern or Visual Studio content type.
  - Stack **Normal** or **Compact** rows above or below the editor or beside the zoom control.
  - Arrange breadcrumbs, file labels and actions. Choose which items move to the overflow menu first.
  - Set separate colors for light and dark editors.

- **Settings sync and backup**
  - Sync layouts, file type rules and preferences through Visual Studio or transfer them as JSON.
  - Keep external tools and diagnostics settings separate on each device.

- **Visual Studio integration**
  - Toggle Editor Bar from the toolbar or with a keyboard shortcut. Assign shortcuts to focus specific breadcrumbs.
  - Replay the **What's New** tour from **View > Editor Bar**.
  - Editor Bar stays hidden in ReSharper tool windows such as the Stack Trace Explorer.

## Find a file or jump to a member

![Editor Bar showing the Web project, Services folder, Orders.cs file, Orders class and Find(int) method.](breadcrumbs.png)

Click a breadcrumb and start typing to filter the list.

- **Find a file.** Click the project (`Web`) and type `Edit.razor`. The folder tree lets you distinguish `Pages/Roles/Edit.razor` from `Pages/Users/Edit.razor`. Click a folder to narrow the search.
- **Browse types.** Click the file name (`Orders.cs`) to see the types declared in that file.
- **Jump to a member.** Click the class (`Orders`) and type `FindBy`. Use the arrow keys to select `FindByDate` and press **Enter** to jump to its definition.

![On Editor Bar, the Web project breadcrumb opens a file search showing Edit.razor under Roles and Users. The Orders class breadcrumb opens a member search with FindByDate selected.](dropdown.png)

Use `*` to match any number of characters or `?` to match one. When browsing files, open **More options** to switch between **Tree results** and **List results**.

Editor Bar also recognizes C# 15 unions and extension indexers in compatible versions of Visual Studio 2026.

## Quick actions

Right-click the file name to copy its full or relative path. Use the buttons on the bar to locate the file in Solution Explorer, open it in your default or custom editor, or open its folder in File Explorer or a terminal.

If your project targets multiple frameworks, use the project breadcrumb to switch the active framework for IntelliSense.

Right-click empty space on any row to open the **Options** menu. Position and display changes apply to the row you clicked.

## Customize your layout in 5.0

You can stack rows for any file type and set the size of each row independently.

In this C# example, the first row shows the file path and quick actions. A compact second row shows the current type and member.

![The path to Orders.cs on the first row and a compact second row for Orders and Find(int).](stacked-rows.png)

1. Open a C# file and choose **View > Editor Bar > Options**.
2. If the layout is shared, select **Customize .cs files** to make an independent copy.
3. In **Editor bars**, select **Add row** on the top editor bar. Set the new row's **Size** to **Compact** and drag the **Structure** tile onto it. Leave **Location** on the first row.
4. To share the layout with C# scripts, open **File types** and change the `.cs` rule to `.cs, .csx`.
5. Select **Apply**.

![Editor Bar Settings showing the two-row layout shared by .cs and .csx files.](editor-bar-settings.png)

### Choose which files use a layout

In **File types**, choose **File name** to mix extensions, exact names and patterns such as `.cs, Dockerfile, appsettings*.json`. Choose **Content type** to match a Visual Studio editor type. Press **Ctrl+Space** for suggestions.

To hide the bar in generated C# files, assign `*.Designer.cs, *.g.cs` to an empty layout above the `.cs` rule. The first matching rule wins. **All other files** supplies the default layout.

### Customize rows and save your settings

- Stack rows above or below the editor or beside the zoom control. Drag items from the **Toolbox** and select a tile to edit its **Properties** and overflow priority.
- Choose separate colors for light and dark editors in **Appearance**.
- Import or export a JSON backup in **Settings > Advanced**.

On each device, sign in to Visual Studio with the same account and enable Visual Studio settings sync. In Editor Bar Settings, open **Settings > Advanced**, select **Sync my Editor Bar settings across devices** and choose **Apply**. External tools, diagnostics and the Editor Bar on/off switch stay on each device.

Open **View > Editor Bar > What's New** to compare C# and JSON layouts and see how to arrange rows.

## Changes

### v5.0.0
* **Added: Separate Editor Bar layouts for different file types.**
* **Added: Support for stacking rows above or below the editor or next to the zoom control. Each row can have its own size.**
* **Added: A standalone Editor Bar Settings window for customizing the active layout.**
* Added: File name rules can combine extensions, exact names and wildcard patterns, such as `.cs, Dockerfile, appsettings*.json`. The first matching rule selects the layout. "All other files" is the fallback.
* Added: Autocomplete for file extensions and Visual Studio content types. Press Ctrl+Space to see suggestions.
* Added: Items can be dragged from the Toolbox onto a row. The Properties pane lets you edit each item and choose which items move to the overflow menu first.
* Added: Right-clicking empty space on any row opens its Options menu.
* Added: Optional settings sync through Visual Studio for layouts, file type rules, appearance and display preferences.
* Added: JSON import and export for portable settings. External tools, diagnostics and application state stay on the local machine.
* Added: Support for C# 15 unions and extension indexers in compatible versions of Visual Studio 2026.
* Changed: The What's New tour now previews C# and JSON layouts and shows how to customize rows.
* Changed: Row menu commands now apply to the current row in the active layout. Rows can only be moved to an empty position.
* Changed: Editor Bar now backs up and migrates existing settings on first use.
* Fixed: Location breadcrumbs now skip solution folders that disappear during a refresh.

### v4.5.0
* **Added: Editor Bar can now be placed next to the zoom control and horizontal scrollbar.**
* **Added: Structural breadcrumb search results can now be shown as a flat list.**
* **Added: Context menus for items in structural breadcrumb member lists.**
* Added: A new What's New experience for first runs and upgrades, also available from the View > Editor Bar menu.
* Changed: Improved structural breadcrumb selection around declaration-line endings, comments, comma-separated enum values, multiple field declarations, records, and multiline declarations.
* Changed: Refined member popup sizing and item layout.
* Fixed: File breadcrumbs now reliably populate their children and expand to the active structure after opening a document.
* Fixed: Roslyn structural breadcrumb refreshes no longer apply stale results and their providers are cleaned up when editors close.
* Fixed: Structural breadcrumbs refresh after appearance changes, including when the Editor Bar was hidden at the time.
* Fixed: Breadcrumb popups now open upward when the Editor Bar is at the bottom.
* Fixed: Settings changed from Editor Bar menus now persist reliably.

### v4.0.0
* **Added: Child tree popup for location breadcrumbs.**
* **Added: Open in Terminal command.**
* **Added: Separate light and dark color settings and refreshed options UI.**
* Added: Support for C# 14 extension blocks.
* Added: Settings to control toolbar button visibility.
* Added: Option to show or hide the member list filter box.
* Added: Context menu commands for solution folder and non-solution root breadcrumbs.
* Added: Quick toggle for the built-in Visual Studio navigation bar.
* Added: Options button is now a drop-down menu with quick access to selected settings.
* Changed: Upgraded code analysis integration in a backward-compatible way to support both Visual Studio 2022 and Visual Studio 2026.
* Changed: Internal code quality improvements, including nullability and threading fixes, broader encapsulation, and style cleanup.
* Changed: Popups now look nicer and more in line with the Visual Studio 2026 style.
* Fixed: Filter box background now follows the active theme.
* Fixed: Memory leak in LegacyLabelViewModel caused by a static event subscription.
* Fixed: Structural breadcrumbs now degrade gracefully when initialization fails.
* Fixed: Better handling for projects that do not expose their full name.
* Fixed: Locate in Solution Explorer for the root breadcrumb now selects the solution node.
* Fixed: Editor Bar settings are now correctly included in Visual Studio import/export.

### v3.0.1024
* Fixes: An issue where Visual Studio incorrectly changed focus when *Navigate Backwards* or *Navigate Forwards* commands were used to navigate between files.

### v3.0.0
* Added: Member list is now searchable - start typing to filter the list.
* Added: Support for Visual Studio 2026.
* Updated: Editor Bar is hidden in ReSharper windows (e.g., Find Results, Unit Test Sessions).

### v2.0.2048
* Fixes: Breadcrumb separator rendering glitch in VS 17.14.10 Preview 1.0.
* Fixes: Benign exception that could have previously appeared in the extension log.

### v2.0
* Added: File structure breadcrumbs (code structure for C#, VB.NET and XML).
    - Drop-down menu with relevant child items (types in the file, member fields in types).
    - Displays useful secondary information (e.g., method parameters, property types, constant value, XML node id or name).
* Added: Project segment can now display and switch target framework (in multi-targeted projects).
* Added: Keyboard shortcuts to focus specific segments (project, file, etc.).
* Added: "Locate in Solution Explorer" context menu command for relevant segments.
* Added: "Copy Path" and "Open Containing Folder" context menu command for project and folder segments.
* Added: Automatic contrast fallback: when text contrast is insufficient, its color is automatically adjusted.
* Changed: Improved performance and reduced memory usage.
* Changed: Updated options page.
* Changed: File path label is now hidden by default.

### v1.1.0
* Added: Parent folder segment.
* Added: In-project path segments.
* Added: Bar's background color settings.
* Added: Additional formats for the file name label (e.g., only the file name or the path relative to the parent project).
* Added: Refined control over where the Editor Bar is displayed (e.g., in annotate/blame views, file compare views, temporary files, and non-editable documents).
* Added: Support for non-solution roots (e.g., file system, network locations, files in solution folders not included in the solution, temporary folders).
* Changed: Switched to using the Visual Studio context menu instead of the .NET Framework.
* Changed: Improved the color selection palette for breadcrumb bar segments.
* Changed: Toggle Editor Bar command is now checked if the Editor Bar is enabled.
* Fixes: Bar button icon colors now correctly match the bar background.

### v1.0.4
* Added: Ability to open the current file in an external editor.
* Added: A Visual Studio command to toggle the Editor Bar on and off (menu View / Editor Bar and button on Text Editor toolbar). You can also associate a keyboard shortcut with it.
* Added: Options to customize quick actions (double-click and CTRL + double-click).
* Changed: Replaced the property grid options page with a custom dialog page.
* Changed: Replaced the extension icon with a new one.
* Changed: New command icons consistent with Visual Studio UI.

### v1.0.3
* Added: Option to toggle the bar on and off from settings.
* Added: Ability to customize the colors of the elements.
* Added: Ability to hide elements of the bar.
* Added: Additional Compact mode; the bar is smaller and allows more space for your code.
* Changed: Changes in settings are now applied immediately to opened documents.
* Fixed: Misspelled category name in settings.

### v1.0.2
* Fixed: Editor bar was displayed in inappropriate text views. Now the display is limited to documents only.
