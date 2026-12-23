# BeniCorn architecture

BeniCorn is a user-mode compatibility project, not a full virtual machine. The host remains x64 Windows; guest pointers and handles are represented as 32-bit guest values and must never be cast to host pointers.

## Execution domains

- **Managed CIL**: loaded in a collectible .NET AssemblyLoadContext. The guest framework surface must be provided by explicit compatibility assemblies or HLE services; loading an assembly alone does not make a UWP application.
- **ARMNT native code**: mapped into a 32-bit guest address space and executed by an ARM CPU backend. ARM and Thumb code may coexist in one image, so a production backend must support mode changes and correct interworking.
- **HLE**: guest imports resolve through a module/export registry. Each API implementation must validate guest pointers, lengths, handles, and structure layouts before accessing guest memory.
- **Host services**: graphics, audio, input, filesystem, networking, and lifecycle are adapters with explicit capability reporting.

## Address-space invariants

1. Guest addresses are unsigned 32-bit values.
2. Guest address arithmetic is checked using a 64-bit intermediate.
3. Guest memory permissions are enforced by the memory abstraction and CPU backend.
4. Guest handles are opaque IDs, never host handles or pointers.
5. Guest handles are allocated from a host-side table and are never raw pointers.
6. Guest strings are read with explicit length bounds and checked address arithmetic.
7. All package paths are treated as untrusted input. Package inspection must not extract files automatically.

## Native image loading order

1. Parse and validate DOS, COFF, optional, and section headers.
2. Reserve guest image space.
3. Copy headers and section raw data; zero-fill virtual tails.
4. Apply base relocations if the preferred base is unavailable.
5. Resolve imports to HLE thunks or explicitly supported guest modules.
6. Set final per-section permissions.
7. Initialize TLS and process structures when implemented.
8. Transfer control to the entry point with the correct ARM/Thumb state.

The current preferred-base mapper is deliberately an early milestone: it does not relocate, resolve imports, initialize TLS, or set per-section permissions.

## Compatibility layers

Do not claim Windows Phone compatibility merely because a PE parses or a managed DLL loads. Real applications depend on WinRT activation, COM ABI details, app-model lifecycle, capabilities, graphics/audio APIs, and Unity-specific behavior. Each layer needs independent tests and compatibility notes.
