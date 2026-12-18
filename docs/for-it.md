# For IT

## Setup and installation

- Install an approved Microsoft .NET SDK. Civil 3D 2024 to 2026 need SDK 8 or newer,
  and Civil 3D 2027 needs SDK 10. Setup uses an eligible SDK already installed.
- `Setup.cmd` runs `scripts/setup.ps1` in Windows PowerShell with `-ExecutionPolicy Bypass`
  for that process only. An execution policy set through Group Policy still applies.
  Setup runs without elevation and downloads the build's Autodesk API packages
  from NuGet if they are missing.
- Setup stages and installs an unsigned loader and its configuration under
  `%APPDATA%\Autodesk\ApplicationPlugins\MyTools.bundle`. Close Civil 3D and AutoCAD
  during installation, updates and removal. Use `Setup.cmd -Remove` to remove it.
- Follow your organization's approval process for unsigned Autodesk plug-ins.
  Civil 3D applies its `SECURELOAD` and `TRUSTEDPATHS` settings to the installed
  loader and any shared bundles.

## Workspace trust

The development loader reads the debug DLL and managed dependencies into memory.
This load bypasses Civil 3D's file-based checks for those workspace DLLs.
The loader requires a fixed local drive and rejects reparse points in the inspected
path. Limit write access to the checkout, build output and installed configuration
to trusted users. Those filesystem checks rely on access controls that prevent
concurrent changes by untrusted users.

The default requires `MYRELOAD` before it loads the tools. `-EnableHotReload`
opts in to automatic reload from the configured workspace while Civil 3D is idle.
Install the loader only where that workspace trust model is acceptable.
Shared bundles use Civil 3D's standard plug-in mechanism.

## Drawing data and diagnostics

Commands can display drawing values in the Civil 3D editor. The loader writes only
the command name, timing and outcome to `logs/last-run.txt`. Logs written before
this change may still contain drawing data and exception messages. Review and
redact diagnostic output, drawings and samples before sharing their contents.
