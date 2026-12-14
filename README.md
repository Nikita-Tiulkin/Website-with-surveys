# Website with Surveys

## Docker Compose

Из корня репозитория запустите `docker compose up --build`. Сайт откроется на
<http://localhost:8080>, API доступен на <http://localhost:8081>.
Compose также запускает сервисы мониторинга. Для остановки используйте `docker compose down`.

## Локальный Kubernetes на Ubuntu

Нужны работающий Docker, [minikube](https://minikube.sigs.k8s.io/docs/start/),
[kubectl](https://kubernetes.io/docs/tasks/tools/install-kubectl-linux/) и OpenSSL.
Для первой сборки нужен интернет. Из корня проекта один раз создайте локальные секреты
или заполните `.env.k8s` по образцу `.env.k8s.example`.

```bash
if [ ! -e .env.k8s ]; then
  (umask 077
   printf 'POSTGRES_PASSWORD=%s\nRABBITMQ_PASSWORD=%s\nJWT_SECRET=%s\n' \
     "$(openssl rand -hex 24)" "$(openssl rand -hex 24)" "$(openssl rand -hex 32)" > .env.k8s)
fi
./scripts/deploy-minikube.sh
minikube -p minikube service frontend -n default --url
```

Скрипт запускает профиль `minikube` с драйвером Docker, если он остановлен.
Он собирает три образа, [загружает их в minikube](https://minikube.sigs.k8s.io/docs/commands/image/),
создаёт Secret `polling-secrets` и применяет манифесты в контексте `minikube` и namespace `default`.
После готовности PostgreSQL и RabbitMQ запускаются приложения. API сам применяет миграции EF.
Сайт доступен по адресу, который напечатает скрипт. Если команда `service --url` создаёт
туннель, оставьте её терминал открытым. Релиз в GHCR и GitHub runner для этого не нужны.

Значения берутся из окружения или из `.env.k8s` в формате `KEY=value` без кавычек.
Файл имеет приоритет и исключён из Git и контекста Docker. Минимальная длина JWT_SECRET
составляет 32 символа. Пароль PostgreSQL не должен содержать двойную кавычку.
При повторном запуске используйте прежние пароли. Изменение Secret само по себе
не меняет пароль в существующей базе на PVC. У RabbitMQ хранилище временное.

```bash
kubectl --context=minikube -n default get deployments,pods,services,pvc
kubectl --context=minikube -n default logs deployment/api
kubectl --context=minikube -n default logs deployment/worker
minikube -p minikube stop
```

API проверяет соединение с БД на `/health/ready`. Worker отвечает на `/metrics` на порту 9464.
Эта проверка подтверждает доступность HTTP-сервера метрик. Сервисы мониторинга в Kubernetes не запускаются.

## CI, релиз и ручной CD

- Для PR в `main` и push в `main` GitHub Actions запускает сборку .NET 8 с анализаторами Roslyn,
  проверку пробелов и отступов через `dotnet format`, тесты и сборку трёх Docker-образов.
  CI не публикует образы. Существующий таймер сервера по-прежнему обращается к старому реестру.
- Для публикации откройте **Actions → Publish container release → Run workflow**.
  Выберите проверенный коммит через ветку или тег. По умолчанию используется `sha-<полный SHA>`.
  Можно указать уникальную версию, например `v1.0.0`. Тег `latest` запрещён.
  Скопируйте тег из сводки запуска. Для записи в GHCR workflow использует встроенный
  `GITHUB_TOKEN` с правом `packages: write`. Организация должна разрешать публикацию пакетов.
- Для ручного развёртывания зарегистрируйте через **Settings → Actions → Runners**
  собственный Linux x64 runner с дополнительной меткой `minikube`. Он должен иметь
  доступ к запущенному кластеру, `kubectl` с контекстом `minikube` и права на чтение
  Secret, применение ресурсов и просмотр состояния Deployment в `default`.
  Обычный GitHub-hosted runner не видит локальный minikube.
- Сначала создайте `polling-secrets` на целевом кластере локальным скриптом или отдельно
  с теми же тремя ключами. Для приватных образов создайте в `default` Secret типа
  `kubernetes.io/dockerconfigjson` для `ghcr.io` с правом `read:packages` и добавьте его
  в `imagePullSecrets` ServiceAccount `default`. Для публичных образов этот шаг не нужен.
- Запустите **Actions → Deploy Kubernetes release → Run workflow** и укажите тег релиза
  в `image_tag`. Workflow вызывает `scripts/apply-kubernetes.sh`. Он подставляет образы
  `ghcr.io/<owner>/polling-{api,worker,frontend}` до `kubectl apply` и ждёт готовности.
  Оба способа запуска обновляют одни и те же Deployment в minikube.
