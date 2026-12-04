<p align="center">
  <img src="src/BadWolfTextNormalizer/Assets/BadWolfTextNormalizer.png" width="96" alt="BadWolfTextNormalizer icon">
</p>

<h1 align="center">BadWolfTextNormalizer</h1>

<p align="center">A local Windows utility for cleaning, inspecting and formatting text, JSON, XML and mixed-content logs.</p>

## Overview

BadWolfTextNormalizer is a WPF desktop application built with .NET 8. Paste text or open a file, process it, inspect unusual Unicode characters, and copy or save the result. Processing runs locally without an external service.

## Features

- Side-by-side editable Input and read-only Output with a resizable splitter.
- Unicode normalization, invisible-character cleanup, typographic replacements and configurable whitespace rules.
- JSON and XML formatting and minification, with independent indentation settings.
- Automatic format detection, including multiple JSON/XML blocks embedded in ordinary text or application logs.
- Character Inspector with code points, names, categories, occurrence counts, first positions, actions, replacements, filtering and navigation to the source.
- Clipboard and file import/export, drag-and-drop file opening, and optional startup clipboard automation.
- Light, Dark and System themes, adjustable editor font size, word wrap, persistent settings and application icon.
- Background processing, cancellation and result statistics.

## Getting started

1. Paste text into Input or select **Open file**.
2. Select a processing mode and normalization profile. Auto and Safe are the initial defaults.
3. Click **Process** (or press F5 / Ctrl+Enter).
4. Review the result in Output, then copy it or save it to a file.

**Process & Copy** performs processing and copies the result when processing succeeds. **Swap**, **Clear all** and **Use as input** are available for further editing.

## Processing modes

| Mode | Behavior |
| --- | --- |
| Auto | Detects plain text, JSON, XML or mixed content. |
| PlainText | Applies the selected text normalization rules to the complete input. |
| Json | Validates and formats a complete JSON document or value. |
| Xml | Validates and formats a complete XML document. |
| Mixed | Detects JSON/XML blocks within text, formats them independently and normalizes the surrounding text. |

Auto detection is heuristic. JSON object/array candidates and XML markup are recognized; standalone JSON scalar values are supported in explicit Json mode. Disable automatic detection in Settings to make Auto behave as PlainText.

### Mixed content example

Input:

```text
[INFO] Request: {"name":"BadWolf","enabled":true}
[INFO] Response: <root><status>OK</status></root>
```

Output using two-space indentation:

```text
[INFO] Request: {
  "name": "BadWolf",
  "enabled": true
}
[INFO] Response: <root>
  <status>OK</status>
</root>
```

The selected profile applies to surrounding text, not the recognized structured blocks. Mixed mode reports the number of valid JSON, XML and skipped blocks. Recognizable malformed regions are preserved and reported; an unterminated region may extend to the end of the input. Detection is not a general-purpose parser for arbitrary embedded languages.

### JSON and XML

Select **Minify** to remove formatting whitespace instead of inserting indentation. The option also applies to JSON/XML blocks in Mixed mode, and has no effect on PlainText.

JSON formatting preserves original value tokens, string escapes, numeric notation, property order and duplicate keys. XML formatting preserves lexical markup, attributes, entity references, CDATA and mixed text/element content where applicable. XML formatting is deliberately conservative about whitespace-only leaf values, inline whitespace and xml:space="preserve". XML DTDs and external entity resolution are disabled. Invalid complete JSON or XML documents are returned unchanged with an error.

## Normalization profiles

| Operation | Safe | Standard | Strict |
| --- | :---: | :---: | :---: |
| NFC Unicode normalization | Yes | Yes | Yes |
| Replace selected non-standard spaces | Yes | Yes | Yes |
| Remove soft hyphens, zero-width spaces and BOM characters | Yes | Yes | Yes |
| Replace typographic quotes, dashes, ellipses and selected ligatures | No | Yes | Yes |
| Remove selected additional invisible/control characters | No | No | Yes |
| Remove bidirectional controls and joiners | No | No | Yes |
| Collapse repeated ordinary spaces and trim trailing spaces | No | No | Yes |

**Safe** and **Standard** retain joiners by default. **Strict** can alter emoji sequences and some writing systems; review the output before using it.

**Custom** allows individual rules to be configured in Settings, including NFC, NFD, NFKC, NFKD or no Unicode normalization, line endings, leading/trailing spaces, tabs and blank lines. Editing normalization rules switches the profile to Custom.

## Character Inspector

Press **F6** or select **Inspect**. The inspector reports unusual characters in Input. After processing, it can also show the actions taken on those characters. Inspecting before processing does not modify the editors.

The results can be filtered, copied as tab-separated text or used to select a character's first occurrence in Input.

## Files and clipboard

Open a text file through the file picker or drag a file onto the main window. Select the input encoding when opening or the output encoding when saving.

Supported encodings: UTF-8 (with or without BOM), UTF-16 LE/BE, Windows-1252 and Windows-1251. Auto input encoding detects UTF-8/UTF-16 BOMs, otherwise uses strict UTF-8; it does not guess legacy code pages. Select the appropriate encoding manually if automatic decoding fails.

### Editor and automation settings

| Setting | Behavior |
| --- | --- |
| Load clipboard on startup | Reads the clipboard once at launch. Loads a single copied local text file, an existing absolute local file path (including quoted paths and local file URIs), or ordinary clipboard text into Input. |
| Process clipboard on startup | Processes the imported content into Output. Available only when startup clipboard loading is enabled. |
| Process after paste | Automatically processes pasted text. |
| Process after opening a file | Automatically processes an opened file. |
| Process after input changes | Processes input changes after a short debounce. |
| Copy result automatically | Copies the result when processing succeeds. |
| Confirm exit if output has not been copied | Prompts before closing when Output contains non-whitespace text that has not been fully copied. |
| Word wrap | Wraps long editor lines. |

Startup clipboard loading and processing are separate opt-in settings, both disabled by default. Startup import uses automatic Unicode decoding and does not fetch remote URLs or UNC/network-share paths. Multiple copied files are rejected. A textual path that does not resolve to an existing supported local file is treated as ordinary text. Startup processing is controlled by its own flag rather than the other automatic processing flags.

The optional exit confirmation offers **Copy & close**, **Close without copying**, and **Cancel**. It applies to Esc, the window close button and Alt+F4. Copying all of Output, including with automatic copying, marks the current result as copied. Partial copies do not. Changing Output resets the copied state.

## Keyboard shortcuts

| Shortcut | Action |
| --- | --- |
| F5 / Ctrl+Enter | Process |
| Ctrl+Shift+Enter | Process & Copy |
| Ctrl+Shift+V | Paste and process |
| Ctrl+C | Standard selection copy; if neither editor has a selection, copy all non-whitespace Output. |
| Ctrl+Shift+C | Copy Output |
| Ctrl+O | Open file |
| Ctrl+S | Save Output |
| Ctrl+Shift+Delete | Clear both editors |
| F6 | Character Inspector |
| F10 / Ctrl+, | Settings |
| Esc | Close the main window, respecting the exit confirmation setting. |

## Requirements and build

- Windows 10 or Windows 11.
- .NET 8 Desktop Runtime for running a framework-dependent build.
- .NET 8 SDK and a WPF-capable Visual Studio installation for development (the .NET desktop development workload).

Clone the repository and open BadWolfTextNormalizer.sln, or run the following from the repository root:

```powershell
dotnet restore BadWolfTextNormalizer.sln
dotnet build BadWolfTextNormalizer.sln -c Release
dotnet test BadWolfTextNormalizer.sln -c Release --no-build
```

Publish a framework-dependent Windows x64 build:

```powershell
dotnet publish src/BadWolfTextNormalizer/BadWolfTextNormalizer.csproj -c Release -r win-x64 --self-contained false
```

Run BadWolfTextNormalizer.exe from the publish directory. For a self-contained build, use --self-contained true and distribute the complete publish directory.

## Project structure

```text
BadWolfTextNormalizer.sln
Directory.Build.props
src/
  BadWolfTextNormalizer/          WPF application and Windows integration
  BadWolfTextNormalizer.Core/     Processing and Unicode inspection
tests/
  BadWolfTextNormalizer.Tests/    Automated core tests
```

The application version is centralized in Directory.Build.props. Settings are stored in:

```text
%LOCALAPPDATA%\BadWolf\BadWolfTextNormalizer\settings.json
```

Input and Output contents are not saved as part of application settings. Save or copy results before closing if needed.

See [CHANGELOG.md](CHANGELOG.md) for release history and [LICENSE](LICENSE) for licensing information.
