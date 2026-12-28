#!/bin/sh
# Rechecks the frozen parity records (doc/parity) and the tools that wrote them.
# Run it by hand after changing one of those tools. It is not a release check: the records
# describe the port as accepted in December 2026, so a later change to the game or its text
# can make a check fail. See "Frozen records" in doc/parity/README.md before updating one.
set -u
cd "$(dirname "$0")/.."
failed=
check() {
  echo "== $*"
  "$@" || failed="$failed
  $*"
}
for tool in review-stations review-city review-economy review-workflows workflow-fixtures \
  reconcile-localization reconcile-p9-delivery \
  review-legacy-reader review-legacy-writer review-legacy-profiles review-legacy-history \
  export-legacy-fixtures \
  relief-fixtures coast-fixtures water-fixtures forest-fixtures
do
  check python3 "scripts/$tool.py" --check
done
check python3 -m unittest discover -s scripts/tests/parity
if [ -n "$failed" ]; then
  echo "Failed:$failed" >&2
  exit 1
fi
echo "All parity records match."
