#!/bin/sh
set -eu

if [ "${STOCKPILOT_INITIALIZE_DATABASE:-}" = yes ]; then
    dotnet StockPilot.Api.dll migrate
    dotnet StockPilot.Api.dll create-admin
fi

unset Bootstrap__Login Bootstrap__Password STOCKPILOT_INITIALIZE_DATABASE
exec dotnet StockPilot.Api.dll --urls "http://0.0.0.0:${PORT:-8080}"
