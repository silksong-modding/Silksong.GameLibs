## Build instructions

This section is for people wanting to generate the package for a new game version; if you are just creating mods this section is not relevant
to you.

To build this package, you should have ready:

- The version(s) of the game you want to mod
- The dotnet CLI to build
- [Highly recommended] The [Fallout global tool](https://docs.fallout.build/getting-started/installation) with shell completion
  configured

This package uses [Fallout](https://docs.fallout.build) as a build system. The Fallout global tool is not required, but is recommended for
additional features such as shell completion and secret management. If you don't want to use the global tool, you can use one
of the bootstrap scripts (`build.ps1` for powershell, or `build.sh` for bash) in place of `fallout`
in all of the example commands below.

### Common Parameters

The following parameters are supported in all build targets except for Clean:

- `--target-silksong-versions`: The versions of Silksong to run the command for. Multiple versions can be specified separated
                                by spaces, e.g. `--target-silksong-versions 1.0.29980 1.0.30000`. If not specified, the command
                                will run for all known versions.
- `--dry-run`: Treats the build as a dryrun build. Actions will be logged, but not performed. This is helpful for testing and
               verification purposes

### Secret Parameters

Certain parameters contain highly sensitive information like NuGet tokens or Steam passwords. Rather than enter/store these
in plaintext, you can use Fallout's secret management tooling. The recommended way to do this is as follows:

1. Create an empty json file at `.fallout/parameters.local-secrets.json` and copy the `$schema` from `parameters.json`. This
   file is gitignored so you can use your own secrets
2. Run `fallout :secrets local-secrets`, choose a password, and use the interface to enter your secrets, then save.
3. In future runs requiring secrets, provide the flag `--profile local-secrets` to load your encrypted secrets from the file.
   You will be prompted to re-enter the chosen password

Refer to [Fallout's documentation](https://docs.fallout.build/docs/global-tool/secrets) for additional detail.

There are also less-secure ways to enter secrets, should you choose to do so:

- With command line flags as usual (preferred for future CI use cases)
- In a `parameters.<profile>.json` entry using plaintext instead of Fallout's encryption mechanism
- In an environment variable, such as `NUGET_API_KEY`, `FORGE_NUGET_API_KEY`, or their `FALLOUT_`-prefixed forms

### Preparing game files

If adding support for a new patch, the first step is to record the version and manifest IDs for each depot at that version
in `build/SilksongVersionInfo.cs`.
- For the latest patch, run `fallout get-current-version-info`. This will retrieve the latest manifests and game version without
  needing to open the game.
- For older patches, use [SteamDB](https://steamdb.info/app/1030300/patchnotes/) to find the patch corresponding to the release
  date and copy down the manifest IDs from the bottom of each depot's section. You will need to downpatch and launch the game
  if you don't know the game version.

Game files can be downloaded using `fallout download-depots`. This will prompt you to log into Steam. You must own the game on
Steam to use this tooling. By default, a Steam Guard QR code will be generated to log in without typing your username and password.
Using a QR code is the most secure way to log in to Steam if possible, as the credentials are never stored outside program memory
and therefore cannot be leaked. If QR code login is not available (e.g. because of https://github.com/silksong-modding/Silksong.GameLibs/issues/16)
the secret parameters `--steam-user` and `--steam-password` can be used to log in by credentials, which is especially useful if
you do not have 2FA/Steam Guard. See the section about secret management above for best practices.

If you have the game on another platform like GOG you can also manually copy the content of the `Managed` folder to the 
`ref/<game version>`, preferably with the Windows copy of the game for consistency. However, it is generally harder or impossible
to access very old versions of the game from non-Steam platforms.

Adding/removing assemblies in the build and/or publicization can be done by adjusting the SystemFiles and GameFiles item groups
in the csproj.

### Building packages

Packages can be built using `fallout package`. Packaging requires game files to be available in the `ref` folder. Steam users
can accomplish this with the `download-depots` target as detailed above.

### Generating changelogs

A Markdown changelog of API changes between two game versions can be generated with `fallout diff-versions`, passing exactly
two versions, oldest first, e.g. `fallout diff-versions --target-silksong-versions 1.0.29980 1.0.30000`. Game files for both
versions must be available in the `ref` folder.

The changelog lists added, removed and changed namespaces, types and members (fields, properties, events and methods) at every
accessibility, which makes it useful for mods that use publicizers, reflection or Harmony. Compiler-generated code and method
bodies are not compared. Parameter names are compared, since Harmony patches can bind arguments by name. The diff covers
`Assembly-CSharp`, `Assembly-CSharp-firstpass`, `PlayMaker` and `TeamCherry.*`; to change this, edit `DiffedAssemblyGlobs`
in `build/Build.cs`.

The output is written to `bin/diffs/<old version>_<new version>.md` by default, or to a path given with `--diff-output`.

### Publishing packages

Packages can be published using `fallout publish`. Packages are pushed to both the
[forge NuGet feed](https://git.silksong-modding.org/silksong-modding/-/packages) and nuget.org, so two keys are required:

- `--forge-nuget-api-key`: a git.silksong-modding.org access token with package write scope
- `--nuget-api-key`: a nuget.org API key with the appropriate publishing scope

See the section about secret management above for best practices.

The publishing target has several guard rails to prevent incorrect publishes. Before publishing it will:

1. Clean and rebuild old build artifacts
2. Check that you are on the main branch and that it is up to date with origin/main
3. Check that you have no uncommitted changes

### Cleaning up

Build artifacts can be cleaned up with `fallout clean`.

### Combining targets

Fallout supports chaining targets and will ensure that they execute in the correct order. For example, to download depots, build,
and publish from a fresh state, you might do `fallout clean download-depots publish` and all 3 targets will be executed. You can
use `fallout --plan` to visualize the order targets will be executed.
