# Marble & Iron: notes for AI assistants (read first)

- Vision: docs/MASTER_BRIEF.md. Decisions: docs/DECISIONS.md (don't silently change APPROVED ones). Roadmap: docs/ROADMAP.md.
- Unity 6 project. Engine-free code lives in assemblies with `noEngineReferences: true` (MI.Core, MI.Portraits.Core, later MI.Sim/MI.Data) and must compile as C# 9 with no NuGet packages, because tests/dotnet compiles it directly.
- Run tests: `dotnet run -c Release --project tests/dotnet` (all must pass before committing). If no .NET SDK is on PATH, use the one bundled with Unity: `"C:\Program Files\Unity\Hub\Editor\6000.6.9f1\Editor\Data\DotNetSdk\dotnet.exe"`.
- Unity batch mode (editor must be closed): `Unity.exe -batchmode -nographics -projectPath . -runTests -testPlatform EditMode -testResults <file.xml> -logFile <file.log>`.
- Randomness: only `MarbleIron.Core.Pcg32` with a `RandomStreams` stream. Never UnityEngine.Random / System.Random in simulation.
- Procedural generation uses integer maths only (D20). Changing generated maps means bumping `TerrainGenerator.Version` and the pinned hash in both `tests/dotnet/TerrainTests.cs` and `TerrainEditModeTests.cs`.
- Portraits: never edit Assets/MarbleIron/Resources/Portraits/V63 or reference/v63. Any composer change must keep all 1,310 goldens byte-exact.
- Work practice (brief §79): smallest complete implementation, integrated into gameplay, tested, documented. Not done just because it compiles.
- Commit messages end with the attribution lines the session provides.
