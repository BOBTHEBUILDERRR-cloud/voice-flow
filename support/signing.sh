# Used by build.sh and release.sh. Signs every build with one key that stays on this Mac, so macOS sees
# each new version as the same app and keeps its Microphone and Accessibility permissions.
# Losing the folder below means everyone has to allow Voice Flow once more, so keep a backup.
# Never put it in the repository: with it, somebody else's app could use those permissions.
signing="$HOME/Library/Application Support/Voice Flow Signing"

make_key() {
  setopt local_options err_return
  [[ -e "$signing" ]] && { echo "There's already a key in $signing"; return 1; }
  local t pass; t=$(mktemp -d); pass=$(/usr/bin/openssl rand -hex 24)
  mkdir -p "$signing"; chmod 700 "$signing"
  (umask 077; print -r -- "$pass" > "$signing/password")
  print -r -- '[req]
distinguished_name=d
x509_extensions=e
prompt=no
[d]
CN=Voice Flow
[e]
basicConstraints=critical,CA:false
keyUsage=critical,digitalSignature
extendedKeyUsage=critical,codeSigning' > "$t/c"
  /usr/bin/openssl req -x509 -newkey rsa:3072 -nodes -days 9000 -config "$t/c" -keyout "$t/k" -out "$signing/certificate.pem" 2>/dev/null
  /usr/bin/openssl pkcs12 -export -inkey "$t/k" -in "$signing/certificate.pem" -out "$t/p" -passout "pass:$pass"
  security create-keychain -p "$pass" "$signing/key.keychain-db"
  security set-keychain-settings "$signing/key.keychain-db"
  security import "$t/p" -f pkcs12 -k "$signing/key.keychain-db" -P "$pass" -T /usr/bin/codesign
  security set-key-partition-list -S apple-tool:,apple: -s -k "$pass" "$signing/key.keychain-db" >/dev/null
  rm -rf "$t"
}

# Sets "sign_with" to what codesign needs. Without the key, builds are unsigned and lose their permissions on every update.
find_key() {
  sign_with=(-)
  [[ -f "$signing/key.keychain-db" ]] || return 0
  security unlock-keychain -p "$(<"$signing/password")" "$signing/key.keychain-db"
  sign_with=("$(/usr/bin/openssl x509 -in "$signing/certificate.pem" -noout -fingerprint -sha1 | sed 's/.*=//;s/://g')" --keychain "$signing/key.keychain-db")
}
