#!/usr/bin/env bash
# Installs ContactHawk Server as a systemd service:  sudo ./install.sh
# Program: /opt/contacthawk-server   Data: /var/lib/contacthawk-server   Port: 8592
set -euo pipefail
if [ "$(id -u)" -ne 0 ]; then echo "Run this with sudo: sudo ./install.sh"; exit 1; fi
here="$(cd "$(dirname "$0")" && pwd)"

id contacthawk >/dev/null 2>&1 || useradd --system --home /var/lib/contacthawk-server --shell /usr/sbin/nologin contacthawk
mkdir -p /opt/contacthawk-server /var/lib/contacthawk-server
systemctl stop contacthawk-server 2>/dev/null || true
cp -r "$here/ContactHawkServer" "$here/wwwroot" /opt/contacthawk-server/
[ -f /opt/contacthawk-server/appsettings.json ] || cp "$here/appsettings.json" /opt/contacthawk-server/
chmod +x /opt/contacthawk-server/ContactHawkServer
chown -R contacthawk:contacthawk /var/lib/contacthawk-server
cp "$here/contacthawk-server.service" /etc/systemd/system/
install -m 755 "$here/uninstall.sh" /usr/local/sbin/contacthawk-server-uninstall
systemctl daemon-reload
systemctl enable --now contacthawk-server

ip=$(hostname -I 2>/dev/null | awk '{print $1}')
echo
echo "ContactHawk Server is running."
echo "  Web panel:  http://${ip:-localhost}:8592"
echo "  Status:     systemctl status contacthawk-server"
echo "  Logs:       journalctl -u contacthawk-server -f"
echo "  Uninstall:  sudo contacthawk-server-uninstall   (add --delete-data to remove the data too)"
echo "If a firewall is on, allow port 8592 (for example: sudo ufw allow 8592/tcp)."
