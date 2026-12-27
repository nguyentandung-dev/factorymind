#!/usr/bin/env bash
set -euo pipefail

# Only change certificate trust on the ephemeral hosted runner.
[[ "${GITHUB_ACTIONS:-}" == true && "${RUNNER_ENVIRONMENT:-}" == github-hosted ]]
[[ $EUID -ne 0 ]]
if ! command -v certutil >/dev/null; then
  sudo apt-get update
  sudo apt-get install -y libnss3-tools
fi

# Initialize Chrome's shared NSS database before first launch, as the browser user.
nssdb="$HOME/.pki/nssdb"
if [[ ! -f "$nssdb/cert9.db" ]]; then
  mkdir -p "$nssdb"
  certutil -N -d "sql:$nssdb" --empty-password
fi
export SSL_CERT_DIR="$HOME/.aspnet/dev-certs/trust:/usr/lib/ssl/certs${SSL_CERT_DIR:+:$SSL_CERT_DIR}"
dotnet dev-certs https --trust
dotnet dev-certs https --check --trust
dotnet tool restore

export POSTGRES_PASSWORD="$(openssl rand -hex 32)"
container=$(docker run -d --rm -e POSTGRES_PASSWORD -e POSTGRES_DB=factorymind_test -p 127.0.0.1::5432 pgvector/pgvector:pg16@sha256:e6d8e5e37ceb25639628e11ca011b90ff6f2b7beb9c2698b2575f3b0038a4c30)
cleanup() {
  if [[ -n "${worker:-}" ]]; then kill "$worker" || true; fi
  if [[ -n "${api:-}" ]]; then kill "$api"; fi
  docker stop "$container" >/dev/null
}
trap cleanup EXIT
address=$(docker port "$container" 5432/tcp)
export ConnectionStrings__FactoryMind="Host=127.0.0.1;Port=${address##*:};Database=factorymind_test;Username=postgres;Password=$POSTGRES_PASSWORD"
unset POSTGRES_PASSWORD
export Jwt__SigningKey="$(openssl rand -base64 32)"
export FM_PREVIEW_PASSWORD="$(openssl rand -hex 24)Az3!"
for secret in "$ConnectionStrings__FactoryMind" "$Jwt__SigningKey" "$FM_PREVIEW_PASSWORD"; do
  echo "::add-mask::$secret"
done

timeout 45 bash -c 'until docker exec "$1" pg_isready -h 127.0.0.1 -U postgres -d factorymind_test >/dev/null; do sleep 1; done' _ "$container"
dotnet ef database update -c FactoryMindDbContext --configuration Release --no-build \
  --project src/FactoryMind.Infrastructure --startup-project src/FactoryMind.Api
dll=src/FactoryMind.Api/bin/Release/net10.0/FactoryMind.Api.dll
printf 'PreviewAdmin\nAdmin\n\n%s\n' "$FM_PREVIEW_PASSWORD" | dotnet "$dll" provision-account
ASPNETCORE_ENVIRONMENT=Development PreviewRoot="$PWD/frontend/dist" \
  dotnet "$dll" --urls https://localhost:17443 > /dev/null &
api=$!
env -u Jwt__SigningKey -u FM_PREVIEW_PASSWORD dotnet src/FactoryMind.Worker/bin/Release/net10.0/FactoryMind.Worker.dll > /dev/null &
worker=$!
timeout 45 bash -c 'until curl -fsS https://localhost:17443/ready >/dev/null 2>&1; do sleep 1; done'
unset Jwt__SigningKey ConnectionStrings__FactoryMind
npm --prefix frontend run test:preview
