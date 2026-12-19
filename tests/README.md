# Offline checks

Run on Windows with the .NET 10 SDK. The checks use synthetic fixtures and run
without a Civil 3D installation or Autodesk packages.

```powershell
dotnet run --project tests/OfflineChecks.csproj
dotnet run --no-build --project tests/OfflineChecks.csproj -- --auto
powershell -NoProfile -File tests/bundle.tests.ps1
pwsh -NoProfile -File tests/publish.tests.ps1
powershell -NoProfile -File tests/setup.tests.ps1
pwsh -NoProfile -File tests/setup.tests.ps1
```

The checks inject a failed bundle rename, a missing dependency, malformed
builds and rejected command registrations. They use a stub registry to verify
how the loader recovers. Civil 3D's native registry and spreadsheet import
behavior require separate checks in those applications.
