# Evanesco

- [x] Confirm requirements and design
- [x] Choose native WinForms single-EXE architecture
- [x] Acquire official ExifTool package
- [x] Write failing core tests
- [x] Implement core behavior
- [x] Write failing runtime tests
- [x] Implement embedded runtime
- [x] Build minimal UI
- [x] Build single EXE
- [x] Run unit and integration verification
- [ ] Visually verify app
- [x] Prepare GitHub-ready public repository files
- [x] Add license, third-party notices, support/security wording, and release notes
- [x] Verify build/tests/release hash after repository packaging
- [ ] Publish to `jokwa135/Evanesco`

## Review

- Core TDD: RED missing `Core.cs`; GREEN all argument checks passed.
- Runtime TDD: RED missing `ExifToolRuntime`; GREEN all extraction/security checks passed.
- Official ExifTool 13.59 64-bit ZIP embedded; SHA-256 `44B512B25AF500724BA579D0A53C8FC5851628B692DD5E5D94AE4A15C2CBA9EC`.
- Real metadata removal passed for one file and recursive nested folders.
- Video bug fixed: MP4/MOV QuickTime date atoms are now blanked explicitly; embedded-runtime MP4 regression passes.
- Distribution contains one file: `dist\Evanesco.exe`.
- Visible `Evanesco` window launched. Automated screenshot verification blocked by Windows capture error `SetIsBorderRequired failed: No such interface supported (0x80004002)`.
- GitHub upload plan: public repo named `Evanesco`, low-maintenance, issues/support best-effort, release asset is the standalone `dist\Evanesco.exe`.
- Upload blocker found: GitHub CLI `gh` is not installed and no `GITHUB_TOKEN`/`GH_TOKEN` is available in this environment.
- GitHub-ready files added: `README.md`, `LICENSE`, `THIRD_PARTY_NOTICES.md`, `SUPPORT.md`, `SECURITY.md`, `RELEASE_NOTES.md`, `.gitignore`.
- Fresh verification after packaging: build/tests passed; `dist\Evanesco.exe` SHA-256 `C48FEE8C717B496EAF0116A42C41EC894ECE509A85E45F262A41E7B65248857C`.
