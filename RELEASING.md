# Releasing

The Mac and Windows versions are released separately. The steps for Windows are
[at the end](#windows).

Release from a Mac with Xcode, a Developer ID Application certificate, and
Apple notarization access. Keep all certificates and credentials on that Mac.

## Keychain setup

Store notarization credentials once, using an App Store Connect API key. In
[App Store Connect](https://appstoreconnect.apple.com/access/integrations/api),
create a team key with Developer access, download the `.p8` file (it can be
downloaded only once), and note the Key ID and Issuer ID shown on that page.

```bash
mkdir -p ~/.appstoreconnect
mv ~/Downloads/AuthKey_KEYID.p8 ~/.appstoreconnect/
xcrun notarytool store-credentials Liddddd-notary \
  --key ~/.appstoreconnect/AuthKey_KEYID.p8 \
  --key-id KEYID \
  --issuer ISSUER_ID
```

Keep the key file out of the repository.

## 1. Update the version

Before releasing, update `CFBundleShortVersionString` and `CFBundleVersion` in
`Resources/Info.plist`. Update `LidddddConstants.helperVersion` when the helper
changes. Add a section headed `## <version>` at the top of the release entries in
`CHANGELOG.md`. Its body becomes the GitHub release notes.

## 2. Merge to main and push

Merge the release changes into `main` and push to `origin`. Continue from a
clean checkout of `main` at the pushed commit.

## 3. Build and notarize

```bash
CODESIGN_IDENTITY="Developer ID Application: Your Name (TEAMID)" \
  NOTARY_PROFILE="Liddddd-notary" \
  scripts/notarize-release.sh
```

The command signs and notarizes the app and the DMG, then writes
`build/Liddddd.dmg` and `build/Liddddd.dmg.sha256`.

## 4. Verify

```bash
(
  cd build
  shasum -a 256 -c "Liddddd.dmg.sha256"
  hdiutil verify "Liddddd.dmg"
  xcrun stapler validate "Liddddd.dmg"
  spctl --assess --type open --context context:primary-signature \
    --verbose=2 "Liddddd.dmg"
)
```

## 5. Test before publishing

- Download the DMG in a browser on a different Mac (or a clean macOS VM) so it is quarantined, then open it.
- Run `syspolicy_check distribution` on the app inside the mounted DMG.
- Drag Liddddd to Applications, open it, and approve the background item in System Settings.
- Start a session, close the lid for a few minutes, and confirm the Mac stayed awake.
- Stop manually and confirm `pmset -g | grep SleepDisabled` shows 0.
- Let a 15-minute session expire and confirm it stops by itself.
- Restart the Mac during a session and confirm sleep is back to normal afterwards.
- Turn the background item off in System Settings during a session and confirm sleep is back to normal.
- Choose More → Remove Helper, confirm the helper is gone, then move the app to the Trash.

## 6. Publish

With the GitHub CLI installed and authenticated, preview the notes and command:

```bash
scripts/publish-release.sh --dry-run
```

Create the draft:

```bash
scripts/publish-release.sh
```

Review the notes and both assets at the printed draft URL, then press **Publish**
on GitHub. Publishing creates the version tag. The README download button points
at `releases/latest/download/Liddddd.dmg`, so keep the asset name `Liddddd.dmg`
for every release.

## Windows

GitHub Actions builds the Windows installer. It is not signed.

1. Set the new `Version` in `windows/Directory.Build.props`. Change the version
   in the Windows download links in `README.md` and `windows/README.md` to
   match. They point at `releases/download/windows-vX.Y.Z/Liddddd-Setup.exe`
   and work once the release is published.
2. Add a section headed `## <version>` at the top of the release entries in
   `windows/CHANGELOG.md`. Its body becomes the GitHub release notes.
3. Merge into `main`, then tag that commit and push the tag:

   ```bash
   git tag windows-vX.Y.Z
   git push origin windows-vX.Y.Z
   ```

4. The **Windows release** workflow checks that the tag matches the version, runs
   the tests, and creates a draft pre-release with `Liddddd-Setup.exe`.
5. Download the installer from the draft and test it on a laptop: start a
   session, close the lid for a few minutes on battery, and confirm the PC stayed
   awake. Stop it and confirm that the lid and sleep settings are back. Then
   uninstall it.
6. Press **Publish** on GitHub, and keep **Set as a pre-release** selected.

Always publish Windows versions as pre-releases. The Mac download button in the
README uses `releases/latest/download/Liddddd.dmg`. GitHub's "latest" skips
pre-releases, but a normal Windows release would become "latest" and break that
link. Before the first normal Windows release, change the button to a link that
does not depend on "latest".
