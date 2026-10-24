#!/bin/zsh
set -e
cd "${0:A:h:h}"
exec python3 scripts/phone-preview.py stop
