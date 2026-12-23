# BeniCorn

**BeniCorn v0.2.0** is an experimental open-source user-space compatibility runner for selected Windows Phone 8.1 and Windows 10 Mobile applications on x64 Windows 10/11.

The initial target is Unity 4.x/5.x ARM builds distributed as .appx and .appxbundle. Compatibility is a long-term engineering goal, not a claim that arbitrary mobile games already run.

## v0.2 highlights

- Checked sparse 32-bit guest memory abstraction.
- ARMNT PE32 header validation and an early preferred-base image-copy mapper.
- Unicorn CPU backend scaffold and a clearly marked Dynarmic adapter placeholder.
- HLE export/ordinal registry, guest handle table, module map, and bounded UTF-8/UTF-16 guest string readers.
- AppX/AppXBundle manifest inspection, including identity, capabilities, dependencies, application IDs, and DLL inventory.
- Collectible managed assembly loading infrastructure.
- Structured runtime diagnostics.
- Architecture, compatibility, and roadmap documentation.
- Windows CI build workflow and built-in smoke tests.

## Quick start

Requires the .NET 8 SDK on Windows.

```powershell
dotnet build BeniCorn.sln -c Release
dotnet run --project src/BeniCorn.ManagedHost -- help
dotnet run --project src/BeniCorn.ManagedHost -- self-test
dotnet run --project src/BeniCorn.ManagedHost -- inspect-pe path\to\UnityPlayer.dll
dotnet run --project src/BeniCorn.ManagedHost -- inspect-package path\to\game.appx
```

## 0.3.0-preview (in progress)

- Tested: ARMNT module loading with relocations, imports and section protections; Thumb-2 execution and HLE calls through Unicorn 2 **on Linux only; on Windows the test process currently crashes when executing** (`dotnet run --project tests/BeniCorn.Tests`, set `BENICORN_UNICORN` to the library path).
- `BeniCorn.Gui`: lists packages and shows their manifest data. It does not run them.
- Not implemented: TLS, DllMain startup, WinRT/COM, Direct3D, audio, Dynarmic. No game runs.

## Architecture

- **BeniCorn.Core**: PE32 ARMNT metadata and checked guest memory.
- **BeniCorn.Cpu**: CPU backend abstraction, experimental Unicorn integration, future Dynarmic C-ABI adapter.
- **BeniCorn.Hle**: guest API registry, image mapping, and runtime diagnostics.
- **BeniCorn.ManagedHost**: command-line tools, package inspection, and managed assembly loading.

Managed CIL and ARM native code use separate execution paths. Guest addresses are 32-bit values and must never be dereferenced as host pointers.

## Important limitations

This is still an early foundation, not a working Windows Phone emulator.

- The PE mapper only maps at the preferred image base. It does not apply relocations, resolve imports, initialize TLS, or set final per-section permissions.
- ARM/Thumb interworking and CPU register context are not complete.
- The AppX inspector reads a package manifest and inventory. It does not extract files or inspect the contents of nested bundle packages.
- The managed loader does not emulate the UWP/.NET Native framework surface.
- No WinRT activation, COM ABI, guest process model, D3D11/DXGI, XAudio2, input, or Unity boot pipeline exists yet.
- Unicorn requires a compatible native unicorn.dll. Dynarmic remains a placeholder until its C-ABI bridge is implemented.

See [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md), [docs/COMPATIBILITY.md](docs/COMPATIBILITY.md), and [docs/ROADMAP.md](docs/ROADMAP.md).

## License

MIT. See [LICENSE](LICENSE).
