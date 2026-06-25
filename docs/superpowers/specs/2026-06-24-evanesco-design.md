# Evanesco Design

## Goal

Build one portable `Evanesco.exe` for Windows 10/11. User drops one file or folder, clicks **Remove Metadata**, and sees ExifTool output.

## UI

- Small fixed window titled **Evanesco**
- Evanesco icon on window and executable
- One drag/drop panel accepting one file or one folder
- Selected full path shown
- One **Remove Metadata** button
- Read-only output panel showing current run
- New drop clears previous output
- Button runs immediately; no confirmation

## Behavior

- File: `exiftool -all= -overwrite_original "<path>"`
- Folder: same command plus `-r`, processing all nested folders
- UI stays responsive while ExifTool runs
- Button disables during execution
- Success and failure output both appear in result panel
- Invalid/missing path is rejected without launching ExifTool

## Packaging

- Native C# WinForms; no third-party UI framework
- Official 64-bit ExifTool package embedded as a ZIP resource
- On launch, private ExifTool runtime extracts to the target computer's writable Windows temporary folder
- Runtime moves to an app-owned retired-temp folder on normal exit; stale active folders move there on later starts
- No installation, PATH edit, admin access, or Windows-folder files
- Published artifact: one `Evanesco.exe`

## Scope

No settings, history, batch list, context-menu integration, updater, installer, telemetry, or network access.

## Verification

- Unit checks for command arguments, one-item selection, recursive folder mode, runtime extraction, and output capture
- Integration test removes metadata from a disposable sample file
- Manual drag/drop test in visible app
- Clean-machine dependency check using executable inspection and isolated launch
