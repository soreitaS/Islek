#!/bin/zsh
set -e
cd "${0:A:h:h}"
python3 scripts/dev-db.py run-api
