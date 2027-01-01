# Build Side Taskbar 2.0.0.0

Use Windows x64, Windows PowerShell, the .NET 8 SDK (tested with 8.0.428) and the 64-bit .NET Framework C# compiler included with Windows. The first build restores NuGet packages for the settings application.

## Build both applications

From the repository root in a fresh checkout, run the following in Windows PowerShell.

```powershell
.\build-all.ps1
```

The script builds the sidebar in `bin/Side.Taskbar.exe` and publishes the settings application and its dependencies in `bin/Settings`.

## Assemble a portable folder

Use a new destination. Keep the complete `Settings` and `Notices` directories beside the executable.

```powershell
New-Item -ItemType Directory -Path portable
Copy-Item bin/Side.Taskbar.exe, LICENSE -Destination portable
Copy-Item bin/Settings, Notices -Destination portable -Recurse
```

## Run the checks

The launcher integration checks need a built or unpacked copy of Tabbed Start. Set `TABBED_START_FIXTURE` to the folder containing the outer `Tabbed.Start.exe` and the `app` subfolder. Adjust the example path below to match your local build.

```powershell
$env:TABBED_START_FIXTURE = (Resolve-Path ..\Tabbed.Start\portable).Path
.\tests\check.ps1
.\tests\dock.ps1
.\tests\group-close.ps1
```

Run the checks in a Windows desktop session. The scripts use temporary fixtures under `bin`.
