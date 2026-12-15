#!/usr/bin/env bash
# Removes AssetHawk Server. Your data in /var/lib/assethawk-server is kept unless you add --delete-data.
#   sudo assethawk-server-uninstall  (or sudo ./uninstall.sh from the download)
#   sudo ./uninstall.sh                 remove the server, keep the data
#   sudo ./uninstall.sh --delete-data   remove the server and every account and synced record on it
set -euo pipefail
if [ "$(id -u)" -ne 0 ]; then echo "Run this with sudo: sudo ./uninstall.sh"; exit 1; fi
purge=false
[ "${1:-}" = "--delete-data" ] && purge=true
systemctl disable --now assethawk-server 2>/dev/null || true
rm -f /etc/systemd/system/assethawk-server.service
systemctl daemon-reload
rm -rf /opt/assethawk-server
rm -f /usr/local/sbin/assethawk-server-uninstall
if $purge; then
  rm -rf /var/lib/assethawk-server
  userdel assethawk 2>/dev/null || true
  echo "AssetHawk Server and its data were removed."
else
  echo "AssetHawk Server removed. Data kept in /var/lib/assethawk-server (run with --delete-data to remove it too)."
fi
