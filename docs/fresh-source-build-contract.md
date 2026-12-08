# Fresh source builds after reconciliation

Status: `[~]` source-only PowerShell follow-up to the Windows handoff. New commands have not run here.

The handoff demonstrated that copying an old-timestamp Core file into an already built tree could leave an old DLL in a subsequent incremental run. Validation now explicitly requests `Rebuild` for each selected test project, still serial with shared compilation and node reuse disabled. `Build.ps1` first rebuilds the App/project graph, stops on any failure, then publishes that same Release configuration with `--no-build`; it does not start a competing compilation. Both scripts set `DOTNET_NOLOGO=1` for the first-run banner issue recorded under redirected Windows PowerShell 5.1.

Use a fresh owned source copy and fresh external results directory. Never run these scripts against the preserved tested source/app checkpoint or concurrently against the same outputs. No user course is opened or changed by these edits. The existing published destination policy remains; source copies keep it separate from tested output.

On Windows, verify the normal build/publish path and the fresh-CLI redirected PowerShell 5.1 path. Also verify the focused runner success/failure summary behavior and a deliberately older-timestamp changed Core file, proving that the built behavior and recorded checker/Core hashes correspond to the current source. Run the full suite only after focused checks. The baseline runner success reported in the incoming handoff predates this change and does not validate it.

Primary command references: [.NET build](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-build) and [.NET environment variables](https://learn.microsoft.com/en-us/dotnet/core/tools/dotnet-environment-variables). Runtime, build and publish configuration must remain consistent; no installer, signing or network updater is introduced.
