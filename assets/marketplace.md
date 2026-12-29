**Editor Bar** adds breadcrumbs and a searchable document outline to Visual Studio 2022 and 2026. Jump to a file or member, keep your Git branch in view or compare the same file across worktrees. Choose which breadcrumbs, labels and actions to show for each file type.

![Visual Studio 2026 with Editor Bar below the document tabs showing Find(int) in Orders.cs. Solution Explorer highlights Orders.cs in the Web project under Services.](screenshot.png)

## Features

- **Breadcrumb navigation**
  - Show the solution, project, folders and file name. Outside a solution, show the parent folder.
  - Follow the cursor in **38 languages and file types**, including C#, TypeScript, Python, Markdown and JSON.
  - Browse child items and use context menus on breadcrumbs, including solution folders and folders opened without a solution.
  - In narrow editors, scroll the path with the mouse wheel or click the ellipsis to search hidden breadcrumbs.

- **File and member search**
  - Filter files, types and members by name or with `*` and `?` wildcards.
  - Keep **Editor Bar Outline** open to search the active file and jump to a definition.
  - Choose a tree or a flat list as the default view. Right-click a result for more commands.
  - Show the filter box immediately or when you start typing. It follows the Visual Studio theme.

- **Quick actions**
  - Copy a full or relative path, or locate the file in Solution Explorer.
  - Open the file in your default or custom external editor, or open its folder in File Explorer or a terminal.
  - Browse Git worktrees, check GitHub pull request status and compare the same file across branches.
  - Switch the active target framework for IntelliSense in multi-targeted projects.

- **Layouts and appearance**
  - Assign layouts by extension, file name, wildcard pattern or Visual Studio content type.
  - Stack **Normal** or **Compact** rows above or below the editor, or place controls on either side of the horizontal scrollbar.
  - Follow the active editor with one **Compact** row in the Visual Studio status bar.
  - Show the current Git branch, repository or solution alongside breadcrumbs and file actions. Choose which items move to the overflow menu first.
  - Set separate colors for light and dark editors.

- **Settings sync and backup**
  - Sync layouts, file type rules, global branch rules and preferences through Visual Studio or transfer them as JSON.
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

## Browse the document outline

Open `orders.ts` and click **Show Editor Bar Outline** on the bar, or choose **View > Editor Bar > Editor Bar Outline**. Type `findBy` in the filter, select `findByDate` and press **Enter** to jump to the method.

![In orders.ts, the breadcrumbs and Editor Bar Outline both point to findByDate in the Orders class. The outline also lists the OrderStatus enum and the Order interface.](outline.png)

- Choose **Split containers and members** to browse the members of one class at a time.
- Right-click a code breadcrumb and choose **Locate in Outline** to select that symbol in the tree.
- Right-click the file name to choose a **SQL dialect**, **PowerShell version** or **Header language** (C or C++) for that file.

## Supported languages and file types

**Editor Bar 5.2 adds structural breadcrumbs for 35 more languages and file types.** Jump to a Python function, a Markdown heading or a nested JSON property from the bar or the outline.

| Category | New in 5.2 |
| --- | --- |
| Source code | Blood, C, C++, C# scripts (`.csx`), F#, Go, Java, PHP, Python, Ruby, Rust |
| Web | CSS, HTML, JavaScript (including JSX), Less, Razor, SCSS, Svelte, TypeScript, TSX, Vue |
| Shell | Bash, Windows PowerShell 5.1 and PowerShell 7, PowerShell data files (`.psd1`) |
| Databases | SQL, including SQL Server (T-SQL), PostgreSQL, MySQL and SQLite |
| Documents and configuration | EditorConfig (including `.globalconfig`), INI, JSON (including JSONC), Markdown, Protocol Buffers, TOML, YAML |
| Build and infrastructure | Bicep, CMake, Dockerfile (including Containerfile) |

Both the outline and breadcrumbs also support C#, VB&period;NET and XML, including XAML and MSBuild files.

In **View > Editor Bar > Options**, open **Settings > Languages**. Clear **Document structure** for a language and choose **Apply** to turn off its outline and structural breadcrumbs. File navigation still works. Use the link in the outline window to enable that language again.

To keep the outline and hide structural breadcrumbs, remove **Code structure** from the layout in **Editor bars**.

## Quick actions

The file name segment can show the path relative to your project or solution. Right-click it to copy the full or relative path. In a Git repository, use the **Git** submenu to copy the branch name or open a terminal at the repository root.

![The context menu for Web\Services\Orders.cs on the bottom editor bar, with Git expanded to show branch, repository and worktree commands.](file-label.png)

The buttons on the right locate `Orders.cs` in Solution Explorer, open its folder in File Explorer or open a terminal there. You can also add buttons to open the file in your default or custom editor.

Choose **Git > Browse Worktrees** in Visual Studio to switch worktrees or open a linked GitHub pull request. To compare `Orders.cs` across worktrees, right-click the file name segment and choose **Git > Worktrees**. Select another worktree and click **Compare**.

If your project targets multiple frameworks, use the project breadcrumb to switch the active framework for IntelliSense.

Right-click empty space on any row to open the **Options** menu. Position and display changes apply to the row you clicked.

## Customize your layout

You can stack rows for any file type and set the size of each row independently.

In this C# example, the first row shows the file path and quick actions. A compact second row shows the current type and member.

![The path to Orders.cs on the first row and a compact second row for Orders and Find(int).](stacked-rows.png)

1. Open a C# file and choose **View > Editor Bar > Options**.
2. If the layout is shared, select **Customize .cs files** to make an independent copy.
3. In **Editor bars**, open the menu on the top row and choose **Add row below**. Set the new row to **Compact** and drag **Code structure** onto it. Leave **Location breadcrumbs** on the first row.
4. Drag **Relative path** from the **Toolbox** onto the **Bottom editor bar**. Add **Flexible space** followed by **Locate in Solution Explorer**, **Open containing folder** and **Open terminal**.
5. Select the file name segment. In **Properties**, set **Double-click** to **Open containing folder** and **Ctrl + double-click** to **Copy relative path**.
6. To share the layout with C# scripts, open **File types** and change the `.cs` rule to `.cs, .csx`.
7. Select **Apply**.

![Editor Bar Settings with the file name segment selected on the bottom bar. The Properties pane shows the display format and both double-click actions.](editor-bar-settings.png)

### Show the current Git branch

Drag **Git branch** from the **Toolbox** onto a row and select **Apply**. Right-click the branch name to open **Git Branch Rules**, or right-click the file name and choose **Git > Branch Rules**.

1. Choose **Add global rule**, enter `feature/*` and pick blue. This colors feature branches across all layouts and solutions.
2. Choose **Add solution rule**, enter `feature/order-history` and pick the star under **Shapes**. Leave the color inherited.

**Preview** shows which rule supplies each setting. The star comes from the solution rule and its blue color comes from the global rule. You can use an emoji in place of a shape. Select **OK** to save.

Solution rules take priority for this repository and stay in the solution's `.vs` folder.

![Git Branch Rules for Store.slnx. The preview shows a blue star for feature/order-history and identifies the two matching rules.](branch-rules.png)

To show `feature/order-history - Orders.cs` in one segment, add a **Custom label**. In **Properties**, set **Text** to `$(GitBranch) - $(FileName)` and turn on **Expand variables**.

### Choose which files use a layout

In **File types**, choose **File name** to mix extensions, exact names and patterns such as `.cs, Dockerfile, appsettings*.json`. Choose **Content type** to match a Visual Studio editor type. Press **Ctrl+Space** for suggestions.

To hide the bar in generated C# files, assign `*.Designer.cs, *.g.cs` to an empty layout above the `.cs` rule. The first matching rule wins. **All other files** supplies the default layout.

### Customize rows and save your settings

- Drag **Code structure** or another segment to **Status bar** to follow the active editor. Choose **Left**, **Center** or **Right** in the row header. Clear the row to hide it.
- Search the **Toolbox** and drag a segment onto a row. Use **Separator** to group related actions. Press **Ctrl+Z** to undo a layout edit or **Ctrl+Y** to redo it.
- Select a segment and set **Responsive overflow** in **Properties** to choose which items move to the overflow menu first.
- In **Appearance**, choose a breadcrumb style and icons for each layout. Set separate colors for light and dark editors.
- Import or export a JSON backup in **Settings > Advanced**.

On each device, sign in to Visual Studio with the same account and enable Visual Studio settings sync. In Editor Bar Settings, open **Settings > Advanced**, select **Sync my Editor Bar settings across devices** and choose **Apply**. Global branch rules sync with your layouts. Solution rules, worktree view preferences, external tools, diagnostics and the Editor Bar on/off switch stay on each device.

**Upgrading from 5.0 or 5.1?** Update Editor Bar on each device before editing synced settings. Once 5.2 uploads a change, devices running 5.0 or 5.1 keep their local settings and pause sync until you update them.

Open **View > Editor Bar > What's New** to try the outline, preview Git branch rules and custom labels, and compare C# and JSON layouts.

## Changes

### v5.2.1
* Fixed: The welcome tour and **What's New** now cover Editor Bar Outline, supported languages and status bar breadcrumbs, even if you've already used 5.2.0.
* Fixed: Upgrading from 5.0 also shows the 5.1 highlights for Git branches, worktrees, custom labels and the layout designer.

### v5.2.0
* **Added: Editor Bar Outline shows the structure of the active file.** Filter symbols, jump to a definition or view classes and their members in separate panes. The window follows Solution Explorer's compact spacing.
* **Added: Structural breadcrumbs now support 35 more languages and file types.** Follow functions in Python, JavaScript and TypeScript, headings in Markdown or nested properties in JSON and YAML.
* **Added: You can place a compact Editor Bar row in the Visual Studio status bar.** The row follows the active editor. Choose **Left**, **Center** or **Right** in the layout designer.
* Added: In **Settings > Languages**, clear **Document structure** to turn off the outline and structural breadcrumbs for a language. You can turn them back on from the outline window.
* Added: On upgrade, the **Show Editor Bar Outline** button appears on the first row with **Code structure** in each layout, or on the first nonempty bar. Empty layouts stay empty. You can move or remove the button in **Editor bars**.
* Added: Right-click the file name to choose the SQL dialect, PowerShell version or C/C++ header language for that file.
* Changed: Code breadcrumb menus open faster in deeply nested files and respond sooner as you type.
* Changed: Member lists and overflow menus now refresh once per filter change.
* Changed: Editor Bar 5.2 reads synced settings from 5.0 and 5.1. After the first upload from 5.2, devices running 5.0 or 5.1 keep their local settings and pause sync until you update them.
* Fixed: The **List results** and **Tree results** checkmarks now match the view when you open a folder from a filtered list. Your saved search view stays the same.

### v5.1.0
* **Added: Custom text segments can include file, solution, Git and environment variables.**
* **Added: New segments show the current Git branch, repository and solution name.** Set a color and a shape or emoji for a branch name or pattern. The preview shows which global or solution rule supplies each one.
* **Added: Choose Git > Browse Worktrees to switch between worktrees.** Filter by branch or path and check the status of linked GitHub pull requests. The dialog remembers your sort order and grouping for each solution.
* Added: Right-click the file name segment and choose **Git > Worktrees** to open the same file in another worktree or compare the two copies.
* Added: The **Git** submenu lets you copy the branch name or repository path and open a terminal at the repository root.
* Added: The Toolbox is now searchable and includes presets for the file name, relative path and full path.
* Added: You can undo and redo layout edits with Ctrl+Z and Ctrl+Y.
* Added: You can place controls on either side of the horizontal scrollbar.
* Added: You can repeat labels and actions on the same row. Use separators to group related items.
* Added: Each layout can have its own breadcrumb style, icons and top row colors. Adjacent breadcrumbs share a style but keep separate search settings.
* Changed: Editor Bar 5.1 reads synced settings from 5.0. After the first upload from 5.1, devices running 5.0 keep their local settings and pause sync until you update them.
* Fixed: A brief file lock could prevent Editor Bar from saving settings.

### v5.0.0
* **Added: Each file type can have its own Editor Bar layout.**
* **Added: You can stack rows above or below the editor or next to the zoom control.** Each row can have its own size.
* **Added: Editor Bar Settings now opens in a separate window.** Customize the active layout from **View > Editor Bar > Options** or **Tools > Options**.
* Added: File name rules can combine extensions, exact names and wildcard patterns, such as `.cs, Dockerfile, appsettings*.json`. The first matching rule selects the layout. If no rule matches, Editor Bar uses **All other files**.
* Added: Press Ctrl+Space to autocomplete file extensions and Visual Studio content types.
* Added: Drag items from the Toolbox onto a row. Use the Properties pane to customize each item and choose which items move to the overflow menu first.
* Added: Right-click empty space on a row to open its **Options** menu.
* Added: You can scroll the path with the mouse wheel or a thin horizontal scrollbar. The action buttons stay in place.
* Added: Click the ellipsis in the path to search hidden breadcrumbs or **More Editor Bar items** at the end of the row to search hidden actions.
* Added: Editor Bar automatically backs up and migrates your existing settings on first use.
* Added: Visual Studio can now sync your layouts, file type rules, appearance and display preferences across devices.
* Added: You can import and export portable settings as JSON. External tools, diagnostics and application state stay on the local machine.
* Added: Editor Bar recognizes C# 15 unions and extension indexers in compatible versions of Visual Studio 2026.
* Changed: Adjacent Location and Structure breadcrumbs now form a single trail. Editor Bar shortens parameter lists first to keep the current file or member in view. Hover over a shortened signature to see it in full.
* Changed: Keyboard shortcuts now select hidden breadcrumbs in the list. Press the Right arrow key to browse the selected breadcrumb's files or members.
* Changed: The What's New tour now previews C# and JSON layouts and shows how to customize rows.
* Changed: Row menu commands now apply to the selected row in the active layout. You can move a row only to an empty position.
* Fixed: Editor Bar could fail to load in Visual Studio 2022 version 17.4.
* Fixed: Upgrading settings could report a conflict when the same color was stored by name and by value.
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
