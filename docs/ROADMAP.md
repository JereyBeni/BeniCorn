# Roadmap

## v0.2 - early runtime foundation

- [x] Checked sparse guest memory model with 32-bit address arithmetic.
- [x] First PE32 ARMNT image-copy mapper at the preferred image base.
- [x] Explicit HLE export and ordinal registration.
- [x] AppX manifest inspection without automatic extraction.
- [x] Collectible managed assembly loading infrastructure.
- [x] Structured runtime logging.
- [x] Guest handle table with opaque 32-bit IDs.
- [x] Guest module range registry.
- [x] Bounded UTF-8 and UTF-16 guest string readers.
- [x] AppX capability, dependency and application inventory.
- [ ] Parse and apply ARM/Thumb base relocations.
- [ ] Parse imports and build guest-to-HLE thunks.
- [ ] Add section-specific memory protections and zero-fill tests.
- [ ] Add ARM/Thumb interworking tests and CPU register context.
- [ ] Inspect nested packages inside AppX bundles.
- [ ] Implement WinRT activation and COM object model.
- [ ] Add package capability and dependency analysis.
- [ ] Add guest process/thread, synchronization, and handle tables.
- [ ] Add graphics, audio, input, and app lifecycle adapters.

## v0.3 - loader and API compatibility

- PE relocation and import pipeline.
- Guest module loader and export tables.
- ARM/Thumb mode switching and CPU state snapshots.
- Win32/WinRT API coverage selected from real application traces.
- Automated PE, memory, package, and HLE regression tests.

## v0.4 - Unity application bring-up

- AppX package deployment model and manifest validation.
- Unity native/managed dependency inventory.
- Minimal app lifecycle and input.
- Rendering and audio backend prototypes.
- Test against legally obtained, unmodified sample packages.

## Compatibility policy

A feature is considered supported only when it has a test and a documented compatibility result. "Parses", "loads", and "executes" are separate states.
