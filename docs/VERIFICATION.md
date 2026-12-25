# Verification record

Date: 2026-12-25
Target build: Microsoft Edge `151.0.4129.93` x64

## Automated tests

```text
dotnet test .\EdgeExtensionPatcher.Tests\EdgeExtensionPatcher.Tests.csproj -c Release
Passed: 13, Failed: 0
```

Covered:

- wildcard pattern parsing/matching and anchor requirements;
- state-independent matching (original vs patched bytes);
- PE32+ x64 parsing;
- synthetic PE patch → backup → idempotent second patch → restore;
- ambiguous signature rejection;
- corrupted target rejection;
- invalid/stale backup rejection;
- tested-build patched hash mismatch rejection;
- generic process termination helper kills a running synthetic process by name;
- default Edge 151 catalog contains 7 rules.

Real DLL copy test:

```text
$env:EDGE_PATCHER_REAL_DLL = 'C:\Program Files (x86)\Microsoft\Edge\Application\151.0.4129.93\msedge.dll'
dotnet test ... --filter RealDll
Passed: 2, Failed: 0
```

Result:

- `Inspect` identified `151.0.4129.93`, 7 rules all `Original`;
- `Patch` produced SHA-256 `2d6aac20004cfad619c78b3084b9b09d0b8837386a36f175ff50f3bd7bfbdfdc`;
- all 7 rules evaluated `Patched`;
- backup matched original SHA;
- second `Patch` was a no-op;
- `Restore` returned SHA-256 `2de1091cc0ba4ccd44ca34676568b217ab2019f3f91d5c744f8d86cd1fe85bb7`.

## Isolated Edge copy test

A copy of the full version directory was patched to the same hash and launched with an isolated `--user-data-dir` and remote debugging:

- Fresh profile: `edge://extensions` showed **Developer mode = checked** even though the profile preference was not set beforehand.
- Clicking the developer-mode switch did not turn it off; `Secure Preferences` remained `developer_mode: true`.
- `Load unpacked` option was visible; clicking it opened the native directory picker (the dialog was cancelled during automation).
- `Extensions.loadUnpacked` loaded `tests/fixtures/unpacked-test` (`cbhfbgkipkpfmhkafhlopfoncenpnddb`).
- Relaunched with `--load-extension` pointing at the test extension: the extension card was enabled and a captured startup window showed no “Disable developer mode extensions” bubble.

## Not fully exercised end-to-end

- **CRX drag-and-drop install**: Chromium's CDP `Input.dispatchDragEvent` does not populate the browser-process `DropData` used by `developerPrivate.notifyDragInstallInProgress` / `installDroppedFile`, and the test desktop was in active use, so a real OS drag onto `edge://extensions` was not performed. The `install-verifier-store-trust` (`75→EB`) and `crx-signature-accept` (NOP the `je` after `ReadHashAndVerifyArchive`) rules are verified by:
  - disassembly of the target paths and original byte checks;
  - state-aware rule matching before/after applying all patches;
  - the patcher's exact patched-SHA verification.
- **Other Edge versions**: only `151.0.4129.93` was manually tested. `rules.local.json` and version ranges exist for adding point releases; untested builds are only accepted when every required signature matches uniquely.
- **Widevine/DRM** behavior after disk patch was not tested.
- **UI patch/restore flow via native file picker** was exercised only through the core service and path-argument launch; the patched-copy UI showed the expected `已修补` state and backup absence handling.
- **Automatic termination of all `msedge.exe` processes** is implemented in `TerminateAllEdgeProcesses` and called before patch/restore by default. The kill/wait loop is unit-tested with a synthetic process name; it was not live-tested against the active desktop Edge session during development (to avoid closing the user's open browser).

The installed production DLL was **not** modified during verification. Final check:

```text
2DE1091CC0BA4CCD44CA34676568B217AB2019F3F91D5C744F8D86CD1FE85BB7
```
