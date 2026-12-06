#!/usr/bin/env bash
# Removes ContactHawk Server. Your data in /var/lib/contacthawk-server is kept unless you add --delete-data.
#   sudo contacthawk-server-uninstall  (or sudo ./uninstall.sh from the download)
#   sudo ./uninstall.sh                 remove the server, keep the data
#   sudo ./uninstall.sh --delete-data   remove the server and every account and synced record on it
set -euo pipefail
if [ "$(id -u)" -ne 0 ]; then echo "Run this with sudo: sudo ./uninstall.sh"; exit 1; fi
purge=false
[ "${1:-}" = "--delete-data" ] && purge=true
systemctl disable --now contacthawk-server 2>/dev/null || true
rm -f /etc/systemd/system/contacthawk-server.service
systemctl daemon-reload
rm -rf /opt/contacthawk-server
rm -f /usr/local/sbin/contacthawk-server-uninstall
if $purge; then
  rm -rf /var/lib/contacthawk-server
  userdel contacthawk 2>/dev/null || true
  echo "ContactHawk Server and its data were removed."
else
  echo "ContactHawk Server removed. Data kept in /var/lib/contacthawk-server (run with --delete-data to remove it too)."
fi
