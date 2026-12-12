#!/bin/zsh

set -euo pipefail

SCRIPT_DIRECTORY=${0:A:h}
PROJECT_DIRECTORY=${SCRIPT_DIRECTORY:h}
NOTARY_PROFILE=${NOTARY_PROFILE:-Liddddd-notary}

cd "${PROJECT_DIRECTORY}"
"${SCRIPT_DIRECTORY}/build-release.sh"

APP_BUNDLE="${PROJECT_DIRECTORY}/build/Liddddd.app"
VERSION=$(/usr/libexec/PlistBuddy \
    -c "Print :CFBundleShortVersionString" \
    "${APP_BUNDLE}/Contents/Info.plist")
NOTARIZATION_ARCHIVE="${PROJECT_DIRECTORY}/build/Liddddd-${VERSION}-notarization.zip"
DMG="${PROJECT_DIRECTORY}/build/Liddddd.dmg"
CHECKSUM="${DMG}.sha256"

submit_for_notarization() {
    local result submission_status submission_id
    local submit_exit=0
    result=$(xcrun notarytool submit "$1" --keychain-profile "${NOTARY_PROFILE}" \
        --wait --output-format json) || submit_exit=$?
    submission_status=$(plutil -extract status raw -o - - <<< "$result") || submission_status=""
    submission_id=$(plutil -extract id raw -o - - <<< "$result") || submission_id=""
    if [[ "$submission_status" != "Accepted" || "$submit_exit" != 0 ]]; then
        print -ru2 -- "Notarization failed for $1: ${result:-no submission result}"
        if [[ -n "$submission_id" ]]; then
            xcrun notarytool log "$submission_id" --keychain-profile "${NOTARY_PROFILE}" >&2 || true
        fi
        return 1
    fi
}

submit_for_notarization "${NOTARIZATION_ARCHIVE}"
xcrun stapler staple "${APP_BUNDLE}"
xcrun stapler validate "${APP_BUNDLE}"
rm "${NOTARIZATION_ARCHIVE}"

"${SCRIPT_DIRECTORY}/create-dmg.sh" "${APP_BUNDLE}" "${DMG}"
codesign --force --sign "$CODESIGN_IDENTITY" --timestamp --identifier dev.jaewonlee.liddddd.dmg "$DMG"
codesign --verify --verbose=2 "$DMG"
submit_for_notarization "${DMG}"
xcrun stapler staple "${DMG}"
xcrun stapler validate "${DMG}"

codesign --verify --deep --strict --verbose=2 "${APP_BUNDLE}"
spctl --assess --type execute --verbose=2 "${APP_BUNDLE}"
spctl --assess \
    --type open \
    --context context:primary-signature \
    --verbose=2 \
    "${DMG}"
(
    cd "${DMG:h}"
    /usr/bin/shasum -a 256 "${DMG:t}" > "${CHECKSUM:t}"
)

echo "Built, notarized, and stapled ${DMG}"
echo "Built ${CHECKSUM}"
