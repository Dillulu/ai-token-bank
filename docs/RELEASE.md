# Preparing a release

Run `.\Package.ps1` in a reviewed source tree. It builds locally, runs offline checks and writes three ZIPs and SHA256SUMS.txt under artifacts. It does not create a repository, upload files or contact a release service. Existing production data is outside the build.

| File | Intended contents |
| --- | --- |
| AI-Token-Bank-source.zip | Reviewed source, build and packaging scripts, test sources, README, privacy and QA notes |
| AI-Token-Bank-QA.zip | Demo.exe, QA instructions, privacy notes and MIT license |
| AI-Token-Bank-Windows-x64.zip | TokenBank.exe, ProviderSync.exe, Providers.txt, README.md, privacy notes, linked documentation and MIT license |

The source ZIP includes the demo gallery. Each PNG must match its reviewed hash in `Package.ps1`. The portable ZIP uses `docs/PORTABLE.md` as its README. The portable and QA archives are separate binary artifacts. The source list in Package.ps1 and .gitignore are deliberately narrow. Review and update both when adding files. Avoid force-adding ignored files. Do not use a recursive ZIP of the workspace or the live application directory.

## Before publishing

1. Review all files and differences. Check for personal paths, credentials, real usage, screenshots, logs, licenses and attribution. Review Git history separately if a repository already exists.
2. Review distribution rights and credits. All three archives include the project's MIT LICENSE. Check that its copyright and permission notices remain intact.
3. Run the QA matrix in an extracted copy and test on another clean Windows user profile. Check that the demo runs with no provider installation. Record limitations and version support.
4. Rebuild from reviewed source, compare archive entries, and verify SHA-256 checksums. Framework compiler builds can differ in metadata. Hashes apply to a specific build.
5. Decide whether to sign the binaries. Do not put signing material in the workspace. Publish only after the maintainer approves the release.

## Windows workflow

Pushes to main and pull requests run offline tests, demo renders and packaging on a hosted Windows runner. A version tag runs the tests and builds a portable ZIP with its own SHA-256 manifest. The workflow requests a GitHub build attestation for that ZIP. This records build provenance separately from Windows publisher signing.

Check the workflow result and review the files in the windows-beta artifact before publishing a pre-release. Upload the portable ZIP and its paired checksum together. State whether the Windows executables are signed. Download both files from the public release and check the hash again.
