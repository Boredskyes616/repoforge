# Original RepoForge WinForms implementation

This folder preserves the original .NET 8 Windows Forms desktop application from commit `67dc17b58fd241b25e19f842dafefadc3525e7f4`, before the Google AI Studio web UI overhaul.

The current application at the repository root is the React/TypeScript/Express web application. The archived desktop application remains buildable separately and is not part of the current web build.

## Build the archived desktop app

From the repository root, run:

```bat
build-winforms.bat
```

Requirements: Windows and the .NET 8 SDK.

Output: `artifacts\RepoForge-WinForms\RepoForge.exe`.

The archive preserves the original source and assets without replacing or mixing them into the current web application.
