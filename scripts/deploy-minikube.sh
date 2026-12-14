#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
for tool in minikube kubectl docker; do
  if ! command -v "$tool" >/dev/null; then
    echo "Required command not found: $tool" >&2
    exit 1
  fi
done

# Read literal KEY=value lines. Never execute the contents of the file.
if [[ -f .env.k8s ]]; then
  while IFS='=' read -r key value || [[ -n "$key" ]]; do
    case "$key" in
      POSTGRES_PASSWORD|RABBITMQ_PASSWORD|JWT_SECRET) export "$key=${value%$'\r'}" ;;
    esac
  done < .env.k8s
fi

: "${POSTGRES_PASSWORD:?Set POSTGRES_PASSWORD in .env.k8s or the environment}"
: "${RABBITMQ_PASSWORD:?Set RABBITMQ_PASSWORD in .env.k8s or the environment}"
: "${JWT_SECRET:?Set JWT_SECRET in .env.k8s or the environment}"
if (( ${#JWT_SECRET} < 32 )); then
  echo "JWT_SECRET must contain at least 32 characters" >&2
  exit 1
fi
if [[ $POSTGRES_PASSWORD == *'"'* ]]; then
  echo "POSTGRES_PASSWORD must not contain double quotes in DATABASE_URL" >&2
  exit 1
fi

if ! minikube -p minikube status >/dev/null 2>&1; then
  minikube -p minikube start --driver=docker
fi

# A new pod template ensures repeated deployments pick up rebuilt local images.
tag="local-$(date +%s)-$$"
docker build --target api -t "polling-api:$tag" .
docker build --target worker -t "polling-worker:$tag" .
docker build -f Dockerfile.frontend -t "polling-frontend:$tag" .
for app in api worker frontend; do
  minikube -p minikube image load --daemon "polling-$app:$tag"
done

kube=(kubectl --context=minikube --namespace=default)
printf 'POSTGRES_PASSWORD=%s\nRABBITMQ_PASSWORD=%s\nJWT_SECRET=%s\n' \
  "$POSTGRES_PASSWORD" "$RABBITMQ_PASSWORD" "$JWT_SECRET" |
  "${kube[@]}" create secret generic polling-secrets --from-env-file=/dev/stdin \
    --dry-run=client -o yaml | "${kube[@]}" apply -f -

bash scripts/apply-kubernetes.sh "$tag"
"${kube[@]}" get pods,services,pvc
echo "Open http://$(minikube -p minikube ip):30080"
echo "Alternative: minikube -p minikube service frontend -n default --url"
