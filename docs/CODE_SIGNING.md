# Code signing

Releases are signed with Azure Artifact Signing (Trusted Signing), the same setup as the owner's other apps.

| Setting | Value |
| --- | --- |
| Endpoint | `https://eus.codesigning.azure.net` |
| Signing account | `networktoolkit-signing` |
| Certificate profile | `jpaull-codesign` |
| Sign tool | `sign` 0.9.1-beta.25278.1 (dotnet global tool) |

## How it is wired
- GitHub environment `release` holds the secrets `AZURE_CLIENT_ID`, `AZURE_TENANT_ID` and `AZURE_SUBSCRIPTION_ID`.
- The Entra app registration **github-codesign** has a federated credential for `repo:TechSavage1989/NoCap:environment:release`, so `azure/login@v2` signs in with OIDC and no stored password.
- `.github/workflows/release.yml` signs `NoCap.exe`, builds the installer around the signed exe, signs `NoCap-Setup.exe`, checks both with `Get-AuthenticodeSignature` (anything but `Valid` stops the run), writes `SHA256SUMS` and publishes.

## Publishing
Bump `<Version>` in `src/NoCap/NoCap.csproj`, merge, then run **Actions → Release → Run workflow** with that version (or push tag `v<version>`). Optional release notes go in `docs/releases/v<version>.md`; otherwise GitHub generates them.

## What the app checks before installing an update
SHA-256 against `SHA256SUMS` (and GitHub's asset digest when present), a valid Windows PE image, product name and version for the portable exe, a trusted Authenticode signature, and the same signer (CN and O) as the running copy.
