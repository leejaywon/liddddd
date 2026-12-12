# Releasing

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
