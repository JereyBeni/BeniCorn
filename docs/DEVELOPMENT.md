# Development guide

## Build and smoke-test

Use the .NET 8 SDK:

```powershell
dotnet restore BeniCorn.sln
dotnet build BeniCorn.sln -c Release
dotnet run --project src/BeniCorn.ManagedHost -- self-test
```

The smoke-test command validates only deterministic managed infrastructure. It does not validate Unicorn native interop or execute a Windows Phone binary.

## Adding an HLE API

1. Identify the exact guest DLL and export name or ordinal.
2. Confirm the target ABI, argument widths, structure packing, and return convention.
3. Add a handler to GuestApiRegistry.
4. Read guest pointers only through GuestMemory and bounded helpers.
5. Represent host objects with GuestHandleTable, never raw host pointers.
6. Add positive and negative tests, including invalid guest pointers and truncated structures.
7. Document the API's supported Windows Phone versions and known differences.

## Native backend rules

- Keep the CPU backend behind IArmCpuBackend.
- Do not expose Unicorn or Dynarmic types from Core or HLE.
- Keep guest addresses 32-bit and use 64-bit intermediates for range checks.
- Treat ARM/Thumb interworking as a required capability, not an optional optimization.
- A native library load failure must produce an actionable diagnostic.
- Never assume a host x64 DLL can be loaded into the guest ARM address space.

## Package handling

Inspect archives without extracting by default. Validate manifest XML with DTD processing disabled. If extraction is later added, normalize paths and reject entries that escape the destination directory.
