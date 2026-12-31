#!/bin/zsh
# Publishes a Mac version:  ./release.sh 1.2.0
# The app is built and signed here, because the signing key stays on this Mac. GitHub then tests the same
# code, checks the signature and puts the download on the Releases page.
set -e
cd "${0:A:h}"
version=$1
[[ $version == <->.<->.<-> ]] || { echo "Say which version, such as 1.2.0"; exit 1; }
[[ -z "$(git status --porcelain)" ]] || { echo "Commit your changes first"; exit 1; }
source support/signing.sh
find_key
[[ $sign_with[1] != - ]] || { echo "The signing key isn't on this Mac"; exit 1; }
VERSION=$version ./build.sh
t=$(mktemp -d)
ditto -c -k --keepParent "dist/Voice Flow.app" "$t/Voice-Flow-Mac.zip"
# A branch with only this file, replaced each time, so downloads don't pile up in the project.
file=$(git hash-object -w "$t/Voice-Flow-Mac.zip")
tree=$(printf '100644 blob %s\tVoice-Flow-Mac.zip\n' "$file" | git mktree)
commit=$(git commit-tree "$tree" -m "Voice Flow for Mac $version, from $(git rev-parse HEAD)")
git push -f origin "${commit}:refs/heads/mac-signed"
git tag "mac-v$version"
git push origin "mac-v$version"
rm -rf "$t"
