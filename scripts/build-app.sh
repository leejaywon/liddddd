#!/bin/zsh

set -euo pipefail

SCRIPT_DIRECTORY=${0:A:h}
PROJECT_DIRECTORY=${SCRIPT_DIRECTORY:h}
OUTPUT_DIRECTORY="${PROJECT_DIRECTORY}/build"
APP_BUNDLE="${OUTPUT_DIRECTORY}/Liddddd.app"
CONTENTS_DIRECTORY="${APP_BUNDLE}/Contents"
SIGNING_IDENTITY=${CODESIGN_IDENTITY:--}
SIGNING_ARGUMENTS=(--force --sign "${SIGNING_IDENTITY}")
if [[ "${SIGNING_IDENTITY}" != "-" ]]; then
    SIGNING_ARGUMENTS+=(--options runtime --timestamp)
fi

cd "${PROJECT_DIRECTORY}"
swift build -c release
BIN_DIRECTORY=$(swift build -c release --show-bin-path)

rm -rf "${APP_BUNDLE}"
mkdir -p "${CONTENTS_DIRECTORY}/MacOS"
mkdir -p "${CONTENTS_DIRECTORY}/Library/LaunchDaemons"
mkdir -p "${CONTENTS_DIRECTORY}/Library/LaunchServices"
mkdir -p "${CONTENTS_DIRECTORY}/Resources"

cp Resources/Info.plist "${CONTENTS_DIRECTORY}/Info.plist"
cp Resources/Liddddd.icns "${CONTENTS_DIRECTORY}/Resources/Liddddd.icns"
cp Resources/dev.jaewonlee.liddddd.helper.plist \
    "${CONTENTS_DIRECTORY}/Library/LaunchDaemons/dev.jaewonlee.liddddd.helper.plist"
cp "${BIN_DIRECTORY}/LidddddApp" "${CONTENTS_DIRECTORY}/MacOS/Liddddd"
cp "${BIN_DIRECTORY}/LidddddHelper" \
    "${CONTENTS_DIRECTORY}/Library/LaunchServices/LidddddHelper"

xcrun strip -x \
    "${CONTENTS_DIRECTORY}/MacOS/Liddddd" \
    "${CONTENTS_DIRECTORY}/Library/LaunchServices/LidddddHelper"

codesign "${SIGNING_ARGUMENTS[@]}" \
    --identifier dev.jaewonlee.liddddd.helper \
    "${CONTENTS_DIRECTORY}/Library/LaunchServices/LidddddHelper"
codesign "${SIGNING_ARGUMENTS[@]}" \
    --identifier dev.jaewonlee.liddddd \
    "${APP_BUNDLE}"

codesign --verify --deep --strict --verbose=2 "${APP_BUNDLE}"
echo "Built ${APP_BUNDLE}"
