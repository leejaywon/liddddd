#!/bin/zsh

set -euo pipefail

SCRIPT_DIRECTORY=${0:A:h}
PROJECT_DIRECTORY=${SCRIPT_DIRECTORY:h}
cd "${PROJECT_DIRECTORY}"

fail() {
    print -ru2 -- "$1"
    exit 1
}

DRY_RUN=false
case "$#:${1:-}" in
    0:) ;;
    1:--dry-run) DRY_RUN=true ;;
    *) fail "Usage: scripts/publish-release.sh [--dry-run]" ;;
esac

command -v gh >/dev/null || fail "Install the GitHub CLI (gh) before releasing."
gh auth status >/dev/null 2>&1 || fail "Authenticate the GitHub CLI with gh auth login."
TREE_STATUS=$(git status --porcelain --untracked-files=all) || fail "Could not check the working tree."
[[ -z "${TREE_STATUS}" ]] || fail "The git working tree must be clean."
[[ "$(git branch --show-current)" == main ]] || fail "Run this script from the main branch."
git fetch origin main || fail "Could not fetch main from origin."
HEAD_SHA=$(git rev-parse HEAD)
REMOTE_SHA=$(git rev-parse FETCH_HEAD)
[[ "${HEAD_SHA}" == "${REMOTE_SHA}" ]] || fail "HEAD must match main on origin."

read_version() {
    /usr/libexec/PlistBuddy -c 'Print :CFBundleShortVersionString' "$1"
}

VERSION=$(read_version build/Liddddd.app/Contents/Info.plist) || fail "Could not read the built app version."
[[ -n "${VERSION}" ]] || fail "The built app version is empty."
SOURCE_VERSION=$(read_version Resources/Info.plist) || fail "Could not read the source app version."
[[ "${VERSION}" == "${SOURCE_VERSION}" ]] || fail "The built app version must match Resources/Info.plist."
TAG="v${VERSION}"

DMG=build/Liddddd.dmg
CHECKSUM="${DMG}.sha256"
[[ -f "${DMG}" && -f "${CHECKSUM}" ]] || fail "Expected build/Liddddd.dmg and build/Liddddd.dmg.sha256."
DIGEST=$(awk 'NR == 1 && NF == 2 && $2 == "Liddddd.dmg" && length($1) == 64 && $1 !~ /[^0-9a-fA-F]/ { digest = $1 }
    END { if (NR != 1 || digest == "") exit 1; print digest }' "${CHECKSUM}") || fail "Expected a single SHA-256 checksum for Liddddd.dmg."
(cd build && shasum -a 256 -c Liddddd.dmg.sha256) || fail "The Liddddd.dmg checksum did not verify."
xcrun stapler validate "${DMG}" || fail "The DMG stapler validation failed."
spctl --assess --type open --context context:primary-signature "${DMG}" || fail "Gatekeeper did not accept the DMG."

if RELEASE_RESULT=$(gh release view "${TAG}" 2>&1); then
    fail "Release ${TAG} already exists."
elif [[ "${RELEASE_RESULT}" != "release not found" ]]; then
    fail "Could not check GitHub for release ${TAG}: ${RELEASE_RESULT}"
fi
REMOTE_TAG=$(git ls-remote --tags origin "refs/tags/${TAG}") || fail "Could not check tags on origin."
[[ -z "${REMOTE_TAG}" ]] || fail "Tag ${TAG} already exists on origin."

NOTES=$(mktemp "${TMPDIR:-/tmp}/liddddd-notes.XXXXXX")
trap 'rm -f "${NOTES}"' EXIT
awk -v heading="## ${VERSION}" '
    /^## / {
        if (found) exit
        found = ($0 == heading)
        next
    }
    found && /^[[:space:]]*$/ { if (started) blank++; next }
    found {
        while (blank > 0) { print ""; blank-- }
        print
        started = 1
    }
    END { if (!found || !started) exit 1 }
' CHANGELOG.md > "${NOTES}" || fail "Expected a nonempty ## ${VERSION} section in CHANGELOG.md."

cat >> "${NOTES}" <<'INSTALL'

### Install
Download `Liddddd.dmg`, open it, and drag Liddddd to Applications. Open Liddddd and allow its background item in System Settings → General → Login Items & Extensions.

Requires a MacBook with Apple silicon and macOS 15 or later.

### Checksum
INSTALL
printf 'SHA-256: `%s`\n' "${DIGEST}" >> "${NOTES}"

COMMAND=(gh release create "${TAG}" --draft --target "${HEAD_SHA}" --title "Liddddd ${VERSION}"
    --notes-file "${NOTES}" "${DMG}" "${CHECKSUM}")
if [[ "${DRY_RUN}" == true ]]; then
    cat "${NOTES}"
    printf '\n'
    print -r -- "${(q)COMMAND[@]}"
else
    "${COMMAND[@]}"
    echo "Review the draft at the URL above and press Publish on GitHub to create the tag."
fi
