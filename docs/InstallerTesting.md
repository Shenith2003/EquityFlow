# Windows packaging and tests

## Release build

Run the following commands in the repository root from Windows x64 with the .NET 10 SDK and RTK. The publish script installs its pinned WiX tool locally if needed. The executable and MSI use the same three-part version from `Directory.Build.props`. Keep the existing product family's UpgradeCode and component GUID when publishing an upgrade. Increase the version for a changed release.

```powershell
rtk proxy powershell -NoProfile -ExecutionPolicy Bypass -File tools/Publish.ps1
rtk proxy powershell -NoProfile -ExecutionPolicy Bypass -File tools/VerifyPackage.ps1
```

The first command publishes the standalone executable, generates notices and packages the MSI. The second uses Windows Installer administrative extraction in an isolated directory. SHA-256 checks compare the executable, third-party notices and guide with their source files. This step does not register or launch the production app. Do not distribute output from a failed build. Check the exit status and `artifacts/SHA256SUMS.txt`.

## Isolated lifecycle test

```powershell
rtk proxy powershell -NoProfile -ExecutionPolicy Bypass -File tools/TestInstallerLifecycle.ps1
```

This command performs real per-user installation, major upgrade and removal of a temporary test product. The script reads the production WiX recipe, then generates a new upgrade family, component GUID, product codes, registry key, program folder and Start menu shortcut for the test. Windows Installer opens each compiled package and verifies its identity before installation. The fixture uses a snapshot of the published executable and notices. Its synthetic guide changes between package versions 1.0.0 and 1.1.0. Both packages use the same executable. The test checks installer behavior separately from changes to application logic.

The script checks registration, shortcut target and the three installed file hashes. It creates a synthetic data marker in the fixture's own LocalAppData folder, verifies its contents after upgrade and uninstall, then removes only that marker and its empty test directory. No personal database is opened. The installed fixture executable is never launched because doing so could open the default user profile. Test UI behavior separately using `rtk proxy artifacts/win-x64/EquityFlow.exe --smoke`.

The temporary MSI files, logs and result receipt stay under `artifacts/isolated/<run-id>`. Keep these local. The log may include machine paths. If a run is interrupted, identify the exact **EquityFlow-Check-** name with that run ID before removing that test entry in Windows Installed apps. The test never targets an existing EquityFlow installation.

The isolated lifecycle test passed on the Windows 11 x64 host (build 26300). The shortcut, package registration, payload hashes, upgrade, uninstall and synthetic data checks all passed. To shorten repeated builds the test uses uncompressed cabinets. The release MSI uses medium compression and is separately checked by administrative extraction. Windows 10 remains untested on this host.

## Optional trusted signing

Publishing without signing arguments produces an unsigned build. Use a trusted Microsoft Windows SDK SignTool and a valid, explicitly approved code signing certificate with a private key in the current user's Personal store. Supply the certificate's thumbprint and the HTTPS RFC 3161 timestamp URL provided by its issuer. The script rejects self-issued certificates, unavailable keys, a missing code signing purpose and non-HTTPS timestamp destinations. It never generates a certificate, installs a trust anchor or accepts private key material in command arguments.

```powershell
rtk proxy powershell -NoProfile -ExecutionPolicy Bypass -File tools/Publish.ps1 -CertificateThumbprint $env:EQUITYFLOW_SIGNER -TimestampServer $env:EQUITYFLOW_TSA
rtk proxy powershell -NoProfile -ExecutionPolicy Bypass -File tools/VerifyPackage.ps1 -RequireSignature
```

If the SDK is outside its default Windows Kits path, pass `-SignToolPath` with the absolute path to a trusted `signtool.exe` to both scripts. SignTool uses the thumbprint only to choose the certificate. File signatures and timestamps use SHA-256. Signing contacts the chosen timestamp service. Windows verification may contact the certificate authority. The script signs and verifies the EXE first, then packages and signs the MSI. A failure stops the release instead of silently falling back to an unsigned artifact. Signing and timestamp verification with a trusted issuer require the publisher's certificate and service.
