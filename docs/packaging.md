# Packaging

This guide is complete for adoption: reading the source is not needed, and a missing part is a fault in the guide.

`packaging/` holds templates for `Dockerfile`, `Dockerfile.dockerignore` and `config.yaml`; replace every `{{...}}`. They are the app's own afterwards and are not part of the copy.

`check-the-build-context.sh` comes with every copy:

```
bash addon/src/AdaptiveCore/check-the-build-context.sh <folder with config.yaml> --publish
```

It fails where the Dockerfile copies something that is not committed inside that folder. `--publish` also builds as the image does, without Docker. It does not start the image.

- **The box builds the image itself**, with nuget.org as its only package source.
- The framework, both base image tags and the `Internal.Assets` package move to a new .NET together.
