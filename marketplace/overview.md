# Code Outline

A lightweight, always-visible C# outline for Visual Studio 2019, in the spirit of the **Outline** view in VS Code.

It parses only the syntax tree (no compilation), in the background, half a second after you stop typing, and skips work while the window is hidden. It stays fast on files with thousands of lines.

## What it shows

- `#region` blocks as a tree, with classes and members nested inside them
- Method parameters, and the type of fields, constants, properties and events (`Name : string`)
- Icons per member kind and access level, matching Visual Studio's own

## Mouse and keyboard

| Action | Result |
|---|---|
| Click | Go to the member (focus stays in the outline) |
| Double-click | Unfold the member and any region around it, select its whole code, focus the editor |
| Ctrl+Click | Fold / unfold the member or region in the editor |
| ▶ | Expand / collapse the outline tree only (the code is not touched) |
| Enter | Go to the member and focus the editor |
| → / ← | Expand / collapse in the tree (← on a leaf goes to its parent) |
| Type in the list | Goes to the filter box; Esc clears it |

The toolbar has **Expand all**, **Collapse all**, **Follow cursor** (on by default; works at member and region level) and **Sort** (by position, name or kind). Settings are remembered.

## Getting started

After installing, open **View > Other Windows > Code Outline**. The window docks next to Solution Explorer by default.

## Requirements

- Visual Studio 2019 (16.x) with C# support
- C# files only

## Source and issues

[github.com/hanskim431/code-outline](https://github.com/hanskim431/code-outline). MIT licensed.
