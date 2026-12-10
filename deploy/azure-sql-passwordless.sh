#!/usr/bin/env bash
# =============================================================================
# Switches the quiz-api database connection to passwordless (Microsoft Entra ID).
#
# Run it in Azure Cloud Shell (Bash) after azure-setup.sh:  bash azure-sql-passwordless.sh
#
#   1. Gives the quiz-api Container App a system-assigned managed identity
#   2. Makes that identity the Microsoft Entra admin of the SQL server
#   3. Points the app to a connection string without user/password
#   4. Verifies the API still reads from the database
#   5. Disables SQL (password) authentication on the server ("Microsoft Entra-only")
#
# If step 4 fails, the previous connection string is restored and SQL authentication
# stays enabled. Safe to re-run.
# =============================================================================
set -euo pipefail

RESOURCE_GROUP="rg-quiz-demo"
CA_APP="quiz-api"
SQL_DB="quizdb"

SQL_SERVER="$(az sql server list --resource-group "$RESOURCE_GROUP" --query "[0].name" -o tsv)"
API_URL="https://$(az containerapp show --name "$CA_APP" --resource-group "$RESOURCE_GROUP" \
  --query properties.configuration.ingress.fqdn -o tsv)"
echo "==> SQL server: ${SQL_SERVER} | API: ${API_URL}"

# Keep the current connection string for a rollback
OLD_CONNECTION_STRING="$(az containerapp secret show --name "$CA_APP" --resource-group "$RESOURCE_GROUP" \
  --secret-name db-connection --query value -o tsv)"

restart_app() {
  local revision
  revision="$(az containerapp show --name "$CA_APP" --resource-group "$RESOURCE_GROUP" \
    --query properties.latestRevisionName -o tsv)"
  az containerapp revision restart --name "$CA_APP" --resource-group "$RESOURCE_GROUP" \
    --revision "$revision" --output none
}

api_reads_database() {
  # /api/quizzes needs the database; retry while the container and the serverless DB wake up
  for attempt in $(seq 1 18); do
    status="$(curl -s -o /dev/null -w "%{http_code}" --max-time 60 "${API_URL}/api/quizzes" || true)"
    if [[ "$status" == "200" ]]; then
      return 0
    fi
    echo "    attempt ${attempt}: HTTP ${status}, waiting..."
    sleep 10
  done
  return 1
}

echo "==> 1/5 Managed identity for ${CA_APP}"
PRINCIPAL_ID="$(az containerapp identity assign --name "$CA_APP" --resource-group "$RESOURCE_GROUP" \
  --system-assigned --query principalId -o tsv)"

echo "==> 2/5 Managed identity as Microsoft Entra admin of ${SQL_SERVER}"
az sql server ad-admin create --resource-group "$RESOURCE_GROUP" --server-name "$SQL_SERVER" \
  --display-name "$CA_APP" --object-id "$PRINCIPAL_ID" --output none

echo "==> 3/5 Passwordless connection string"
NEW_CONNECTION_STRING="Server=tcp:${SQL_SERVER}.database.windows.net,1433;Initial Catalog=${SQL_DB};Authentication=Active Directory Managed Identity;Encrypt=True;TrustServerCertificate=False;Connection Timeout=60;"
az containerapp secret set --name "$CA_APP" --resource-group "$RESOURCE_GROUP" \
  --secrets "db-connection=${NEW_CONNECTION_STRING}" --output none
restart_app

echo "==> 4/5 Verifying the API can read the database"
if ! api_reads_database; then
  echo "!! The API could not read the database with the managed identity. Rolling back."
  az containerapp secret set --name "$CA_APP" --resource-group "$RESOURCE_GROUP" \
    --secrets "db-connection=${OLD_CONNECTION_STRING}" --output none
  restart_app
  exit 1
fi

echo "==> 5/5 Disabling SQL authentication (Microsoft Entra-only)"
az sql server ad-only-auth enable --resource-group "$RESOURCE_GROUP" --name "$SQL_SERVER" --output none

echo
echo "Done: quiz-api now connects to Azure SQL with its managed identity; SQL passwords no longer work."
