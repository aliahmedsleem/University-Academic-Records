#!/usr/bin/env bash
set -euo pipefail
[[ $EUID -eq 0 ]] || { echo "Run with sudo."; exit 1; }
[[ $(uname -m) == x86_64 ]] || { echo "This package requires x86_64."; exit 1; }
[[ -d /run/systemd/system ]] || { echo "systemd is required."; exit 1; }
HERE=$(cd -- "$(dirname -- "${BASH_SOURCE[0]}")" && pwd)
for file in UARMS.Server libcoreclr.so; do
  [[ -f "$HERE/app/$file" ]] || { echo "Incomplete package: $file"; exit 1; }
done
# Fresh install only; never replace a service or overwrite a database.
for p in /opt/uarms /var/lib/uarms /etc/uarms /etc/systemd/system/uarms.service; do
  [[ ! -e "$p" && ! -L "$p" ]] || { echo "Existing path: $p. Stop; do not overwrite."; exit 1; }
done
if getent passwd uarms >/dev/null || getent group uarms >/dev/null; then
  echo "Existing uarms user/group. Review before installation."; exit 1
fi
if ss -H -ltn 'sport = :7243' | grep -q .; then
  echo "Port 7243 is occupied. Stop."; exit 1
fi
useradd --system --user-group --home-dir /var/lib/uarms --shell /usr/sbin/nologin uarms
install -d -m 0755 /opt/uarms/releases/0.3.0-linux-pilot.1
cp -a "$HERE/app/." /opt/uarms/releases/0.3.0-linux-pilot.1/
chown -R root:root /opt/uarms/releases
chmod -R go-w /opt/uarms/releases
chmod 0755 /opt/uarms/releases/0.3.0-linux-pilot.1/UARMS.Server
ln -s /opt/uarms/releases/0.3.0-linux-pilot.1 /opt/uarms/current
install -d -m 0700 -o uarms -g uarms /var/lib/uarms /var/lib/uarms/keys
install -d -m 0700 /etc/uarms
install -m 0600 "$HERE/uarms.env" /etc/uarms/uarms.env
install -m 0700 "$HERE/bootstrap-admin.sh" /opt/uarms/bootstrap-admin.sh
install -m 0644 "$HERE/uarms.service" /etc/systemd/system/uarms.service
systemctl daemon-reload
echo "Installed without starting or exposing the application."
echo "Next: sudo /opt/uarms/bootstrap-admin.sh (interactive), then sudo systemctl enable --now uarms.service."
