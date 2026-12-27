#!/bin/sh
# Xcode Cloud runs this after cloning. It does there what the "Write secrets" and typed-version parts of
# .github/workflows/ios-testflight.yml do on GitHub. Xcode Cloud takes no inputs per build, so the version
# travels in the tag that started it: Kraken pushes xcc-ios/<version>/<request id>.
set -eu

cd "$(dirname "$0")/.." # ios/DotWatcher

# LINZ_API_KEY is a secret environment variable on the Xcode Cloud workflow.
if [ -z "${LINZ_API_KEY:-}" ]; then echo "warning: LINZ_API_KEY is not set; the map will be blank in this build"; fi
printf 'LINZ_API_KEY = %s\n' "${LINZ_API_KEY:-}" > Config/Secrets.xcconfig

# A build started any other way (by hand in Xcode or App Store Connect) keeps the project's version.
case "${CI_TAG:-}" in
  xcc-ios/*)
    version=${CI_TAG#xcc-ios/}
    version=${version%%/*}
    if ! printf '%s' "$version" | grep -Eq '^[0-9]+\.[0-9]+\.[0-9]+$'; then
      echo "error: tag $CI_TAG has no X.Y.Z version"
      exit 1
    fi
    # For this build only: the clone is thrown away, nothing is committed. The project's own setting
    # beats an xcconfig, so it's the project file that changes.
    sed -i '' -E "s/MARKETING_VERSION = [0-9.]+;/MARKETING_VERSION = $version;/g" DotWatcher.xcodeproj/project.pbxproj
    echo "Version $version for this build."
    ;;
  *) echo "No xcc-ios tag: using the project's version." ;;
esac
