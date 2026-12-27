# Security policy

Liddddd changes a system-wide power setting through a privileged helper, so
security reports are taken seriously.

Please report vulnerabilities privately with GitHub's **Report a
vulnerability** feature instead of opening a public issue. Include the affected
version, macOS version, reproduction steps, and expected impact when possible.

Only the latest published release is supported with security fixes.

## Windows preview

The Windows version is a preview. Only its newest release is supported with
security fixes. Report vulnerabilities the same way, with your Windows version
instead of the macOS version.

It has no privileged helper. It installs for one user and runs without
administrator rights. During a session it changes the lid close action and the
sleep timeout of the current power plan, and it restores them afterwards.
Reports about the app, its installer, or settings that are not restored are in
scope.

The installer is not signed for now, so Windows cannot confirm who published
it. Download it only from this repository's Releases page.
