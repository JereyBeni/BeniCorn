# BeniCorn

BeniCorn is an experimental, open-source, user-space compatibility runner for selected Windows Phone 8.1 and Windows 10 Mobile applications on x64 Windows 10/11.

The initial target is Unity 4.x/5.x ARM builds distributed as `.appx` and `.appxbundle`. Compatibility is a long-term goal, not a claim that arbitrary mobile games already run.

## Architecture

- **BeniCorn.Core**: PE32 ARMNT metadata parsing and, later, guest image mapping and relocations.
- **BeniCorn.Cpu**: `IArmCpuBackend`, Unicorn execution backend, and a future Dynarmic C-ABI adapter.
- **BeniCorn.Hle**: guest-to-host API dispatch and future Win32/WinRT compatibility services.
- **BeniCorn.ManagedHost**: package inspection, managed assembly loading, and application lifecycle.

Managed CIL and ARM native code use separate execution paths. ARM guest addresses are 32-bit values and must never be dereferenced as host pointers.

## Current status

**Milestone 1: initial scaffold and PE32 ARMNT header inspection.**

The PE parser validates the DOS header, PE signature, ARMNT machine type, PE32 optional header, section table, raw section ranges, and basic image bounds. It does not map or execute native code.

The Unicorn backend expects a compatible `unicorn.dll` beside the executable or on the DLL search path. The Dynarmic backend is intentionally a placeholder until a stable C-ABI bridge is supplied.

## Build

Requires .NET 8 SDK on Windows:

```powershell
dotnet build BeniCorn.sln -c Release
dotnet run --project src/BeniCorn.ManagedHost -- path\to\UnityPlayer.dll
```

## Important limitations

- No AppX/AppXBundle extraction yet.
- No PE image mapping, base relocations, imports, or TLS handling yet.
- No ARM/Thumb trap integration or guest OS implementation yet.
- No WinRT/COM, D3D11/DXGI, XAudio2, or input implementation yet.
- No guarantee that a particular Unity game is compatible.

## License

MIT. See [LICENSE](LICENSE).
