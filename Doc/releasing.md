# Releasing a version

For the maintainers of the framework. Publishing a release on GitHub sends its packages to nuget.org and to the [Packages page](https://github.com/warquys/SlTestFramework/packages) of the repository (`.github/workflows/publish.yml`). Users install them from nuget.org: GitHub asks for an account, even for public packages.

The packages are built on a machine that has the server and the modded game: the client mod needs files that GitHub cannot have.

1. Change the version in `Directory.Build.props`, `Client/TestClient.cs`, `Server/FrameworkPlugin.cs`, `README.md` and `Doc/getting-started.md`.
2. Commit and push. The packages name the commit they come from: build them after it.
3. Empty `bin/`, then build the packages:

   ```text
   dotnet pack SlTestFramework.slnx -c Release
   ```

4. Create the release, with the 7 files of `bin/` attached, on the website or with the GitHub CLI. The tag is `v` and the version:

   ```text
   gh release create v0.0.2-beta bin/*.nupkg --target main --prerelease --generate-notes
   ```

The workflow refuses packages whose version or commit is not that of the tag. A published version can never be replaced: a fix needs a new number.

nuget.org trusts the workflow through a [Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing) policy: owner `warquys`, repository `SlTestFramework`, file `publish.yml`, no environment. If the nuget.org account has another name than the GitHub one, the variable `NUGET_USER` of the repository holds it.
