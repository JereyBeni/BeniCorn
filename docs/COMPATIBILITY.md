# Compatibility matrix

This matrix describes implementation status, not a promise that any particular game works.

| Area | Status | Notes |
|---|---|---|
| ARMNT PE32 headers | Partial | Header and section validation exists. |
| Guest memory model | Initial | Sparse checked memory regions with permissions and 32-bit bounds; not yet wired to CPU execution. |
| Unicorn backend | Experimental | Requires a compatible native Unicorn DLL. |
| Dynarmic backend | Not implemented | Requires a stable native C-ABI bridge. |
| PE image mapping | Experimental | Preferred image base only; no relocations/imports/TLS. |
| AppX manifest inspection | Initial | Reads identity, capabilities, dependencies, application IDs and DLL inventory without extraction. |
| AppX bundle inspection | Partial | Lists bundle package filenames; does not inspect nested packages yet. |
| Managed assembly loading | Infrastructure | Collectible loader only; no UWP framework emulation. |
| Win32 HLE | Infrastructure | Export/ordinal registry, guest handles, module table and bounded string readers; no broad API implementation yet. |
| WinRT / COM | Not implemented | No activation factory or ABI implementation. |
| D3D11 / DXGI | Not implemented | No graphics bridge. |
| XAudio2 | Not implemented | No audio bridge. |
| Unity runtime | Not implemented | No game boot pipeline. |

## Reporting bugs

Include the BeniCorn version, Windows version, package architecture, Unity version if known, exact command, and full diagnostic output. Do not upload proprietary game packages unless you have the right to share them.
