---
name: setup
description: Use when the user asks to install MyTools or troubleshoot the loader and SDK.
---

# Set up or repair MyTools

1. Show the source revision, workspace path and plug-in destination. Explain
   that the first build may download Autodesk API packages from NuGet. Obtain
   approval before running setup, installing software or changing the plug-in.
2. Ask the user to close Civil 3D and AutoCAD. Run `.\scripts\setup.ps1`
   interactively. Keep manual reload unless the user explicitly opts in to
   `-EnableHotReload` for a trusted checkout.
3. If the SDK is missing or policy blocks setup, ask the user to follow their
   approved software or plug-in installation process.
4. Have the user reopen Civil 3D, review any security prompt, open a drawing
   and type `MYRELOAD`, then `MYTOOLS`.

If MyTools is missing, check that the installed manifest targets the desired year
and that Civil 3D permits the approved bundle to load at startup.
