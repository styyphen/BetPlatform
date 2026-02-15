# Architecture Tests

This test project enforces service boundary rules documented in:

- `Modern-Architecture-101 bet architectures with apim .md`

## What to Update Before Enforcing in CI

1. Confirm each assembly name and namespace in `ArchitecturePolicy.cs`.
2. Keep one stable assembly marker per deployable project.
3. Ensure all cross-boundary communication uses contracts, not implementation references.

## Local Run

```bash
dotnet restore BetPlatform.slnx
dotnet build BetPlatform.slnx --configuration Release --no-restore
dotnet test tests/ArchitectureTests/ArchitectureTests.csproj --configuration Release --no-build
```

## Strict Mode

Set `ARCH_TEST_STRICT_TARGETS=true` to fail tests when a configured target assembly cannot be loaded.
Set `ARCH_TEST_ASSEMBLY_ROOT=<repo-root>` if assemblies are produced outside default probing paths.
In strict mode, update `ArchitecturePolicy.cs` to real assembly names before enabling CI.
