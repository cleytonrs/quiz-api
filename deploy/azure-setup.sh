#!/usr/bin/env bash
# =============================================================================
# One-time Azure setup for the quiz-api + quiz-web live demo (free tiers only).
#
# Run it in Azure Cloud Shell (Bash):  bash azure-setup.sh
#
# Creates:
#   - Azure SQL Database (free offer, auto-pauses when the monthly free amount is used)
#   - Azure Container Apps environment (Consumption, logs disabled) + the quiz-api app
#   - Azure Static Web Apps (Free) for quiz-web
#   - An Entra ID app with GitHub OIDC federated credentials, so GitHub Actions can
#     deploy without any stored password or token
#
# Prerequisite: the quiz-api image must already exist in GitHub Container Registry
# (pushed by the CI on main) and the package must be public.
# =============================================================================
set -euo pipefail

# ---- Settings ---------------------------------------------------------------
GITHUB_OWNER="cleytonrs"
API_REPO="quiz-api"
WEB_REPO="quiz-web"
LOCATION="eastus2"                       # Region with Static Web Apps + SQL free offer
RESOURCE_GROUP="rg-quiz-demo"
SUFFIX="$(echo -n "$(az account show --query id -o tsv)" | md5sum | cut -c1-6)"
SQL_SERVER="sql-quiz-${SUFFIX}"
SQL_DB="quizdb"
SQL_ADMIN="quizadmin"
CA_ENV="cae-quiz-demo"
CA_APP="quiz-api"
SWA_NAME="swa-quiz-web-${SUFFIX}"
IMAGE="ghcr.io/${GITHUB_OWNER}/${API_REPO}:latest"
OIDC_APP_NAME="github-quiz-demo-deploy"

SUBSCRIPTION_ID="$(az account show --query id -o tsv)"
TENANT_ID="$(az account show --query tenantId -o tsv)"

echo "==> Registering resource providers (first run can take a few minutes)"
az extension add --name containerapp --upgrade --only-show-errors
for ns in Microsoft.App Microsoft.OperationalInsights Microsoft.Sql Microsoft.Web; do
  az provider register --namespace "$ns" --wait
done

echo "==> Resource group"
az group create --name "$RESOURCE_GROUP" --location "$LOCATION" --output none

# ---- Azure SQL (free offer) ---------------------------------------------------
echo "==> Azure SQL server + free database"
SQL_PASSWORD="$(openssl rand -base64 24 | tr -dc 'A-Za-z0-9' | cut -c1-20)Aa1!"
az sql server create \
  --name "$SQL_SERVER" --resource-group "$RESOURCE_GROUP" --location "$LOCATION" \
  --admin-user "$SQL_ADMIN" --admin-password "$SQL_PASSWORD" --output none

# Allow connections from Azure services (Container Apps) only
az sql server firewall-rule create \
  --server "$SQL_SERVER" --resource-group "$RESOURCE_GROUP" \
  --name AllowAzureServices --start-ip-address 0.0.0.0 --end-ip-address 0.0.0.0 --output none

az sql db create \
  --server "$SQL_SERVER" --resource-group "$RESOURCE_GROUP" --name "$SQL_DB" \
  --edition GeneralPurpose --compute-model Serverless --family Gen5 --capacity 2 \
  --use-free-limit true --free-limit-exhaustion-behavior AutoPause \
  --backup-storage-redundancy Local --output none

FREE="$(az sql db show --server "$SQL_SERVER" --resource-group "$RESOURCE_GROUP" --name "$SQL_DB" \
  --query "[useFreeLimit, freeLimitExhaustionBehavior]" -o tsv | tr '\n' ' ')"
echo "    useFreeLimit / freeLimitExhaustionBehavior: $FREE"
if [[ "$FREE" != *"True"*"AutoPause"* && "$FREE" != *"true"*"AutoPause"* ]]; then
  echo "!! The database is NOT on the free offer with AutoPause. Deleting it to avoid charges."
  az sql db delete --server "$SQL_SERVER" --resource-group "$RESOURCE_GROUP" --name "$SQL_DB" --yes
  exit 1
fi

CONNECTION_STRING="Server=tcp:${SQL_SERVER}.database.windows.net,1433;Initial Catalog=${SQL_DB};User ID=${SQL_ADMIN};Password=${SQL_PASSWORD};Encrypt=True;TrustServerCertificate=False;Connection Timeout=60;"
JWT_KEY="$(openssl rand -base64 48)"

# ---- Static Web Apps (Free) ---------------------------------------------------
echo "==> Static Web Apps (Free) for ${WEB_REPO}"
az staticwebapp create --name "$SWA_NAME" --resource-group "$RESOURCE_GROUP" \
  --location "$LOCATION" --sku Free --output none
WEB_URL="https://$(az staticwebapp show --name "$SWA_NAME" --resource-group "$RESOURCE_GROUP" --query defaultHostname -o tsv)"

# ---- Container Apps -----------------------------------------------------------
echo "==> Container Apps environment (Consumption, log storage disabled)"
az containerapp env create --name "$CA_ENV" --resource-group "$RESOURCE_GROUP" \
  --location "$LOCATION" --logs-destination none --output none

echo "==> Container app ${CA_APP} (scales to zero)"
az containerapp create --name "$CA_APP" --resource-group "$RESOURCE_GROUP" \
  --environment "$CA_ENV" --image "$IMAGE" \
  --ingress external --target-port 8080 \
  --cpu 0.25 --memory 0.5Gi --min-replicas 0 --max-replicas 1 \
  --secrets "db-connection=${CONNECTION_STRING}" "jwt-key=${JWT_KEY}" \
  --env-vars \
    "ASPNETCORE_ENVIRONMENT=Production" \
    "ConnectionStrings__DefaultConnection=secretref:db-connection" \
    "Jwt__Key=secretref:jwt-key" \
    "Cors__FrontendUrl=${WEB_URL}" \
    "Database__MigrateOnStartup=true" \
    "Database__SeedSampleData=true" \
    "Swagger__Enabled=true" \
  --output none
API_URL="https://$(az containerapp show --name "$CA_APP" --resource-group "$RESOURCE_GROUP" --query properties.configuration.ingress.fqdn -o tsv)"

# ---- GitHub Actions OIDC ------------------------------------------------------
echo "==> Entra ID app + federated credentials for GitHub Actions"
APP_ID="$(az ad app list --display-name "$OIDC_APP_NAME" --query "[0].appId" -o tsv)"
if [[ -z "$APP_ID" ]]; then
  APP_ID="$(az ad app create --display-name "$OIDC_APP_NAME" --query appId -o tsv)"
  az ad sp create --id "$APP_ID" --output none
fi

for repo in "$API_REPO" "$WEB_REPO"; do
  az ad app federated-credential create --id "$APP_ID" --parameters "{
    \"name\": \"github-${repo}-production\",
    \"issuer\": \"https://token.actions.githubusercontent.com\",
    \"subject\": \"repo:${GITHUB_OWNER}/${repo}:environment:production\",
    \"audiences\": [\"api://AzureADTokenExchange\"]
  }" --output none 2>/dev/null || echo "    (federated credential for ${repo} already exists)"
done

# Least privilege: the deploy identity can only manage this resource group
# (retries because a brand-new service principal can take a minute to replicate)
for attempt in 1 2 3 4 5 6; do
  if az role assignment create --assignee "$APP_ID" --role Contributor \
      --scope "/subscriptions/${SUBSCRIPTION_ID}/resourceGroups/${RESOURCE_GROUP}" --output none; then
    break
  fi
  echo "    waiting for the service principal to replicate (attempt ${attempt})..."
  sleep 20
done

cat <<SUMMARY

=============================================================================
Done. Live URLs (the first request may take ~30-60 s while API and DB wake up):
  quiz-web : ${WEB_URL}
  quiz-api : ${API_URL}/swagger

GitHub > ${API_REPO} > Settings > Secrets and variables > Actions > Variables:
  AZURE_CLIENT_ID          = ${APP_ID}
  AZURE_TENANT_ID          = ${TENANT_ID}
  AZURE_SUBSCRIPTION_ID    = ${SUBSCRIPTION_ID}
  AZURE_RESOURCE_GROUP     = ${RESOURCE_GROUP}
  AZURE_CONTAINER_APP_NAME = ${CA_APP}

GitHub > ${WEB_REPO} > Settings > Secrets and variables > Actions > Variables:
  AZURE_CLIENT_ID           = ${APP_ID}
  AZURE_TENANT_ID           = ${TENANT_ID}
  AZURE_SUBSCRIPTION_ID     = ${SUBSCRIPTION_ID}
  AZURE_RESOURCE_GROUP      = ${RESOURCE_GROUP}
  AZURE_STATIC_WEB_APP_NAME = ${SWA_NAME}
  API_BASE_URL              = ${API_URL}
=============================================================================
SUMMARY
