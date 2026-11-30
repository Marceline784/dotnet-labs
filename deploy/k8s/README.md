# Розгортання в Kubernetes (Лаб. 10)

Ручні маніфести: `wardrobe-api` (це catalog-api з методички), `gateway`, `auth-api` (потрібен, щоб отримати JWT, див. Лаб. 09) та інфраструктура (`sqlserver`, `redis`, `rabbitmq`). Усі проби беруть endpoints з Лаб. 07: `/health/live`, `/health/ready`, `/health/startup` (вони мапляться в усіх середовищах, також у Production).

Секрети в репозиторій НЕ потрапляють: вони створюються командами нижче. Відкриті налаштування лежать у `configmap.yaml`.

## 0. Кластер

Docker Desktop: Settings, Kubernetes, Enable Kubernetes.

```bash
kubectl version --client
kubectl config use-context docker-desktop
kubectl get nodes
```

## 1. Образи (локально, без реєстру; з кореня репозиторію)

```bash
docker build -t wardrobe-api:v1 -f Services/Wardrobe/Wardrobe.Api/Dockerfile .
docker build -t gateway:v1 -f Platform.ApiGateway/Dockerfile .
docker build -t auth-api:v1 -f Services/Auth/Auth.Api/Dockerfile .
```

## 2. Secrets (`kubectl create secret`, значення лишаються лише в кластері)

```bash
SA_PASSWORD='Str0ng!Passw0rd'
RABBIT_PASSWORD='Rabb1t!Passw0rd'
JWT_KEY="$(head -c 48 /dev/urandom | base64 | tr -d '\n')"      # однаковий для gateway, wardrobe-api і auth-api (у методичці Jwt__SecretKey, у нашому коді Jwt__SigningKey)

kubectl create secret generic sqlserver-secrets --from-literal=MSSQL_SA_PASSWORD="$SA_PASSWORD"
kubectl create secret generic rabbitmq-secrets \
  --from-literal=RABBITMQ_DEFAULT_USER=wearcast --from-literal=RABBITMQ_DEFAULT_PASS="$RABBIT_PASSWORD"

kubectl create secret generic wardrobe-secrets \
  --from-literal=ConnectionStrings__WardrobeDb="Server=sqlserver;Database=WardrobeDb;User Id=sa;Password=$SA_PASSWORD;TrustServerCertificate=True" \
  --from-literal=ConnectionStrings__redis="redis:6379" \
  --from-literal=ConnectionStrings__messaging="amqp://wearcast:$RABBIT_PASSWORD@rabbitmq:5672" \
  --from-literal=Jwt__SigningKey="$JWT_KEY"

kubectl create secret generic auth-secrets \
  --from-literal=ConnectionStrings__IdentityDb="Server=sqlserver;Database=IdentityDb;User Id=sa;Password=$SA_PASSWORD;TrustServerCertificate=True" \
  --from-literal=Jwt__SigningKey="$JWT_KEY"

kubectl create secret generic gateway-secrets --from-literal=Jwt__SigningKey="$JWT_KEY"
```

## 3. Застосування

```bash
kubectl apply -f deploy/k8s/
kubectl get pods -w                      # дочекатися Running і READY 1/1 (SQL Server стартує ~1 хв, поди сервісів перезапустяться, поки база не готова)
kubectl get pods,services
kubectl describe pod -l app=wardrobe-api    # події, стан liveness/readiness
```

## 4. Перевірка через port-forward

```bash
kubectl port-forward service/gateway 8080:80
```

В іншому терміналі (запит `/api/wardrobe-items` це аналог `/api/products` з методички; Лаб. 09 вимагає токен):

```bash
TOKEN=$(curl -s -X POST http://localhost:8080/auth/login -H "Content-Type: application/json" \
  -d '{"usernameOrEmail":"admin","password":"Admin123!"}' | sed -E 's/.*"accessToken":"([^"]+)".*/\1/')
curl -s -i http://localhost:8080/api/wardrobe-items -H "Authorization: Bearer $TOKEN"
kubectl logs deploy/gateway | grep wardrobe
```

Шлях запиту: curl, port-forward 8080, Service gateway (80 на 8080), под gateway, YARP, DNS-ім'я `wardrobe-api`, Service, один із двох подів wardrobe-api, SQL Server.

## 5. Сценарії для демонстрації

```bash
# Deployment відновлює под
kubectl delete pod -l app=wardrobe-api --wait=false && kubectl get pods -w

# readiness при недоступній базі: поди лишаються Running, але стають NotReady (liveness їх не перезапускає)
kubectl scale deploy/sqlserver --replicas=0
kubectl get pods -w
kubectl scale deploy/sqlserver --replicas=1

# зміна ConfigMap діє лише після перезапуску
kubectl edit configmap gateway-config
kubectl rollout restart deploy/gateway

# Secret лише закодований у Base64
kubectl get secret gateway-secrets -o yaml
kubectl get secret gateway-secrets -o jsonpath='{.data.Jwt__SigningKey}' | base64 -d
```

## 6. Очищення

```bash
kubectl delete -f deploy/k8s/
kubectl delete secret sqlserver-secrets rabbitmq-secrets wardrobe-secrets auth-secrets gateway-secrets
```

## Aspirate проти ручних маніфестів

| | Aspirate (`Platform.AppHost/aspirate-output`) | Вручну (`deploy/k8s`) |
|---|---|---|
| Джерело | модель AppHost, образи збирає `dotnet publish /t:PublishContainer` | Dockerfile й YAML пишуться самостійно |
| Охоплення | уся платформа й інфраструктура | gateway, wardrobe-api, auth-api, SQL Server, Redis, RabbitMQ |
| Секрети | шифруються aspirate, потрапляють у `Secret` | `kubectl create secret`, поза репозиторієм |
| Проби, репліки | немає (додаються вручну) | `/health/live`, `/health/ready`, `replicas: 2` |
| Контроль | мінімум конфігурації | повний |
