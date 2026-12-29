<p align="center">
  <img src="assets/Icon.png" width="160" height="160" alt="" />
</p>

<h1 align="center">Editor Bar</h1>

<p align="center">
  Breadcrumbs and a searchable document outline for <strong>Visual Studio 2022 and 2026</strong>
</p>

<div align="center">

[![Static Badge](https://img.shields.io/badge/vs%20marketplace-Editor%20Bar-brightgreen?style=for-the-badge)](https://marketplace.visualstudio.com/items?itemName=jiripolasek.EditorBar)
[![Static Badge](https://img.shields.io/badge/Rating-★★★★★-brightgreen?style=for-the-badge)](https://marketplace.visualstudio.com/items?itemName=jiripolasek.EditorBar)
[![Static Badge](https://img.shields.io/badge/💚%20popularity-great-brightgreen?style=for-the-badge)](https://marketplace.visualstudio.com/items?itemName=jiripolasek.EditorBar)

</div>

<p align="center">
  <a href="https://marketplace.visualstudio.com/items?itemName=jiripolasek.EditorBar"><strong>Install from Visual Studio Marketplace</strong></a>
</p>

![Visual Studio 2026 with Editor Bar below the document tabs showing Find(int) in Orders.cs. Solution Explorer highlights Orders.cs in the Web project under Services.](assets/screenshot.png)

## Features

- **Breadcrumb navigation**
  - Show the solution, project, folders and file name. Outside a solution, show the parent folder.
  - Follow the cursor in [38 languages and file types](#supported-languages-and-file-types), including C#, TypeScript, Python, Markdown and JSON.
  - Browse child items and use context menus on breadcrumbs, including solution folders and folders opened without a solution.
  - In narrow editors, scroll the path with the mouse wheel or click the ellipsis to search hidden breadcrumbs.

- **[File and member search](#find-a-file-or-jump-to-a-member)**
  - Filter files, types and members by name or with `*` and `?` wildcards.
  - Keep [Editor Bar Outline](#browse-the-document-outline) open to search the active file and jump to a definition.
  - Choose a tree or a flat list as the default view. Right-click a result for more commands.
  - Show the filter box immediately or when you start typing. It follows the Visual Studio theme.

- **[Quick actions](#quick-actions)**
  - Copy a full or relative path, or locate the file in Solution Explorer.
  - Open the file in your default or custom external editor, or open its folder in File Explorer or a terminal.
  - Browse Git worktrees, check GitHub pull request status and compare the same file across branches.
  - Switch the active target framework for IntelliSense in multi-targeted projects.

- **[Layouts and appearance](#stack-rows-for-any-file-type)**
  - [Assign layouts](#choose-a-layout-by-file-name-or-content-type) by extension, file name, wildcard pattern or Visual Studio content type.
  - Stack **Normal** or **Compact** rows above or below the editor, or place controls on either side of the horizontal scrollbar.
  - Follow the active editor with one **Compact** row in the Visual Studio status bar.
  - Show the [current Git branch](#highlight-git-branches), repository or solution alongside breadcrumbs and file actions. Choose which items move to the overflow menu first.
  - Set separate colors for light and dark editors.

- **[Settings sync and backup](#sync-settings-across-devices)**
  - Sync layouts, file type rules, global branch rules and preferences through Visual Studio or transfer them as JSON.
  - Keep external tools and diagnostics settings separate on each device.

- **[Visual Studio integration](#keyboard-shortcuts)**
  - Toggle Editor Bar from the toolbar or with a keyboard shortcut. Assign shortcuts to focus specific breadcrumbs.
  - Replay the **What's New** tour from **View > Editor Bar**.
  - Editor Bar stays hidden in ReSharper tool windows such as the Stack Trace Explorer.

## Find a file or jump to a member

![Editor Bar showing the path through the Web project and Services folder to Orders.cs, the Orders class and its Find(int) method. File actions sit on the right.](assets/breadcrumbs.png)

Click a breadcrumb on the bar and start typing to filter the drop-down list.

- Click the **project** (`Web`) and type `Edit.razor` to tell the copy in `Roles` from the one in `Users`. Click a **folder** to narrow the search.
- Click the **file name** (`Orders.cs`) to browse the types declared in the file.
- Click the **class** (`Orders`) and type `FindBy`. Use the arrow keys to select `FindByDate` and press <kbd>Enter</kbd> to jump to its definition.

<p>
  <picture>
    <source media="(max-width: 600px)" srcset="assets/search-compact.png" />
    <img src="assets/dropdown.png" alt="On Editor Bar, the Web project breadcrumb opens a file search showing Edit.razor under Roles and Users. The Orders class breadcrumb opens a member search with FindByDate selected." />
  </picture>
</p>

Use `*` to match any number of characters or `?` to match one. When browsing files, open **More options** to switch between **Tree results** and **List results**.

Editor Bar also recognizes C# 15 unions and extension indexers in compatible versions of Visual Studio 2026.

## Browse the document outline

Open `orders.ts` and click **Show Editor Bar Outline** on the bar, or choose **View > Editor Bar > Editor Bar Outline**. Type `findBy` in the filter, select `findByDate` and press **Enter** to jump to the method.

![In orders.ts, the breadcrumbs and Editor Bar Outline both point to findByDate in the Orders class. The outline also lists the OrderStatus enum and the Order interface.](assets/outline.png)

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

Both the outline and breadcrumbs also support C#, VB.NET and XML, including XAML and MSBuild files.

In **View > Editor Bar > Options**, open **Settings > Languages**. Clear **Document structure** for a language and choose **Apply** to turn off its outline and structural breadcrumbs. File navigation still works. Use the link in the outline window to enable that language again.

To keep the outline and hide structural breadcrumbs, remove **Code structure** from the layout in **Editor bars**.

## Quick actions

The file name segment can show the path relative to your project or solution. Right-click it to copy the full or relative path. In a Git repository, use the **Git** submenu to copy the branch name or open a terminal at the repository root.

![The context menu for Web\Services\Orders.cs on the bottom editor bar, with Git expanded to show branch, repository and worktree commands.](assets/file-label.png)

The buttons on the right locate `Orders.cs` in Solution Explorer, open its folder in File Explorer or open a terminal there. You can also add buttons to open the file in your default or custom editor.

Choose **Git > Browse Worktrees** in Visual Studio to switch worktrees or open a linked GitHub pull request. To compare the current file, right-click its name on the bar, choose **Git > Worktrees**, select another worktree and click **Compare**.

If your project targets multiple frameworks, use the project breadcrumb to switch the active framework for IntelliSense.

Right-click empty space on any row to open the **Options** menu. Position and display changes apply to the row you clicked.

## Stack rows for any file type

Choose the number and size of rows separately for each layout.

In this C# example, the first row shows the file path and quick actions. A compact second row shows the current type and member.

![Two rows in Orders.cs. The first shows the project path and file actions. The compact second row shows Orders and Find(int).](assets/stacked-rows.png)

1. Open a `.cs` file and choose **View > Editor Bar > Options**.
2. If the layout is shared, select **Customize .cs files** to make an independent copy.
3. In **Editor bars**, open the menu on the top row and choose **Add row below**. Set the new row to **Compact** and drag **Code structure** onto it. Leave **Location breadcrumbs** on the first row.
4. Drag **Relative path** from the **Toolbox** onto the **Bottom editor bar**. Add **Flexible space** followed by **Locate in Solution Explorer**, **Open containing folder** and **Open terminal**.
5. Select the file name segment. In **Properties**, set **Double-click** to **Open containing folder** and **Ctrl + double-click** to **Copy relative path**.
6. To share the layout with C# scripts, open **File types** and change the `.cs` rule to `.cs, .csx`.
7. Select **Apply**.

![Editor Bar Settings with the file name segment selected on the bottom bar. The Properties pane shows the display format and both double-click actions.](assets/editor-bar-settings.png)

## Highlight Git branches

Drag **Git branch** from the **Toolbox** onto a row and select **Apply**. Right-click the branch name to open **Git Branch Rules**, or right-click the file name and choose **Git > Branch Rules**.

1. Choose **Add global rule**, enter `feature/*` and pick blue. This colors feature branches across all layouts and solutions.
2. Choose **Add solution rule**, enter `feature/order-history` and pick the star under **Shapes**. Leave the color inherited.

**Preview** shows which rule supplies each setting. The star comes from the solution rule and its blue color comes from the global rule. You can use an emoji in place of a shape. Select **OK** to save.

Solution rules take priority for this repository and stay in the solution's `.vs` folder.

![Git Branch Rules for Store.slnx. The preview shows a blue star for feature/order-history and identifies the two matching rules.](assets/branch-rules.png)

## Choose a layout by file name or content type

In **File types**, Editor Bar checks rules from top to bottom. The first match selects the layout. **All other files** handles the rest.

- **File name** lets you mix extensions, exact names and wildcard patterns in one rule, such as `.cs, Dockerfile, appsettings*.json`. Patterns match the whole file name regardless of case. Use `*` for zero or more characters and `?` for one.
- **Content type** matches a Visual Studio editor type, such as `CSharp`.

Press <kbd>Ctrl</kbd>+<kbd>Space</kbd> for extension or content type suggestions.

To **hide the bar in generated C# files**, choose **Layout actions > New layout** and use **Clear row** on each populated row. Choose **Assign file types > File name**, enter `*.Designer.cs, *.g.cs` and select **Assign**. In **File types**, keep this rule above any general `.cs` or `CSharp` rule and select **Apply**.

<details>
<summary>More layout and appearance options</summary>

- Search the **Toolbox** and drag an item onto a row. Use **Separator** to group items and **Flexible space** to push actions to the right. Press <kbd>Ctrl</kbd>+<kbd>Z</kbd> to undo a layout edit or <kbd>Ctrl</kbd>+<kbd>Y</kbd> to redo it.
- Drag **Code structure** or another segment to **Status bar** to follow the active editor. Choose **Left**, **Center** or **Right** in the row header. Clear the row to hide it.
- To show the branch and file together, add a **Custom label**, enter `$(GitBranch) - $(FileName)` in **Text** and turn on **Expand variables**.
- Select a tile and set **Responsive overflow** in **Properties** to choose which items move into the overflow menu first.
- Select **Location breadcrumbs** to choose Tree or List for filtered files and folders. Set **Show the filter box before typing** separately for Location breadcrumbs and Code structure.
- In **Appearance**, choose a breadcrumb style and icons for each layout. Set separate colors for light and dark editors.

</details>

## Sync settings across devices

On each device, sign in to Visual Studio with the same account and enable Visual Studio settings sync. In Editor Bar Settings, open **Settings > Advanced**, select **Sync my Editor Bar settings across devices** and choose **Apply**.

Visual Studio syncs layouts, file type rules, global branch rules, colors and display preferences. Solution rules and worktree view preferences stay local. Each device keeps its own external tools, diagnostics and on/off settings for Editor Bar and sync.

**Upgrading from 5.0 or 5.1?** Update Editor Bar on each device before editing synced settings. Once 5.2 uploads a change, devices running 5.0 or 5.1 keep their local settings and pause sync until you update them.

You can also import or export a JSON backup in **Settings > Advanced**.

## Keyboard shortcuts

Open **Tools > Options**, find **Keyboard** and search for `EditorBar.` to assign shortcuts. Press <kbd>Down</kbd> after focusing a breadcrumb to open its list.

- `EditorBar.FocusProjectCrumb` focuses the project.
- `EditorBar.FocusOutermostStructureCrumb` focuses the outermost structure breadcrumb.
- `EditorBar.FocusInnermostCrumb` focuses the innermost breadcrumb with a list.
- `EditorBar.ShowDocumentOutline` opens the outline and focuses its filter.
- `EditorBar.LocateInOutline` selects the symbol at the cursor in the outline.
- `EditorBar.BrowseGitWorktrees` opens the worktree browser.
- `EditorBar.ToggleEditorBar` shows or hides the bar.

The **View > Editor Bar** menu lets you toggle the bar, open **Options** or replay the **What's New** tour to try the outline, preview Git branch rules and custom labels, and compare C# and JSON layouts.

Read the [complete changelog](CHANGELOG.md).

## Licence

Apache 2.0

## Author

[Jiří Polášek](https://jiripolasek.com)
