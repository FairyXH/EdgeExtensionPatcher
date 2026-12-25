# Third-party notices

This project reuses patch pattern data and design ideas from the following open-source projects. It is not affiliated with or endorsed by Microsoft, Google, Chromium, or the projects below.

## Ceiridge/Chrome-Developer-Mode-Extension-Warning-Patcher

- URL: https://github.com/Ceiridge/Chrome-Developer-Mode-Extension-Warning-Patcher
- License: GNU General Public License v3.0
- Reused: `DevModeBubbleDelegate::ShouldIncludeExtension` patch pattern for Edge 151, the multi-signature/version-tagged patch rule format and the idea of scanning `.text` for patched functions.

The project is distributed under GPL-3.0; see `LICENSE`.

## Huytdn123/chrome-mv2-patch

- URL: https://github.com/Huytdn123/chrome-mv2-patch
- License: MIT, Copyright (c) 2026 Sketchy
- Reused: approach for patching the `InstallVerifier::MustRemainDisabled` inlined `from_webstore` check (`jne` → `jmp`), `.text`-unique signature matching, fail-closed behavior, and backup/restore workflow. The Edge 151 rule in this project was independently derived from the local binary and references that approach; no third-party source files are bundled.

## Sketchystan1/chrome-mv2-patch

- URL: https://github.com/Sketchystan1/chrome-mv2-patch
- License: MIT, Copyright (c) 2026 Sketchy
- Reused: design ideas for fail-closed signature relocation across point releases and explicit backup/restore UX.

## References consulted

- Chromium source (`components/crx_file/crx_verifier.cc`, `extensions/browser/install_verifier.cc`, `chrome/browser/extensions/api/developer_private/`) for understanding the original checks.
- Chromium `developerPrivate` API behavior for `loadUnpacked` / `installDroppedFile`.
- `happymimimix/Edge-Unlocker` for problem framing only (no source or binary reused).

## MIT License (applies to the MIT-licensed projects above)

Copyright (c) 2026 Sketchy

Permission is hereby granted, free of charge, to any person obtaining a copy
of this software and associated documentation files (the "Software"), to deal
in the Software without restriction, including without limitation the rights
to use, copy, modify, merge, publish, distribute, sublicense, and/or sell
copies of the Software, and to permit persons to whom the Software is
furnished to do so, subject to the following conditions:

The above copyright notice and this permission notice shall be included in all
copies or substantial portions of the Software.

THE SOFTWARE IS PROVIDED "AS IS", WITHOUT WARRANTY OF ANY KIND, EXPRESS OR
IMPLIED, INCLUDING BUT NOT LIMITED TO THE WARRANTIES OF MERCHANTABILITY,
FITNESS FOR A PARTICULAR PURPOSE AND NONINFRINGEMENT. IN NO EVENT SHALL THE
AUTHORS OR COPYRIGHT HOLDERS BE LIABLE FOR ANY CLAIM, DAMAGES OR OTHER
LIABILITY, WHETHER IN AN ACTION OF CONTRACT, TORT OR OTHERWISE, ARISING FROM,
OUT OF OR IN CONNECTION WITH THE SOFTWARE OR THE USE OR OTHER DEALINGS IN THE
SOFTWARE.
