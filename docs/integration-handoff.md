# Integration handoff

The source/app in this package is the independent **0.13 course authoring branch** built on local tested 0.12. Do not overwrite the primary saved artifact with it until its later clipboard source has been reconciled.

The primary artifact was freshly resolved as `libfile_fde3_f-2d44d1e7e2f48191b7c94d9bf42505e7_8a13f023fba081918b2ad915bd4ac2bb`, backing file `file_000000002d0c81faac3532a5ac2e9e42`, revision 20, 4,341,937 bytes, modified 2026-11-22T21:24:33Z. It remains unchanged. Its whole ZIP has no extracted text. The current download helper failed at the app request with DNS; the resolved-file transfer then failed at download with DNS. No partial file was installed and no retry was made after either transfer failure.

The new production feature consists of three new files and five small integration changes:

- `src/StoryCanvas.Core/StoryCourseOrganization.cs`: new operation-specific graph, ownership, organization and history implementation.
- `src/StoryCanvas.App/CourseOrganizationDialog.cs`: actual organization dialog.
- `src/StoryCanvas.App/MainWindow.CourseOrganization.cs`: toolbar action and refresh integration.
- `Models.cs`: internal open-project identity on StoryScene.
- `StoryProject.cs`: attach that identity when loading source scene models.
- `MainWindow.xaml`: toolbar button and branch version label.
- `MainWindow.xaml.cs`: enable the toolbar button when a project is loaded and not busy.
- `StoryCanvas.App.csproj`: set the isolated branch version to 0.13.0.

No existing clipboard source file was modified. The integration patch and baseline/current source hashes in `integration/` identify the exact changes without requiring wholesale replacement of newer source files. Three existing WPF regression harness paths were adapted to this branch root; their production behavior was not changed. Dedicated Core/WPF organization checks and a serial validation/build script are included.

On resume, fetch the latest primary artifact; inspect its development status and any valid lease first. Preserve all pending/newer work. Compare the integration baseline hashes before applying patches. Incorporate the new files and minimal edits alongside the clipboard branch, compile and rerun the necessary checks, then replace the primary only with a freshly resolved expected version. Do not assume revision 20 will remain current.

The integration patch passed a dry run against the untouched local 0.12 baseline with `git apply --check --ignore-whitespace integration/course-organization.patch`. The flag accommodates the baseline Windows line endings. Apply only after the exact baseline hashes match; otherwise merge the small edits manually. Reconciled file bytes can differ from the branch hashes through line endings, so compare normalized content and rerun compilation/checks rather than treating a whitespace change as a tested binary.
