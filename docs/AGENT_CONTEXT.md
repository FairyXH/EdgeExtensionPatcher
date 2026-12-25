# EdgeExtensionPatcher — Agent Context

## Goal

Lightweight Windows disk patcher for the locally installed Microsoft Edge `msedge.dll`:

- always-on developer mode (UI + internal feature gate + load-unpacked guard);
- suppress the “Disable developer mode extensions” startup warning;
- bypass `InstallVerifier` store trust and CRX3 signature verification failure (per user's explicit choice to accept invalid/unsigned signatures).

## Current state

- Implementation complete: Core engine, WinForms UI, rule catalog, tests, build script, docs.
- Published binary: `dist\EdgeExtensionPatcher.exe` (framework-dependent single file, ~233 KB).
- Verified target: Edge `151.0.4129.93` x64 at
  `C:\Program Files (x86)\Microsoft\Edge\Application\151.0.4129.93\msedge.dll`.
- Original SHA-256: `2de1091cc0ba4ccd44ca34676568b217ab2019f3f91d5c744f8d86cd1fe85bb7`.
- Patched SHA-256: `2d6aac20004cfad619c78b3084b9b09d0b8837386a36f175ff50f3bd7bfbdfdc`.
- Installed production DLL was not left modified.

## Architecture

- `EdgeExtensionPatcher.Core/`
  - `Rules/edge-rules.json`: embedded profile `edge-151-win-x64` (7 rules), range `151.0.0.0`–`151.999.999.999`.
  - `BytePattern.cs`: IDA-style `??` wildcard matching; anchor = longest fixed byte run; requires >=2 consecutive fixed bytes.
  - `PeImage.cs`: PE32+ x64 parser, `.text` locator.
  - `PatchRuleEngine.cs`: evaluates every signature; dedupes same-address matches; rejects missing/ambiguous/mixed states; applies edits only when all rules are `Original`.
  - `RuleCatalog.cs`: loads embedded JSON + optional local `rules.local.json` (same schema, replaces by profile id); validates edit lengths/offsets.
  - `EdgePatchService.cs`: `Inspect` / `Patch` / `Restore`; backup `msedge.dll.edgepatcher.bak`; durable temp write + `File.Replace`; readback verification; `Patch`/`Restore` call `TerminateAllEdgeProcesses` first by default to kill every `msedge.exe` (including background processes) and wait for DLL release; pass `terminateEdgeProcesses:false` in tests.
  - `EdgeLocator.cs`: enumerates standard Edge Application version folders and picks highest version containing `msedge.dll`.
- `EdgeExtensionPatcher/`: WinForms UI; auto-detect/browse; status and rule list; patch/restore with confirmation; requires UAC admin; accepts optional [path] argument for preselecting a DLL.
- `EdgeExtensionPatcher.Tests/`: xUnit; real DLL test gated by `EDGE_PATCHER_REAL_DLL`.
- `tools/analyze.py`: dev-only PE/xref/disasm helper (needs `pefile`, `numpy`, `capstone`). Not part of runtime.

## Rules (151.0.4129.93)

| id | match RVA | edit |
| --- | ---: | --- |
| `devmode-getter` | `0x02A0138F` | entry → `mov eax,1; ret` |
| `devmode-toggle` | `0x0F86A814` | `+11` `8A 54 24 38` → `31 D2 FF C2` (force EDX=1) |
| `devmode-ui` | `0x0F7D8EDE` | `+8` `44 8A 47 02` → `41 B0 01 90` |
| `devmode-load-unpacked` | `0x0F86B818` | `+10` `75 24` → `EB 24` |
| `devmode-warning` | `0x0F772020` | `+0x16` `04→FF`; `+0x23` `08→FF`; two state-specific patterns |
| `install-verifier-store-trust` | `0x04F7360D` | `+14` `75 25` → `EB 25` (scoped to `MustRemainDisabled` branch) |
| `crx-signature-accept` | `0x0B0C0584` | `+36` NOP the `je` after `ReadHashAndVerifyArchive` |

`crx-signature-accept` touches shared CRX verification code; this is documented as a known broader effect. Keyless CRX (no public key/proof at all) may still fail extension ID derivation.

## Commands

```powershell
# all tests
dotnet test .\EdgeExtensionPatcher.Tests\EdgeExtensionPatcher.Tests.csproj -c Release

# real DLL copy integration
$env:EDGE_PATCHER_REAL_DLL = 'C:\Program Files (x86)\Microsoft\Edge\Application\151.0.4129.93\msedge.dll'
dotnet test .\EdgeExtensionPatcher.Tests\EdgeExtensionPatcher.Tests.csproj -c Release --filter RealDll

# release build + tests + publish
powershell -ExecutionPolicy Bypass -File .\build.ps1
```

## Verification notes

See `docs/VERIFICATION.md`. Summary: 13 unit tests pass; real DLL copy test passed; isolated Edge copy confirmed dev mode is checked, cannot be toggled off, load-unpacked works, and no warning bubble appears with an unpacked extension loaded. CRX drag/drop install was not exercised end-to-end because CDP cannot populate Chromium's browser-process `DropData`; those two rules are verified statically and via state/byte checks.

## Known issues / next steps

- If Edge updates beyond `151.x`, add a profile/rule pack to `rules.local.json` after re-running the analysis with `tools/analyze.py`; do not simply copy offsets.
- The UI currently knows “unpacked extension” and real DLL copy tests; CRX install path should be manually tested by the user with an actual OS drag onto `edge://extensions` when convenient.
- Automatic termination of all `msedge.exe` processes was added by request and is covered by code review/build; it was not live-tested against the user's active Edge session to avoid closing their browser.
- Widevine/DRM and AV behavior after patching not tested.
- `logs/` is gitignored; test copies/profiles there are disposable.
