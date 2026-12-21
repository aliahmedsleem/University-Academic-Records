# UARMS restricted Linux pilot (Ubuntu 24.04 x86_64)

This is a private-network pilot, not authorization for official records or an unrestricted Internet release. The application binds only to 127.0.0.1:7243. Nginx terminates TLS on its existing 443 listener and restricts API access to the intended LAN. ASP.NET Core trusts a single loopback proxy. Public HTTP serves certificate challenges only. The separate service uses the unprivileged `uarms` account, durable SQLite at `/var/lib/uarms/uarms.db`, and restricted data-protection keys at `/var/lib/uarms/keys`. Keys are protected by Unix file permissions; no independent key encryption at rest is configured. Keep data and keys in encrypted backups, never commit them. Windows clients use `https://uarms.urrisetech.com`. No framework/SDK needed on x64 server beyond the OS native libraries (Ubuntu 24.04).

## Initial installation
Download the released Linux archive and SHA256 file, compare checksums before extracting. The archive includes `app/` and service/config files. Run `sudo bash install-pilot.sh` from the extracted directory; first-install only and aborts on an existing path or occupied 7243. This does not expose Nginx or start the server. Run `sudo /opt/uarms/bootstrap-admin.sh` interactively (choose your own password, do not share it), then `sudo systemctl enable --now uarms.service`. Verify locally:
```bash
sudo systemctl status uarms.service --no-pager
curl -sS -o /dev/null -w '%{http_code}\n' http://127.0.0.1:7243/api/health
# Expected 400: direct cleartext is not accepted.
curl -fsS -H 'Host: uarms.urrisetech.com' -H 'X-Forwarded-Proto: https' -H 'X-Forwarded-For: 127.0.0.1' http://127.0.0.1:7243/api/health
sudo ss -ltnp 'sport = :7243'
```
The local header probe is only for the authorized administrator on loopback; never forward the backend port to remote networks.

## Nginx and DNS
Create DNS A uarms.urrisetech.com -> 104.153.151.3 (DNS-only; do not use a CDN proxy). Verify this is the server's intended inbound route and no conflicting vhost or real-IP rewrites exist. Do not modify other domains or firewall rules. Create the ACME webroot, install `nginx-acme.conf` as a new site and test Nginx before reload. Use Certbot webroot to request the dedicated certificate. Install `nginx-https-lan.conf` only after the certificate exists. It restricts API access to 192.168.100.0/24 and loopback; verify the observed client source IP is preserved and check from outside LAN that access is denied. If upstream NAT rewrites external source addresses to an allowed LAN address, stop exposure until the network ACL is fixed. If needed, replace the subnet with exact approved workstation IPs. The university router can provide split DNS to resolve uarms.urrisetech.com to 192.168.100.10 for LAN workstations; a local hosts entry is a temporary test alternative. Use the DNS hostname, not the naked IP, so the certificate name validates.

Existing Windows installation files remain the same version/API; a Linux server is supplied separately. The database, data-protection keys and backup files are excluded from the release. Before updates, take a consistent stopped-service backup and verify restoration. Do not copy an active SQLite database or reuse the Windows development database until it is backed up and migrated deliberately. No public API access or actual official university data is approved by this milestone.
