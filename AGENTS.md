# Repository Instructions

Validation is delegated to GitHub Actions CI. The server workflow runs `dotnet restore`, `dotnet build`, `dotnet publish`, and discovered .NET test projects on pull requests. The iOS preview workflow (`.github/workflows/ios-preview.yml`) builds the iOS app for the simulator on every push that touches `ios/` and keeps screenshots of the start screen's demo scenes (`DemoMode.swift`) as the run's artifact, so it is also the iOS compile check.

Allowed local commands include read-only inspection commands and targeted file edits. If a change appears to need build, publish, or test verification, leave that verification to CI and mention it in the final response.
