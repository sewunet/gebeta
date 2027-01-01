#!/usr/bin/env bash
# The SACCO and MFI demo: one Gebeta serving two institutions, each with its own databases and Keycloak realm (docs/institutions.md,
# docs/demo-data.md). Development only. Needs the compose services postgres, rabbitmq and keycloak running, deploy/.env filled in,
# the .NET SDK, Node and python3.
#
#   deploy/institutions-demo.sh setup   databases, demo data, realms "sacco" and "mfi" with a user each, a RabbitMQ virtual host (safe to repeat)
#   deploy/institutions-demo.sh api     the API for both institutions on :5091 (keep it running: it delivers the payroll and asset postings)
#   deploy/institutions-demo.sh web     the web app on :5174, then open http://localhost:5174/?institution=sacco or ?institution=mfi
#
# Sign in as sacco.admin (realm sacco) or mfi.admin (realm mfi) with GEBETA_DEV_PASSWORD from deploy/.env.
set -euo pipefail

here="$(cd "$(dirname "$0")" && pwd)"
root="$(dirname "$here")"
env_file="$here/.env"
[ -f "$env_file" ] || { echo "deploy/.env is missing: copy deploy/.env.example and fill it in." >&2; exit 2; }

# Values are read, never sourced: a password may hold any character.
setting() { grep -E "^$1=" "$env_file" | head -1 | cut -d= -f2- || true; }
PG_USER="$(setting POSTGRES_USER)"; PG_USER="${PG_USER:-gebeta}"
PG_PASSWORD="$(setting POSTGRES_PASSWORD)"
MQ_USER="$(setting RABBITMQ_USER)"; MQ_USER="${MQ_USER:-gebeta}"
MQ_PASSWORD="$(setting RABBITMQ_PASSWORD)"
KC_PORT="$(setting KEYCLOAK_PORT)"; KC_PORT="${KC_PORT:-8180}"
KC_ADMIN="$(setting KEYCLOAK_ADMIN)"; KC_ADMIN="${KC_ADMIN:-admin}"
KC_ADMIN_PASSWORD="$(setting KEYCLOAK_ADMIN_PASSWORD)"
USER_PASSWORD="$(setting GEBETA_DEV_PASSWORD)"
KC="http://localhost:$KC_PORT"
VHOST=gebeta_institutions
API_PORT=5091
WEB_PORT=5174
INSTITUTIONS=(sacco mfi)

# The port the postgres container is published on now, which can differ from POSTGRES_PORT (it may have been started with another): the
# demo must load into that container's databases, never into another PostgreSQL on this machine.
published_pg_port() {
  local published
  published=$(compose port postgres 5432 2>/dev/null | tail -1 | sed 's/.*://')
  [ -n "$published" ] || { echo "The postgres container is not running: docker compose -f deploy/docker-compose.yml up -d postgres rabbitmq keycloak" >&2; exit 2; }
  echo "$published"
}

connection() { echo "Host=localhost;Port=$PG_PORT;Database=gebeta_$1;Username=$PG_USER;Password=$PG_PASSWORD"; }
compose() { docker compose -f "$here/docker-compose.yml" --env-file "$env_file" "$@"; }
psql_in() { compose exec -T postgres psql -U "$PG_USER" -d "$1" -Atc "$2"; }

setup() {
  PG_PORT="$(published_pg_port)"
  [ -n "$USER_PASSWORD" ] || { echo "Set GEBETA_DEV_PASSWORD in deploy/.env: the demo users sign in with it." >&2; exit 2; }
  export PATH="$HOME/.dotnet:$PATH"

  for key in "${INSTITUTIONS[@]}"; do
    db="gebeta_$key"
    if [ "$(psql_in postgres "select 1 from pg_database where datname = '$db'")" != 1 ]; then
      echo "• Database $db"
      psql_in postgres "create database $db" >/dev/null
    fi
    abbreviation=$([ "$key" = sacco ] && echo STS || echo KMF)
    if [ "$(psql_in "$db" "select 1 from information_schema.tables where table_schema = 'core' and table_name = 'company'")" = 1 ] \
       && [ "$(psql_in "$db" "select 1 from core.company where abbreviation = '$abbreviation'")" = 1 ]; then
      echo "• $key: demo data already loaded"
    else
      echo "• $key: loading the demo data (a few minutes)"
      dotnet run --project "$root/src/Tools/Gebeta.Demo" -- --institution "$key" "$(connection "$key")" | grep -E '^(•|Loaded)' || { echo "Loading $key failed." >&2; exit 1; }
    fi
  done

  echo "• RabbitMQ virtual host $VHOST"
  compose exec -T rabbitmq rabbitmqctl add_vhost "$VHOST" >/dev/null 2>&1 || true
  compose exec -T rabbitmq rabbitmqctl set_permissions -p "$VHOST" "$MQ_USER" ".*" ".*" ".*" >/dev/null

  token=$(curl -sf -d client_id=admin-cli -d grant_type=password --data-urlencode "username=$KC_ADMIN" --data-urlencode "password=$KC_ADMIN_PASSWORD" \
    "$KC/realms/master/protocol/openid-connect/token" | python3 -c 'import json,sys; print(json.load(sys.stdin)["access_token"])') \
    || { echo "Cannot sign in to Keycloak at $KC as $KC_ADMIN." >&2; exit 1; }
  for key in "${INSTITUTIONS[@]}"; do
    if [ "$(curl -s -o /dev/null -w '%{http_code}' -H "Authorization: Bearer $token" "$KC/admin/realms/$key")" != 200 ]; then
      echo "• Keycloak realm $key"
      curl -sf -X POST -H "Authorization: Bearer $token" -H "Content-Type: application/json" --data-binary "@$here/keycloak/demo/$key-realm.json" "$KC/admin/realms" >/dev/null
    fi
    found=$(curl -sf -H "Authorization: Bearer $token" "$KC/admin/realms/$key/users?username=$key.admin&exact=true")
    if [ "$found" = "[]" ]; then
      echo "• Keycloak user $key.admin"
      KEY="$key" PASSWORD="$USER_PASSWORD" python3 -c '
import json, os
key = os.environ["KEY"]
print(json.dumps({"username": f"{key}.admin", "enabled": True, "firstName": "Demo", "lastName": "Administrator", "email": f"{key}.admin@demo.local",
    "emailVerified": True, "credentials": [{"type": "password", "value": os.environ["PASSWORD"], "temporary": False}]}))' \
        | curl -sf -X POST -H "Authorization: Bearer $token" -H "Content-Type: application/json" --data-binary @- "$KC/admin/realms/$key/users" >/dev/null
    fi
  done

  echo
  echo "Ready. Run, each in its own terminal:"
  echo "  deploy/institutions-demo.sh api"
  echo "  deploy/institutions-demo.sh web"
  echo "then open http://localhost:$WEB_PORT/?institution=sacco or ?institution=mfi and sign in as sacco.admin or mfi.admin (GEBETA_DEV_PASSWORD)."
}

api() {
  PG_PORT="$(published_pg_port)"
  export PATH="$HOME/.dotnet:$PATH"
  cd "$root/src/Gebeta.Api"
  export ASPNETCORE_ENVIRONMENT=Development ASPNETCORE_URLS="http://localhost:$API_PORT" Database__MigrateOnStartup=true
  export Institutions__sacco__Name="Selam Teachers' SACCO" Institutions__sacco__Authority="$KC/realms/sacco" ConnectionStrings__sacco="$(connection sacco)"
  export Institutions__mfi__Name="Kidan Microfinance" Institutions__mfi__Authority="$KC/realms/mfi" ConnectionStrings__mfi="$(connection mfi)"
  export SignIn__ListInstitutions=true Security__BootstrapAdmins__0=sacco.admin Security__BootstrapAdmins__1=mfi.admin
  export RabbitMq__VirtualHost="$VHOST" RabbitMq__UserName="$MQ_USER" RabbitMq__Password="$MQ_PASSWORD"
  export Documents__PublicUrl="http://localhost:$WEB_PORT"
  # What a SACCO or an MFI uses: no restaurant, factory, stock, buying or selling. Entries 8 to 12 of appsettings.json's list are blanked.
  local i=0
  for module in core accounting cash payroll hr assets documents fleet microfinance "" "" "" ""; do export "Modules__Enabled__$i=$module"; i=$((i + 1)); done
  exec dotnet run --no-launch-profile
}

web() {
  cd "$root/web"
  GEBETA_API="http://localhost:$API_PORT" exec npx vite --port "$WEB_PORT" --strictPort
}

case "${1:-}" in
  setup) setup ;;
  api) api ;;
  web) web ;;
  *) sed -n '2,10p' "$0" | sed 's/^# \{0,1\}//'; exit 2 ;;
esac
