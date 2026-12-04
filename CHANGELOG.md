# Changelog

## [1.0.0]

Initial release.

### Added

- Windows WPF application built with .NET 8, with side-by-side Input and Output editors.
- Safe, Standard, Strict and Custom normalization profiles, configurable Unicode normalization forms, whitespace and typographic cleanup.
- Auto, PlainText, Json, Xml and Mixed processing modes, with JSON/XML formatting and minification.
- Embedded JSON/XML detection in ordinary text and logs, preservation of recognizable invalid regions and structured-block statistics.
- Character Inspector with Unicode details, occurrence counts, replacement information, filtering, copying and source navigation.
- Clipboard actions, drag-and-drop, file opening/saving with encoding selection, and optional startup clipboard import and processing.
- Light, Dark and System themes, a quick theme toggle, adjustable editor settings and a multi-resolution application icon.
- Optional processing after paste, file opening or input changes, and automatic copying of successful results.
- Keyboard shortcuts, including F10 for Settings, Ctrl+C fallback to copy all non-whitespace Output, and Esc to exit.
- Optional exit confirmation for uncopied Output, with copy-and-close, discard and cancel actions.
- Persisted user preferences and window layout, cancellable background processing and automated tests.

### Validation

- Release build and all 40 core tests passed on Windows before the documentation-only release preparation.
- Additional temporary WPF smoke checks covered themes, icons, startup clipboard loading, clipboard-copy behavior, live checkbox dependencies and exit confirmation.
