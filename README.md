# AdaptiveCore

The common foundation of three Home Assistant apps: Adaptive Lighting, Adaptive Heating and AdaptivePower. An app copies
the projects it needs, unedited, and builds them itself.

- [Adopting the library](docs/adopting.md): everything an app needs to know.
- Build: `dotnet build AdaptiveCore.slnx` with the .NET SDK named in `global.json`.
- Look at the shared pages: `dotnet run --project tools/PageHost`, then http://localhost:5299. Every control and picker is on it, with time in words, names in a row and rooms by floor, with the overviews at `/overview` and `/activity`.
- Tests: `dotnet run --project tests/Adaptive.Core.Tests`. Nothing runs them automatically.

MIT licence.
