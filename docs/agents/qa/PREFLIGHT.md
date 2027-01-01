# Preflight Procedure

Run this before the GUI test pass. Run every command from the QA worktree root (`qa.md` `## Where it runs`): the main folder has the same files, so a command run there passes on the wrong build.

## 1. Verify the registered add-in path

Check this first, so any re-registration is raised with the user at the start rather than discovered after the build. Confirm that SolidWorks will load the QA worktree's dev build and not an installed release copy or another checkout:

```powershell
reg query "HKLM\SOFTWARE\Classes\CLSID\{7C3E9A2F-4B61-4D8F-A2E5-1F6C9B3D8E47}\InprocServer32" /s
```

Check the `CodeBase` value. It must point to the QA worktree's `SwInventreeAddin\bin\Debug\net48\SwInventreeAddin.dll`. If it points to `C:\Program Files\SwInventreeAddin\SwInventreeAddin.DLL`, the installer ran since the last dev registration; if the key is missing, nothing is registered. Both need step 2.

Ignore the `Assembly` version in the registry — it is the version that was registered at install time and does not need to match the current build.

## 2. Register the dev build with SolidWorks (only if needed)

Per ADR-0007, registration is one-time per DLL path. Rebuilding in place is covered.

If step 1's `CodeBase` is correct, skip to step 3.

Re-register only when:
- The `CodeBase` path is wrong or missing,
- The add-in fails to load in SolidWorks,
- The user explicitly asks to re-register.

When re-registration is needed, tell the user now. It runs after the build (step 4), because `DevRegister.ps1` needs the built DLL. Run it as Administrator:

```powershell
Start-Process PowerShell -ArgumentList "-NoProfile -ExecutionPolicy Bypass -File `"$(Get-Location)\DevRegister.ps1`"" -Verb RunAs -Wait
```

Alternatively, the user may right-click `DevRegister.bat` and select **Run as administrator**.

If this shell is not running as Administrator, the elevation prompt may not appear and the registry will not be updated. In that case, ask the user to run `DevRegister.bat` as Administrator manually.

After registration, run step 1's query again to confirm the path. The user must restart SolidWorks.

## 3. Close SolidWorks

Check whether `SLDWORKS.exe` is running:

```powershell
Get-Process SLDWORKS -ErrorAction SilentlyContinue
```

Also check for any SolidWorks helper processes that can keep the add-in DLL open (e.g. `sldworks_fs`):

```powershell
Get-Process | Where-Object { $_.Name -like 'sldworks*' } | Select-Object Name, Id
```

If any are running, ask the user to close them and confirm before continuing. Building or registering while SolidWorks (or its helpers) is running can lock the add-in DLL. Unit tests (`dotnet test`) are an exception — they build into a separate `bin_unit_test` folder and can run while SolidWorks is open.

## 4. Build

```powershell
dotnet build "Solidworks Inventree Add-In.sln" --disable-build-servers
```

If the build fails, stop and ask the user to fix the branch before QA.

If step 2 found re-registration needed, the user runs it now (step 2), then continue.

## 5. Run unit tests

```powershell
dotnet test "SwInventreeAddin.Tests/SwInventreeAddin.Tests.csproj" --disable-build-servers
```

If tests fail, stop and ask the user to fix the branch before QA.

## 6. Verify the built assembly version matches the git-derived version

Run the preflight version check from `SwInventreeAddin\VerifyVersionMatch.ps1`. It compares the git-derived version (from `SwInventreeAddin\SetGitVersion.ps1`) with the built assembly version and prints one line.

```powershell
powershell -NoProfile -File "SwInventreeAddin\VerifyVersionMatch.ps1"
```

- `OK: 2.0.0.138` — the versions match; continue.
- `MISMATCH: git 2.0.0.138 vs assembly 1.0.0.0` — the build pipeline may be defaulting the version. Stop and ask the user to fix the branch before QA.

If the git tag is missing (e.g., a shallow clone or no tags), both sides resolve to `0.0.0.0` and the script still reports `OK`. For QA on a development branch this is expected to match the tag-derived version.

## 7. Share the built version and confirm InvenTree configuration

Before the first walk question, state the built version from step 6 (e.g. `2.0.0.738`) so the user can glance at the add-in's **Settings** window when they open SolidWorks. This is shared information, not a gate — do not ask for confirmation.

The InvenTree server URL and API key must already be configured in the Task Pane. Ask the user to confirm before starting GUI testing.
