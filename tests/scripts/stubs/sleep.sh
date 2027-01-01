#!/bin/bash
. "$STUB_STATE/record.sh"

if [ -e "$STUB_STATE/during-sleep" ]; then
    . "$STUB_STATE/during-sleep"
fi
