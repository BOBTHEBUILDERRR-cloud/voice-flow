#!/bin/bash
# Runs all checks. The groups are independent, so they run side by side.
cd "$(dirname "$0")" || exit 1
swift build || exit 1
out=${1:-$(mktemp -d)}
mkdir -p "$out"
say -o "$out/sample.aiff" "Um, so let's meet on Thursday, no wait, Friday at three. Can you bring the the notes from last week?"
bin=.build/debug/VoiceFlow
groups=(rules update voice natural groq claude ai speech shots)
pids=()
for g in "${groups[@]}"; do
  case $g in speech) arg="$out/sample.aiff" ;; shots) arg="$out" ;; *) arg="" ;; esac
  "$bin" --check "$g" "$arg" > "$out/$g.txt" 2>&1 &
  pids+=("$!")
done
bad=0
for i in "${!groups[@]}"; do
  wait "${pids[$i]}" || { bad=1; echo "${groups[$i]} failed"; }
done
for g in "${groups[@]}"; do echo "== $g"; cat "$out/$g.txt"; done
echo "Screens and logs: $out"
exit $bad
