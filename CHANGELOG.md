# Change Log

## 5.2.1
- [x] Fixed: The welcome tour and **What's New** now cover Editor Bar Outline, supported languages and status bar breadcrumbs, even if you've already used 5.2.0.
- [x] Fixed: Upgrading from 5.0 also shows the 5.1 highlights for Git branches, worktrees, custom labels and the layout designer.

## 5.2.0
- [x] **Added: Editor Bar Outline shows the structure of the active file.** Filter symbols, jump to a definition or view classes and their members in separate panes. The window follows Solution Explorer's compact spacing.
- [x] **Added: Structural breadcrumbs now support 35 more languages and file types.** Follow functions in Python, JavaScript and TypeScript, headings in Markdown or nested properties in JSON and YAML.
- [x] **Added: You can place a compact Editor Bar row in the Visual Studio status bar.** The row follows the active editor. Choose **Left**, **Center** or **Right** in the layout designer.
- [x] Added: In **Settings > Languages**, clear **Document structure** to turn off the outline and structural breadcrumbs for a language. You can turn them back on from the outline window.
- [x] Added: On upgrade, the **Show Editor Bar Outline** button appears on the first row with **Code structure** in each layout, or on the first nonempty bar. Empty layouts stay empty. You can move or remove the button in **Editor bars**.
- [x] Added: Right-click the file name to choose the SQL dialect, PowerShell version or C/C++ header language for that file.
- [x] Changed: Code breadcrumb menus open faster in deeply nested files and respond sooner as you type.
- [x] Changed: Member lists and overflow menus now refresh once per filter change.
- [x] Changed: Editor Bar 5.2 reads synced settings from 5.0 and 5.1. After the first upload from 5.2, devices running 5.0 or 5.1 keep their local settings and pause sync until you update them.
- [x] Fixed: The **List results** and **Tree results** checkmarks now match the view when you open a folder from a filtered list. Your saved search view stays the same.

## 5.1.0
- [x] **Added: Custom text segments can include file, solution, Git and environment variables.**
- [x] **Added: New segments show the current Git branch, repository and solution name.** Set a color and a shape or emoji for a branch name or pattern. The preview shows which global or solution rule supplies each one.
- [x] **Added: Choose Git > Browse Worktrees to switch between worktrees.** Filter by branch or path and check the status of linked GitHub pull requests. The dialog remembers your sort order and grouping for each solution.
- [x] Added: Right-click the file name segment and choose **Git > Worktrees** to open the same file in another worktree or compare the two copies.
- [x] Added: The **Git** submenu lets you copy the branch name or repository path and open a terminal at the repository root.
- [x] Added: The Toolbox is now searchable and includes presets for the file name, relative path and full path.
- [x] Added: You can undo and redo layout edits with Ctrl+Z and Ctrl+Y.
- [x] Added: You can place controls on either side of the horizontal scrollbar.
- [x] Added: You can repeat labels and actions on the same row. Use separators to group related items.
- [x] Added: Each layout can have its own breadcrumb style, icons and top row colors. Adjacent breadcrumbs share a style but keep separate search settings.
- [x] Changed: Editor Bar 5.1 reads synced settings from 5.0. After the first upload from 5.1, devices running 5.0 keep their local settings and pause sync until you update them.
- [x] Fixed: A brief file lock could prevent Editor Bar from saving settings.

## 5.0.0
- [x] **Added: Each file type can have its own Editor Bar layout.**
- [x] **Added: You can stack rows above or below the editor or next to the zoom control.** Each row can have its own size.
- [x] **Added: Editor Bar Settings now opens in a separate window.** Customize the active layout from **View > Editor Bar > Options** or **Tools > Options**.
- [x] Added: File name rules can combine extensions, exact names and wildcard patterns, such as `.cs, Dockerfile, appsettings*.json`. The first matching rule selects the layout. If no rule matches, Editor Bar uses **All other files**.
- [x] Added: Press Ctrl+Space to autocomplete file extensions and Visual Studio content types.
- [x] Added: Drag items from the Toolbox onto a row. Use the Properties pane to customize each item and choose which items move to the overflow menu first.
- [x] Added: Right-click empty space on a row to open its **Options** menu.
- [x] Added: You can scroll the path with the mouse wheel or a thin horizontal scrollbar. The action buttons stay in place.
- [x] Added: Click the ellipsis in the path to search hidden breadcrumbs or **More Editor Bar items** at the end of the row to search hidden actions.
- [x] Added: Editor Bar automatically backs up and migrates your existing settings on first use.
- [x] Added: Visual Studio can now sync your layouts, file type rules, appearance and display preferences across devices.
- [x] Added: You can import and export portable settings as JSON. External tools, diagnostics and application state stay on the local machine.
- [x] Added: Editor Bar recognizes C# 15 unions and extension indexers in compatible versions of Visual Studio 2026.
- [x] Changed: Adjacent Location and Structure breadcrumbs now form a single trail. Editor Bar shortens parameter lists first to keep the current file or member in view. Hover over a shortened signature to see it in full.
- [x] Changed: Keyboard shortcuts now select hidden breadcrumbs in the list. Press the Right arrow key to browse the selected breadcrumb's files or members.
- [x] Changed: The What's New tour now previews C# and JSON layouts and shows how to customize rows.
- [x] Changed: Row menu commands now apply to the selected row in the active layout. You can move a row only to an empty position.
- [x] Fixed: Editor Bar could fail to load in Visual Studio 2022 version 17.4.
- [x] Fixed: Upgrading settings could report a conflict when the same color was stored by name and by value.
- [x] Fixed: Location breadcrumbs now skip solution folders that disappear during a refresh.

## 4.5.0
- [x] **Added: Editor Bar can now be placed next to the zoom control and horizontal scrollbar.**
- [x] **Added: Structural breadcrumb search results can now be shown as a flat list.**
- [x] **Added: Context menus for items in structural breadcrumb member lists.**
- [x] Added: A new What's New experience for first runs and upgrades, also available from the View > Editor Bar menu.
- [x] Changed: Improved structural breadcrumb selection around declaration-line endings, comments, comma-separated enum values, multiple field declarations, records, and multiline declarations.
- [x] Changed: Refined member popup sizing and item layout.
- [x] Fixed: File breadcrumbs now reliably populate their children and expand to the active structure after opening a document.
- [x] Fixed: Roslyn structural breadcrumb refreshes no longer apply stale results and their providers are cleaned up when editors close.
- [x] Fixed: Structural breadcrumbs refresh after appearance changes, including when the Editor Bar was hidden at the time.
- [x] Fixed: Breadcrumb popups now open upward when the Editor Bar is at the bottom.
- [x] Fixed: Settings changed from Editor Bar menus now persist reliably.

## 4.0.0
- [x] **Added: Child tree popup for location breadcrumbs.**
- [x] **Added: Open in Terminal command.**
- [x] **Added: Separate light and dark color settings and refreshed the options UI.**
- [x] Added: Support for C# 14 extension blocks.
- [x] Added: Settings to control toolbar button visibility.
- [x] Added: Option to show or hide the member list filter box.
- [x] Added: Context menu commands for solution folder and non-solution root breadcrumbs.
- [x] Added: Quick toggle for the built-in VS navigation bar.
- [x] Added: Options button is now a drop-down menu with quick access to some settings. 
- [x] Changed: Upgraded code analysis integration in a backwards-compatible way to support both VS2022 and VS2026.
- [x] Changed: Internal code quality improvements, including nullability and threading fixes, broader encapsulation, and style cleanup.
- [x] Changed: Popups looks nicer and more in-line with VS2026 style.
- [x] Fixed: Filter box background now follows the active theme.
- [x] Fixed: Memory leak in `LegacyLabelViewModel` caused by a static event subscription.
- [x] Fixed: Structural breadcrumbs now degrade gracefully when initialization fails.
- [x] Fixed: Better handling for projects that do not expose their full name.
- [x] Fixed: Locate in Solution Explorer for the root breadcrumb now selects the solution node.
- [x] **Fixed: Editor Bar settings are now correctly included in Visual Studio import/export.**

## 3.0.1024
- [x] Fixed: An issue where Visual Studio incorrectly changed focus when *Navigate Backwards* or *Navigate Forwards* commands were used to navigate between files.

## 3.0.0
- [x] Added: Member list is now searchable - start typing to filter the list.
- [x] Added: Support for Visual 2026.
- [x] Changed: Editor bar is hidden in ReSharper windows (e.g., Find Results, Unit Test Sessions).

## 2.0.2048

 - [x] Fixed: Breadcrumb separator rendering glitch in VS 17.14.10 Preview 1.0.
 - [x] Fixed: Benign exception that could have previously appeared in the extension log.


## 2.0.0
- [x] Added: File structure breadcrumbs (code structure for C#, VB.NET, and XML).
    - Drop-down menu with relevant child items (types in the file, members and fields within types).
    - Displays useful secondary information (e.g., method parameters, property types, constant values, XML node IDs or names).
- [x] Added: Project segment can now display and switch target framework for IntelliSense (in multi-targeted projects).
- [x] Added: Keyboard shortcuts to focus specific segments (project, file, etc.).
- [x] Added: "Locate in Solution Explorer" context menu command for relevant segments.
- [x] Added: "Copy Path" and "Open Containing Folder" context menu commands for project and folder segments.
- [x] Added: Automatic contrast fallback; when text contrast is insufficient, its color is automatically adjusted.
- [x] Changed: Improved performance and reduced memory usage.
- [x] Changed: Updated options page.
- [x] Changed: File path label is now hidden by default.

## 1.1.0
- [x] Added: Parent folder segment.
- [x] Added: In-project path segments.
- [x] Added: Bar's background color settings.
- [x] Added: Additional formats for the file name label (e.g., only the file name or the path relative to the parent project).
- [x] Added: Refined control over where the Editor Bar is displayed (e.g., in annotate/blame views, file compare views, temporary files, and non-editable documents).
- [x] Added: Support for non-solution roots (e.g., file system, network locations, files in solution folders not included in the solution, temporary folders).
- [x] Changed: Switched to using the Visual Studio context menu instead of the .NET Framework.
- [x] Changed: Improved the color selection palette for breadcrumb bar segments.
- [x] Changed: Toggle Editor Bar command is now checked if the Editor Bar is enabled.
- [x] Fixed: Bar button's icon colors now correctly matches the bar background.

## 1.0.4
- [x] Added: Ability to open the current file in an external editor.
- [x] Added: A Visual Studio command to toggle the Editor Bar on and off (menu *View / Editor Bar* and button on *Text Editor* toolbar).
- [x] Added: Options to customize quick actions (double-click and CTRL + double-click).
- [x] Changed: Replaced the property grid options page with a custom dialog page.
- [x] Changed: Replaced the extension icon with a new one.
- [x] Changed: New command icons consistent with Visual Studio UI.

## 1.0.3
- [x] Added: Option to toggle the bar on and off from settings.
- [x] Added: Ability to customize the colors of the elements.
- [x] Added: Ability to hide elements of the bar.
- [x] Added: Additional Compact mode; the bar is smaller and allows more space for your code.
- [x] Changed: Changes in settings are now applied immediately to opened documents.
- [x] Fixed: Misspelled category name in settings.

## 1.0.2
- [x] Fixed: Editor bar was displayed in appropriate text views. Not the display is limited to documents only.

## 1.0.1
- [x] Update `README.md` file and the marketplace summary

## 1.0.0
- [x] Initial release
