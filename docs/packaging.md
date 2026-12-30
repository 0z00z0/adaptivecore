# Packaging

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

## Templates

`packaging/` holds the templates below; replace every `{{...}}`. They are the app's own afterwards and are not part of the copy. The app folder is the one holding `config.yaml`.

| Template | Becomes |
|---|---|
| `config.yaml.template` | `config.yaml` in the app folder |
| `Dockerfile.template`, `Dockerfile.dockerignore.template` | `Dockerfile` and `Dockerfile.dockerignore` beside it |
| `repository.yaml.template` | `repository.yaml` in the root of the public repository |
| `build.yml.template` | `.github/workflows/build.yml`: builds in Release and runs the check below, no tests |

The `Dockerfile` restores in its own layer, so it holds one `COPY` line per project the app references, those of the copy included. A project left out fails the publish. Delete the `addon/Directory.Build.props` line where the app has no such file.

## Version

The app's project imports `AdaptiveApp.targets`, which comes with every copy:

```xml
<Import Project="..\AdaptiveCore\AdaptiveApp.targets" />
```

The version carries the commit, or the build time where there is none, as in the image. A rebuilt app therefore serves its stylesheets and scripts under a new address.

## Check

`check-the-build-context.sh` comes with every copy. It needs bash, git and the .NET SDK:

```
bash addon/src/AdaptiveCore/check-the-build-context.sh <app folder> --publish
```

It fails where:

- the `Dockerfile` copies something that is not committed inside the app folder;
- the version in `config.yaml` differs from that of the project the `Dockerfile` publishes, or no line of it runs `dotnet publish` on a `.csproj`;
- a `CLAUDE.md`, `.claude`, `bin`, `obj` or `appsettings*.Development.json` is committed in the app folder.

`--publish` also builds as the image does, without Docker and from nuget.org alone. It does not start the image.

## Release

1. Raise the version in `config.yaml` and in the app project, or the `Directory.Build.props` it takes it from.
2. Add the change log line.
3. Merge to `main` of the public repository. Home Assistant offers the update from there and builds it on the box.

No packages are published.

- **The box builds the image itself**, with nuget.org as its only package source.
- The framework, both base image tags and the `Internal.Assets` package move to a new .NET together.
