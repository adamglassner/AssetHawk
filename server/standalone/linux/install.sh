#!/usr/bin/env bash
# Installs AssetHawk Server as a systemd service:  sudo ./install.sh
# Program: /opt/assethawk-server   Data: /var/lib/assethawk-server   Port: 8594
set -euo pipefail
if [ "$(id -u)" -ne 0 ]; then echo "Run this with sudo: sudo ./install.sh"; exit 1; fi
here="$(cd "$(dirname "$0")" && pwd)"

id assethawk >/dev/null 2>&1 || useradd --system --home /var/lib/assethawk-server --shell /usr/sbin/nologin assethawk
mkdir -p /opt/assethawk-server /var/lib/assethawk-server
systemctl stop assethawk-server 2>/dev/null || true
cp -r "$here/AssetHawkServer" "$here/wwwroot" /opt/assethawk-server/
[ -f /opt/assethawk-server/appsettings.json ] || cp "$here/appsettings.json" /opt/assethawk-server/
chmod +x /opt/assethawk-server/AssetHawkServer
chown -R assethawk:assethawk /var/lib/assethawk-server
cp "$here/assethawk-server.service" /etc/systemd/system/
install -m 755 "$here/uninstall.sh" /usr/local/sbin/assethawk-server-uninstall
systemctl daemon-reload
systemctl enable --now assethawk-server

ip=$(hostname -I 2>/dev/null | awk '{print $1}')
echo
echo "AssetHawk Server is running."
echo "  Web panel:  http://${ip:-localhost}:8594"
echo "  Status:     systemctl status assethawk-server"
echo "  Logs:       journalctl -u assethawk-server -f"
echo "  Uninstall:  sudo assethawk-server-uninstall   (add --delete-data to remove the data too)"
echo "If a firewall is on, allow port 8594 (for example: sudo ufw allow 8594/tcp)."
