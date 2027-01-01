# Application updates

EquityFlow 1.2 and later check the [latest stable GitHub release](https://github.com/Shenith2003/EquityFlow/releases/latest) after the main window opens. This is separate from prices, Drive and the assistant. No login or portfolio details are sent to GitHub. Disable launch checks or check manually under **Settings → Application updates**. The network connection exposes the usual request metadata to GitHub. A check may fail offline or when the public API is rate limited.

1. Compare the current and proposed versions. Dismiss to continue working. A commit to main by itself never triggers installation.
2. If you confirm, the app downloads one MSI from the fixed project. It checks the GitHub release asset size, SHA-256 digest, MSI product family, manufacturer and exact version. A changed file, failed verification or missing digest stops installation. GitHub repository control remains a trust dependency. The current build has no Authenticode publisher signature.
3. In Local mode, the app makes an encrypted, validated recovery copy next to the database with a `.before-update-` suffix. Keep the associated Windows profile and database key. A portable password-protected backup is recommended before changing machines. In Drive mode the app requires a fresh comparison with the last encrypted revision. Pending edits block updates.
4. An installed copy starts a verified helper, shuts down, runs the MSI in the registered per-user directory and reopens the program on success. A standalone EXE starts the interactive installer and keeps the old standalone file. If Windows requests a restart, complete it and launch from Start. Do not switch Windows accounts mid-upgrade.
5. After updating, check About and the selected account. If necessary follow the [recovery procedure](Storage.md). The application installer owns neither your local book nor your cloud versions.

## Publishing a compatible release

Increase the three-part version in `Directory.Build.props`, build, run tests, publish and verify the Windows installer. Keep the same upgrade code and Windows x64 architecture. After release authorization publish a stable tag such as `v1.2.0` with the exact asset name `EquityFlow-Setup-x64.msi` and `SHA256SUMS.txt`. Check GitHub's recorded asset digest against the local installer. Do not include any OAuth downloads, databases, local test output or financial information. Release assets stay separate from Git history.
