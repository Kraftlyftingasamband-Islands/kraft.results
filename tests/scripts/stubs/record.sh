# Sourced by every stub. Writes the call on one line, also when an argument spans several.
call="$(basename "$0") $*"
printf '%s\n' "${call//$'\n'/ }" >> "$STUB_STATE/calls"
