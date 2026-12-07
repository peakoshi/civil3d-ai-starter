# Advanced

## Sharing your tools with coworkers

Build a release copy:

```
scripts\build.cmd -c Release
```

The output is `build\<year>\Share\MyTools-Shared.bundle`. A coworker using the
same Civil 3D year copies the whole folder into `%APPDATA%\Autodesk\ApplicationPlugins`
with Civil 3D closed. On restart, they can review any plug-in security prompt.
Update the entire folder when a new copy is ready. Install either the development
loader or the shared copy on a computer to avoid duplicate commands.

`build\<year>\Release\MyTools.dll` also works with `NETLOAD`, once per session.
Keep its extra dependencies beside it. The Startup Suite in `APPLOAD` does not
take .NET DLLs.

## Picking the Civil 3D version

The build uses the newest supported Civil 3D it finds. To pick a year, set it in
`Directory.Build.props`:

```xml
<Civil3DYear>2025</Civil3DYear>
```

Close Civil 3D and rerun `Setup.cmd` to install the matching loader. Each year has
its own build output and package restore files.

## How reloading works

1. Setup stages a complete bundle and swaps it into
   `%APPDATA%\Autodesk\ApplicationPlugins\MyTools.bundle`. It restores the old
   bundle if the final rename fails. If setup is interrupted during the swap,
   a subsequent install or removal recovers the parked bundle.
2. A successful debug build publishes `build\<year>\Debug\current.txt` after
   staging its DLL, managed dependencies and optional PDB in a versioned folder.
3. `MYRELOAD` reads the published build into memory and validates all commands
   before updating registrations. A rejected build leaves the previous tools
   active when registration recovery succeeds. If Civil 3D also rejects
   recovery, commands pause until a successful reload or restart.
4. With `-EnableHotReload`, the loader checks for builds when a drawing is open and
   Civil 3D is idle. Failed attempts retry after a short delay. `MYRELOAD` retries
   immediately.

Debug builds include a `CommandClass` marker so Civil 3D leaves command
registration to the loader. Release builds use Civil 3D's standard registration.
The approach follows the [DevReload](https://github.com/shtirlitsDva/DevReload) project.

Loaded builds remain in memory. Close Civil 3D occasionally during long development
sessions. With Civil 3D closed, you can delete the generated `build/` directory
to reclaim space and then rebuild to publish a new snapshot.

## Visual Studio and extra packages

Open `MyTools.sln`. To stop on breakpoints, start Civil 3D and use
**Debug > Attach to Process** in Visual Studio to attach to `acad.exe`. Build
and use `MYRELOAD`, or wait for automatic reload if you enabled it.

The debug snapshot includes managed runtime DLLs that the build copies from NuGet
packages. On Civil 3D 2024, restart Civil 3D after changing package versions.

## Removing it

Close Civil 3D and AutoCAD, then run `Setup.cmd -Remove`.
This removes the development bundle. For a shared copy, remove the entire
`MyTools-Shared.bundle` folder from `%APPDATA%\Autodesk\ApplicationPlugins`.
