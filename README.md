<div align="center">

<p>
	<img alt="Editor Bar Icon" src="assets/Icon.png" />
</p>

<h1>Editor Bar<br /><span style="font-weight: 300; opacity: 0.5">for Visual Studio</span></h1>

[![Static Badge](https://img.shields.io/badge/vs%20marketplace-Editor%20Bar-brightgreen?style=for-the-badge)](https://marketplace.visualstudio.com/items?itemName=jiripolasek.EditorBar)
[![Static Badge](https://img.shields.io/badge/Rating-★★★★★-brightgreen?style=for-the-badge)](https://marketplace.visualstudio.com/items?itemName=jiripolasek.EditorBar)
[![Static Badge](https://img.shields.io/badge/💚%20popularity-great-brightgreen?style=for-the-badge)](https://marketplace.visualstudio.com/items?itemName=jiripolasek.EditorBar)

</div>

## Introduction

**Editor Bar** is a Visual Studio 2022 and Visual Studio 2026 extension designed to simplify your coding workflow by providing clear and intuitive breadcrumbs for effortless navigation.

The extension displays the current file path and project name, enabling quick identification of files with similar or identical names (like `launchSettings.json` in every project or `/Pages/Users/Edit.razor` vs `/Pages/Roles/Edit.razor`).

In C# and VB.NET files, follow the breadcrumb trail to the type or member at the cursor. In XML, follow it to the current node. You can give each file type its own layout.

<div align="center">

![Drop-down menu](assets/dropdown.png)


![Breadcrumbs](assets/breadcrumbs.png)

</div>

## Set up a layout for C# files

1. Open a `.cs` file and choose **View > Editor Bar > Options**. You can also use **Tools > Options > Editor Bar > Open Editor Bar Settings**.
2. Choose **Customize .cs files** if the current layout is shared. This gives C# files a copy you can edit independently.
3. In **Editor bars**, select **Add row** on the top editor bar. Drag **Code structure** to the new row and leave **Location breadcrumbs** on the first. Select a tile to edit its **Properties**.
4. To share the layout with C# scripts, open **File types**, select the `.cs` rule and change its extensions to `.cs, .csx`. Choose **Apply**.

**File types** checks rules from top to bottom. Choose **File name** to mix extensions, exact names and patterns in one rule, such as `.cs, Dockerfile, appsettings*.json`. Press Ctrl+Space for extension suggestions. Choose **Content type** to match a Visual Studio editor type. The first match wins and **All other files** handles the rest.

To hide the bar in generated files, create a layout and clear its rows. Choose **Assign file types > File name** and enter `*.Designer.cs, *.g.cs`. Keep this rule above `.cs` in **File types**. Patterns match the whole file name regardless of case. Use `*` for any number of characters and `?` for one.

![Editor Bar Settings showing the Toolbox, editor rows and Properties](assets/editor-bar-settings.png)

## Features

- **Breadcrumb Navigation**
  - Highlights key elements of the file location and for supported files a breadcrumb trail of the current file node or symbol up to the cursor position:
      - Solution and solution folders
      - Project
      - Project folders
      - Parent folder name
      - File name
      - File structure (types, members, nodes, ...)
        - C# (including C# 15 unions and extension indexers in compatible versions of Visual Studio 2026)
        - VB.NET
        - XML

- **Quick Actions**
   - Copy full or relative file path to Clipboard.
   - Open the current file in a custom or default external editor.
   - Open file location in Windows Explorer.
   - Open the current location in Terminal.
   - Locate the item in Solution Explorer.
   - Switch active target framework for IntelliSense (in multi-targeting projects).
   - Use context menus and child popups directly from breadcrumbs, including solution folders and non-solution roots.

- **Member search**
   - Quickly find and navigate to any member in the current file using a searchable dropdown.
   - Supports glob-style wildcard filtering with `*` and `?`.
   - Switch filtered member tree results between hierarchical tree and flat list views, with a configurable default mode.
   - Open relevant breadcrumb commands directly from member result context menus.
   - Optionally show or hide the filter box in the member list.
   - Match the filter box background to the active Visual Studio theme.

- **Layouts and appearance**
   - Stack rows above or below the editor or beside the zoom control. Choose Normal or Compact for each row.
   - Arrange breadcrumbs, a file label and actions. Use Flexible space to push items to the other end of the row.
   - Choose which items move to the overflow menu first as the editor narrows.
   - Configure separate colors for light and dark editors.
   - Import or export layouts and preferences as JSON in **Settings > Advanced**. External tools, diagnostics and local state stay on the machine.

- **Seamless Control**:
   - Toggle the Editor Bar on and off using a toolbar icon or a keyboard shortcut.
   - Review guided feature highlights on first run and after upgrades, or reopen **What's New** from **View > Editor Bar**.
   - Stay out of tool windows where the bar does not belong, including ReSharper windows.

- **Additional Features:**
   - See [complete changelog](CHANGELOG.md) for more details.

## Screenshots

![Extension Screenshot](assets/screenshot-dropdowns.png)
![Extension Screenshot](assets/screenshot.png)

## Licence

Apache 2.0

## Author

[Jiří Polášek](https://jiripolasek.com)
