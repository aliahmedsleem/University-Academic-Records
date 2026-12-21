#!/usr/bin/env bash
set -euo pipefail
APP=$(realpath "$1")
WORK=$(mktemp -d)
PID=''
NGINX_PID=''
cleanup(){
  if [[ -n "$NGINX_PID" ]]; then kill "$NGINX_PID" 2>/dev/null || true; fi
  if [[ -n "$PID" ]]; then kill "$PID" 2>/dev/null || true; fi
  rm -rf -- "$WORK"
}
trap cleanup EXIT
mkdir -m 700 "$WORK/keys"
export ASPNETCORE_ENVIRONMENT=Pilot DOTNET_ENVIRONMENT=Pilot
export Database__Provider=Sqlite ConnectionStrings__Uarms="Data Source=$WORK/db.sqlite"
export AllowedHosts=localhost Pilot__Port=17243 Pilot__KeysDirectory="$WORK/keys"
(cd "$APP" && exec ./UARMS.Server) >"$WORK/app.log" 2>&1 &
PID=$!
for i in {1..30}; do
  if ! kill -0 "$PID" 2>/dev/null; then cat "$WORK/app.log"; exit 1; fi
  if [[ $(curl -s -o /dev/null -w '%{http_code}' http://127.0.0.1:17243/api/health || true) == 400 ]]; then break; fi
  sleep 1
done
[[ $(curl -s -o /dev/null -w '%{http_code}' http://127.0.0.1:17243/api/health) == 400 ]]
ss -H -ltn 'sport = :17243' | grep -F '127.0.0.1:17243'
! ss -H -ltn 'sport = :17243' | grep -E '0\.0\.0\.0:17243|\*:17243|\[::\]:17243'
openssl req -x509 -nodes -newkey rsa:2048 -days 1 -subj '/CN=localhost' -addext 'subjectAltName=DNS:localhost' -keyout "$WORK/key.pem" -out "$WORK/cert.pem" >/dev/null 2>&1
mkdir -p "$WORK"/{body,proxy,fastcgi,uwsgi,scgi}
cat >"$WORK/nginx.conf" <<EOF
worker_processes 1;
pid $WORK/nginx.pid;
error_log $WORK/nginx-error.log;
events { worker_connections 128; }
http {
  access_log off;
  client_body_temp_path $WORK/body;
  proxy_temp_path $WORK/proxy;
  fastcgi_temp_path $WORK/fastcgi;
  uwsgi_temp_path $WORK/uwsgi;
  scgi_temp_path $WORK/scgi;
  server {
    listen 127.0.0.1:18443 ssl;
    server_name localhost;
    ssl_certificate $WORK/cert.pem;
    ssl_certificate_key $WORK/key.pem;
    location / {
      allow 127.0.0.1;
      deny all;
      proxy_pass http://127.0.0.1:17243;
      proxy_set_header Host localhost;
      proxy_set_header X-Forwarded-For \$remote_addr;
      proxy_set_header X-Forwarded-Proto \$scheme;
    }
  }
}
EOF
nginx -e "$WORK/nginx-error.log" -p "$WORK/" -c "$WORK/nginx.conf" -g 'daemon off;' >"$WORK/proxy.log" 2>&1 &
NGINX_PID=$!
sleep 2
curl --fail --silent --show-error --cacert "$WORK/cert.pem" --resolve localhost:18443:127.0.0.1 -H 'X-Forwarded-Proto: http' https://localhost:18443/api/health | grep -F '"status":"ok"'
[[ $(curl -s --cacert "$WORK/cert.pem" --resolve localhost:18443:127.0.0.1 -o /dev/null -w '%{http_code}' https://localhost:18443/api/auth/me) == 401 ]]
echo 'Linux self-contained process, loopback plaintext rejection, HTTPS Nginx proxy and authentication boundary passed.'
