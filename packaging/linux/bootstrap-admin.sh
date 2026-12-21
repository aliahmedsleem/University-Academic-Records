#!/usr/bin/env bash
set -euo pipefail
[[ $EUID -eq 0 ]] || { echo "Run with sudo."; exit 1; }
if systemctl is-active --quiet uarms.service; then
  echo "Stop uarms.service before first administrator initialization."; exit 1
fi
set -a
# Root-owned configuration prepared by the installer.
source /etc/uarms/uarms.env
set +a
cd /opt/uarms/current
exec runuser -u uarms -- env \
  ASPNETCORE_ENVIRONMENT="$ASPNETCORE_ENVIRONMENT" DOTNET_ENVIRONMENT="$DOTNET_ENVIRONMENT" \
  Database__Provider="$Database__Provider" ConnectionStrings__Uarms="$ConnectionStrings__Uarms" \
  AllowedHosts="$AllowedHosts" Pilot__Port="$Pilot__Port" Pilot__KeysDirectory="$Pilot__KeysDirectory" \
  /opt/uarms/current/UARMS.Server --initialize-admin
