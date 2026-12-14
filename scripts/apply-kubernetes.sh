#!/usr/bin/env bash
set -euo pipefail

cd "$(dirname "${BASH_SOURCE[0]}")/.."
tag=${1:?Supply an image tag}
registry=${2:-}
if [[ ! $tag =~ ^[a-zA-Z0-9_][a-zA-Z0-9_.-]{0,127}$ || ${tag,,} == latest ]]; then
  echo "Use a commit or version tag" >&2
  exit 1
fi

# Both entry points deploy to the same explicit minikube context.
kube=(kubectl --context=minikube --namespace=default)
"${kube[@]}" get secret polling-secrets -o name
"${kube[@]}" apply -f k8s/config.yaml -f k8s/data-services.yaml
for app in postgres rabbitmq; do
  "${kube[@]}" rollout status "deployment/$app" --timeout=300s
done

# Select the final images before applying so a release never starts local pods.
sed -E "s#image: polling-(api|worker|frontend):local\$#image: ${registry}polling-\\1:$tag#" k8s/applications.yaml |
  "${kube[@]}" apply -f -
for app in api worker frontend; do
  "${kube[@]}" rollout status "deployment/$app" --timeout=240s
done
