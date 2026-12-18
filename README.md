# Civil 3D AI Starter

[![Build](https://github.com/peakoshi/civil3d-ai-starter/actions/workflows/build.yml/badge.svg)](https://github.com/peakoshi/civil3d-ai-starter/actions/workflows/build.yml)

Build custom Civil 3D commands in C# and reload them inside your open drawing after a one-time setup, without restarting Civil 3D.
The starter includes working command examples, recipes for common drawing tasks, and manual `MYRELOAD` by default (with opt-in automatic reload).

<picture>
  <source media="(prefers-color-scheme: dark)" srcset="docs/workflow-dark.png">
  <source media="(prefers-color-scheme: light)" srcset="docs/workflow-light.png">
  <img alt="Civil 3D AI Starter build and MYRELOAD workflow with 2024 to 2027 SDK matrix" src="docs/workflow-light.png" width="100%">
</picture>

| Civil 3D | Plug-in runtime | .NET SDK |
| --- | --- | --- |
| 2024 | .NET Framework 4.8 | 8 or newer |
| 2025 and 2026 | .NET 8 | 8 or newer |
| 2027 | .NET 10 | 10 or newer |

Windows CI compiles all four Civil 3D target years and runs offline reload, bundle, and build-receipt checks. Live drawing behavior is separate from CI: test new commands on a disposable drawing in your installed Civil 3D version before using them on a project.

## Set up

1. Clone the repo or extract the ZIP to a local folder you control. Install a
   suitable Microsoft .NET SDK through your approved software process.
2. Close Civil 3D and AutoCAD. Double-click **Setup.cmd** and review the workspace
   and installation paths before confirming. Setup builds against the Autodesk
   packages and installs the loader for your user account.
3. Start Civil 3D and review any plug-in security prompt. Open a drawing, type
   `MYRELOAD`, then type `MYTOOLS` to see the loaded commands.

Setup uses the newest supported Civil 3D it finds. See the advanced guide to pick
a year. If your organization restricts PowerShell or unsigned plug-ins, follow
its approved installation process. [Advanced guide](docs/advanced.md) · [IT guide](docs/for-it.md)

## Build and use commands

Add or update a command in `src/MyTools/Commands/`, run `scripts\build.cmd`,
and type `MYRELOAD` in Civil 3D. For a new command, describe which drawing
objects it should work on and what to do when data is missing.

To opt in to automatic reload, run
`.\scripts\setup.ps1 -EnableHotReload` with Civil 3D closed. Only use this mode
on a local checkout where you trust everyone with write access.

- `MYTOOLS` lists your commands and the reload mode.
- `MYALIGNMENTS` lists alignments with their lengths and stations.
- `MYUPPERDESC` makes COGO point descriptions uppercase. It asks first. `U` undoes it.
- `MYELEVATION` reads a surface elevation where you click.

The default `logs/last-run.txt` records the command name, timing and outcome.
Review diagnostic output before sharing it. Keep production drawings and
drawing exports outside the repository.

## Share or remove

Run `scripts\build.cmd -c Release` to make a bundle for coworkers using the
same Civil 3D year. To remove the development loader, close Civil 3D and AutoCAD
and run `Setup.cmd -Remove`. [Sharing and removal](docs/advanced.md)

[Command recipes](docs/recipes.md) · [Security policy](SECURITY.md) · [MIT license](LICENSE)
