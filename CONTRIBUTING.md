# Contributing to Folio

Thanks for taking the time to contribute! 🎉 Folio is an open-source project and every improvement — a bug report,
a documentation fix, a new test or a feature — is welcome.

## Code of conduct

This project follows the [Contributor Covenant Code of Conduct](CODE_OF_CONDUCT.md). By participating you agree to
uphold it. Report unacceptable behaviour to <cesariosingeve@gmail.com>.

## Ways to contribute

- **Report a bug** with the [bug report template](https://github.com/Cesario-sgv/Folio/issues/new/choose).
- **Request a feature** with the [feature request template](https://github.com/Cesario-sgv/Folio/issues/new/choose).
- **Improve documentation** — typos, unclear steps and missing examples all count.
- **Write code** — look for issues labelled `good first issue` or `help wanted`.
- **Share Folio** — a star or a mention helps more developers find the project.

## Development setup

Requirements: Windows 10/11 and the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0).

```powershell
git clone https://github.com/Cesario-sgv/Folio.git
cd Folio
dotnet build Folio.csproj -c Release
.\bin\Release\net8.0-windows\win-x86\Folio.exe
```

Useful commands:

| Command | What it does |
|---|---|
| `.\build.ps1` | Release build via `dotnet build` |
| `.\build.ps1 -Publish` | Single-file framework-dependent build in `dist\` |
| `.\build.ps1 -Publish -SelfContained -Runtime win-x64` | Self-contained single-file build |
| `.\bin\Release\net8.0-windows\win-x86\Folio.exe --selftest` | Runs the acceptance self-test and writes `folio-selftest.txt` |

The project has **no NuGet dependencies** — keep it that way unless there is a very strong reason.

## Making a change

1. **Open an issue first** for anything larger than a small fix so the direction can be agreed before you write a
   lot of code.
2. **Fork and branch** from `main`: `git checkout -b feat/short-description` or `fix/short-description`.
3. **Keep commits focused.** Small, self-contained commits with clear messages are easier to review. We follow the
   [Conventional Commits](https://www.conventionalcommits.org/) style, e.g.:
   - `feat(canvas): add ellipse snapping`
   - `fix(storage): keep undo history after restart`
   - `docs(readme): clarify publish steps`
4. **Match the surrounding code.** The codebase prefers compact C# in the existing style (see `.editorconfig`);
   UI text is in Portuguese and lives in the view layer.
5. **Test your change.**
   - Run the self-test (`Folio.exe --selftest`) and make sure it is still green.
   - Add a check in `src/Core/SelfTest.cs` when you change engine behaviour (ink pipeline, recognition, storage,
     export).
   - Describe any manual testing in the pull request.
6. **Update the docs** if behaviour, shortcuts or storage formats change.
7. **Open a pull request** against `main` and fill in the template. Link the issue it closes (`Closes #123`).

## What reviewers look for

- The change is focused and does not break existing behaviour.
- The self-test still passes.
- New engine logic is covered by a self-test check.
- Public behaviour changes are reflected in the README or `docs/ARCHITECTURE.md`.

## Reporting security issues

Please do **not** open a public issue for security problems — see [SECURITY.md](SECURITY.md).

## License

By contributing, you agree that your contributions are licensed under the [MIT License](LICENSE).
