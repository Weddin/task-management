# Task Management Service

API-сервис для управления задачами пользователя (ASP.NET Core, .NET 8) с асинхронным
информированием об изменениях через RabbitMQ и отдельным сервисом-слушателем.

## Стек

| Назначение | Технология |
| --- | --- |
| API | ASP.NET Core 8, Minimal APIs, Swagger |
| ORM / миграции | EF Core 8 (Npgsql), PostgreSQL 16 |
| Очередь событий | RabbitMQ 3.13, MassTransit 8 |
| Логирование | Serilog (консоль + файлы `logs/*.log`) |
| Трассировка | OpenTelemetry + OTLP-коллектор |
| Тесты | xUnit, FluentAssertions, Moq |
| Упаковка | Docker, Docker Compose |

## Структура решения

```
src/
  TaskManagement.Core            # TaskItem и статусы, ITaskRepository, TaskService, DTO, события-абстракции, валидаторы
  TaskManagement.Infrastructure  # TaskDbContext, EfTaskRepository, миграция при старте
  TaskManagement.Eventing        # контракт TaskChangedEvent, publisher и consumer, опции RabbitMQ и каналов доставки
  TaskManagement.Api             # HTTP-эндпоинты, обработка ошибок, Swagger (producer)
  TaskManagement.EventListener   # отдельный сервис-слушатель: приём событий по HTTP и чтение очереди
tools/
  TaskManagement.Migrations.Postgres # design-time фабрика и миграции EF Core
tests/
  TaskManagement.UnitTests       # 164 unit-теста (Core, репозиторий, валидаторы, eventing)
  TaskManagement.IntegrationTests # 32 интеграционных теста (PostgreSQL, RabbitMQ, HTTP API)
```

Внутри `TaskManagement.Core` границы сохранены папками и пространствами имён:
`Entities`, `Repositories`, `Validation` (доменная часть) и `Abstractions`, `DTOs`,
`Exceptions`, `Services` (прикладная часть).

Зависимости направлены внутрь: `Core` не знает ни про EF Core, ни про HTTP, ни про RabbitMQ.
`Infrastructure` и `Eventing` реализуют его абстракции `ITaskRepository` и `ITaskEventPublisher`.

## Требования

- .NET SDK 8.0
- Docker и Docker Compose (для PostgreSQL, RabbitMQ и OTLP-коллектора)
- `dotnet-ef` (только если нужно добавлять миграции): `dotnet tool install -g dotnet-ef`

## Запуск через Docker Compose (основной способ)

```bash
docker compose up --build -d
```

Поднимаются пять сервисов: PostgreSQL, RabbitMQ, API, слушатель событий и OTel-коллектор.

| Сервис | Порт в хосте |
| --- | --- |
| API | http://localhost:8080 (Swagger: http://localhost:8080/swagger) |
| Слушатель событий | http://localhost:8081 (Swagger: http://localhost:8081/swagger) |
| PostgreSQL | 5433 (5432 оставлен локальному Postgres.app) |
| RabbitMQ | 5672, management UI http://localhost:15672 (guest/guest) |
| OTLP-коллектор | 4318 |

API применяет миграции при старте самостоятельно, отдельная команда не нужна.

Проверка:

```bash
curl http://localhost:8080/health
```

Логи слушателя (там видны события об изменениях задач):

```bash
docker compose logs -f event-listener
```

Остановка и полная очистка:

```bash
docker compose down            # остановить
docker compose down -v         # остановить и удалить тома с данными
```

## Запуск локально (без контейнеров для приложения)

1. Поднять инфраструктуру:

   ```bash
   docker compose up -d postgres rabbitmq
   ```

2. Задать подключение и учётные данные: в `appsettings.json` их нет (см. раздел «Секреты»),
   поэтому локальный запуск читает их из переменных окружения:

   ```bash
   export ConnectionStrings__postgres="Host=localhost;Port=5433;Database=taskmanager;Username=postgres;Password=postgres"
   export RabbitMq__Password=guest
   ```

3. Запустить API (порт 5059 из `launchSettings.json`):

   ```bash
   dotnet run --project src/TaskManagement.Api
   ```

4. В другом терминале запустить слушатель событий — он поднимется на
   `http://localhost:8081`, и API отправит ему события по этому адресу:

   ```bash
   dotnet run --project src/TaskManagement.EventListener
   ```

По умолчанию API подключается к `Host=localhost;Port=5433`, то есть к контейнеру PostgreSQL.

## API

Все ответы ошибок — RFC 9110 ProblemDetails (`Content-Type: application/problem+json`).

| Метод | Путь | Назначение |
| --- | --- | --- |
| POST | `/api/tasks` | создать задачу |
| GET | `/api/tasks?userId={userId}` | список задач пользователя (новые первыми) |
| GET | `/api/tasks/{id}` | одна задача |
| PUT | `/api/tasks/{id}` | изменить название, описание и статус |
| DELETE | `/api/tasks/{id}` | удалить задачу |
| GET | `/health` | проверка живости |

Статус задачи передаётся строкой: `new`, `inProgress`, `done`.
Разрешённые переходы: `new -> inProgress`, `inProgress -> done`, `new -> done`,
`inProgress -> new`. Из `done` назад перейти нельзя — такой запрос даёт 400.
Новую задачу нельзя создать сразу в `done` — это тоже 400: задача начинается с `new`
или `inProgress`, а в `done` переходит через `PUT`.
Повторить текущий статус можно: `PUT` с уже установленным статусом — корректный `200`, а не
ошибка. Такой запрос считается обычным обновлением: `version` увеличивается и публикуется
`task.updated` (изменение названия или описания в этом же запросе — обычное дело).

Каждая задача отдаёт поле `version` (целое, начинается с 1 и увеличивается на единицу при
каждом изменении). Чтобы обновить задачу безопасно, верните в `PUT` тот `version`, который
получили при чтении: если к этому моменту задачу изменил другой клиент, ответ будет 409.
Поле `version` в теле `PUT` не обязательное: без него запрос означает «пиши как есть», и
побеждает последний запрос. Ответ `GET` всегда содержит актуальный `version`, поэтому повторить
чтение перед записью достаточно.

### Примеры

Создание:

```bash
curl -X POST http://localhost:8080/api/tasks \
  -H 'Content-Type: application/json' \
  -d '{
    "userId": "22222222-2222-2222-2222-222222222222",
    "title": "Prepare the release",
    "description": "Collect change notes",
    "status": "new"
  }'
```

Ответ `201 Created`, тело:

```json
{
  "id": "c9f76e39-f129-4c31-9f2a-568c0175a59b",
  "userId": "22222222-2222-2222-2222-222222222222",
  "title": "Prepare the release",
  "description": "Collect change notes",
  "status": "new",
  "createdAt": "2026-11-30T22:43:12.434001Z",
  "updatedAt": "2026-11-30T22:43:12.434001Z",
  "version": 1
}
```

Изменение статуса — с тем `version`, который вернул `GET`:

```bash
curl -X PUT http://localhost:8080/api/tasks/{id} \
  -H 'Content-Type: application/json' \
  -d '{ "title": "Prepare the release", "description": "In progress", "status": "inProgress", "version": 1 }'
```

Ответ `200 OK` с `"version": 2`. Если прислать устаревший `version`, ответ — `409`.

Список и удаление:

```bash
curl "http://localhost:8080/api/tasks?userId=22222222-2222-2222-2222-222222222222"
curl -X DELETE http://localhost:8080/api/tasks/{id}
```

Коды ответов:

| Код | Когда |
| --- | --- |
| 201 | задача создана |
| 200 | прочитано или обновлено |
| 204 | удалено |
| 400 | некорректное тело, пустое название, запрещённый переход статуса, создание задачи сразу в `done` |
| 404 | задачи нет |
| 409 | задачу изменили параллельно: присланный `version` устарел либо строка изменилась между чтением и записью |

## События об изменениях задач

Изменение задачи доходит до слушателя двумя путями. Оба описывают одно и то же событие с одним
и тем же `EventId`:

- **синхронно** (пункт 2 ТЗ): после записи в БД API сам вызывает слушателя — `POST
  /api/task-events`;
- **асинхронно** (пункт 3 ТЗ): API публикует `TaskChangedEvent` в RabbitMQ, слушатель читает
  очередь.

Канал выбирает ключ `TaskEvents:Transport`: `Both` (по умолчанию), `Http` или `Queue`.

### Синхронное взаимодействие: методы слушателя

Слушатель — веб-сервис на `http://localhost:8081` (в контейнере тот же порт):

| Метод | Путь | Ответ |
| --- | --- | --- |
| POST | `/api/task-events` | `202 Accepted`, если событие записано в лог; `400 ProblemDetails`, если у события нет `TaskId`, `UserId` или `Title` |
| GET | `/health` | `200` |
| GET | `/swagger` | документация методов слушателя |

Слушатель принимает событие и логирует его. Своей базы событий у него нет: записью изменений
служат его логи. Одно и то же событие он может получить и по HTTP, и из очереди — путь доставки
видно в строке лога по `Source=http` или `Source=queue`. `EventId` при этом один, и он же служит
ключом идемпотентности: по нему видно, что две строки описывают одно изменение, а не два.

`POST /api/task-events` — внутренняя метода канала доставки. Тело запроса ограничено 16 КБ
(`Kestrel:Limits:MaxRequestBodySize`), потому что на одно изменение приходится одно событие:
слишком большое тело слушатель не читает и отвечает 413.
Авторизации у неё нет — как и у всего этого сервиса: авторизации в ТЗ нет. Поэтому порт 8081
рассчитан на сеть сервиса, а не на открытый интернет.

### Если слушатель или брокер недоступны

- синхронный вызов нелетальный: таймаут `TaskEvents:ListenerTimeoutSeconds` (по умолчанию 2 с),
  ошибка соединения или не-2xx ответ пишутся в лог API предупреждением, а ответ клиенту
  остаётся прежним (`201`, `200`, `204`). Цена синхронного канала — деградировавший слушатель
  добавляет запросу ожидание до этого таймаута; если оно не нужно, `TaskEvents:Transport=Queue`
  убирает синхронный вызов совсем;
- публикация в очередь ведёт себя как раньше: запись в БД уже сохранена, ошибка публикации
  логируется и отдаётся как 502 ProblemDetails. 502 здесь не откат изменения: задача сохранена,
  не доставлено только событие, поэтому повтор запроса создаёт ещё одно событие об этом изменении.

Отсюда сознательная асимметрия: `PUT` может вернуть 502 из-за очереди, хотя слушатель уже принял
это же событие по HTTP. Порядок именно такой — сначала синхронный вызов, потом очередь: отказ
брокера не должен отменять обязательный синхронный канал.

### Асинхронное взаимодействие: RabbitMQ

- обмен: `task-events` (durable fanout), очередь: `task-events` (durable), связка exchange → queue;
- dead-леттер: обмен `task-events-dlx` и очередь `task-events-dlq` — туда попадают сообщения,
  отклонённые без возврата в очередь. В режиме `Raw` это сообщения, которые не удалось разобрать;
  в режиме `MassTransit` нечитаемое сообщение остаётся в служебной очереди MassTransit `_error`,
  искать его нужно там;
- имена можно изолировать префиксом `RabbitMq:EndpointPrefix` (по умолчанию пустой):
  `"EndpointPrefix": "staging:"` даёт `staging:task-events`, `staging:task-events-dlx`,
  `staging:task-events-dlq`;
- топологию объявляет и API, и слушатель одними и теми же аргументами, поэтому API публикует
  события, даже если слушатель никогда не запускался, и ни одно событие не теряется из-за
  отсутствия очереди;
- типы событий: `task.created`, `task.updated`, `task.deleted`;
- в событии есть `EventId`, `TaskId`, `UserId`, `Title`, `Description`, `Status`,
  `PreviousStatus`, `CreatedAt`, `UpdatedAt`, `OccurredAt`; статусы передаются именами
  (`"New"`, `"InProgress"`, `"Done"`), потребитель понимает и числовую форму старых продюсеров;
- `PreviousStatus` есть только у `task.updated`: у созданной задачи предыдущего статуса нет,
  а удалённая задача сообщается со статусом, в котором её удалили. Если `PUT` оставил статус
  прежним, `PreviousStatus` равен `Status`, и в логе статус печатается один раз (`Status=InProgress`):
  перехода не было, и придумывать его лог не должен.

Строка лога слушателя:

```
[02:43:50 INF] Task event task.updated: TaskId=c9f76e39-... UserId=22222222-... Title="Prepare the release" Status=New->InProgress CreatedAt=2026-11-30T22:43:12Z UpdatedAt=2026-11-30T22:43:50Z EventId=1cf3... OccurredAt=2026-11-30T22:43:50Z Source=http
[02:43:50 INF] Task event task.updated: TaskId=c9f76e39-... UserId=22222222-... Title="Prepare the release" Status=New->InProgress CreatedAt=2026-11-30T22:43:12Z UpdatedAt=2026-11-30T22:43:50Z EventId=1cf3... OccurredAt=2026-11-30T22:43:50Z Source=queue
[02:43:12 INF] Task event task.created: TaskId=c9f76e39-... UserId=22222222-... Title="Prepare the release" Status=New CreatedAt=2026-11-30T22:43:12Z UpdatedAt=2026-11-30T22:43:12Z EventId=6d8a... OccurredAt=2026-11-30T22:43:12Z Source=http
```

При `TaskEvents:Transport=Both` одно изменение попадает в лог дважды — по одному разу на канал.
Это ожидаемо: одинаковый `EventId` в обеих строках и показывает, что изменение было одним.
`TaskEvents:Transport=Http` или `Queue` оставляют в логе одну строку.

Режим слушателя выбирается ключом `Listener:Mode`, и в очереди всегда ровно один потребитель:

- `MassTransit` (по умолчанию) — слушает очередь через MassTransit;
- `Raw` — сырой потребитель RabbitMQ (`IChannel` + manual ack): переподключается с
  экспоненциальной задержкой (1..30 с), если брокер недоступен, а сообщения, которые не
  получаются разобрать, отправляет в dead-леттер очередь, а не бесконечно возвращает в очередь.

```bash
Listener__Mode=Raw dotnet run --project src/TaskManagement.EventListener
```

## Конфигурация

API, `src/TaskManagement.Api/appsettings.json`:

| Ключ | Значение по умолчанию | Назначение |
| --- | --- | --- |
| `ConnectionStrings:postgres` | пусто — значение задаётся извне | подключение к PostgreSQL |
| `Persistence:MigrationsAssembly` | `TaskManagement.Migrations.Postgres` | сборка с миграциями EF Core |
| `Persistence:LogSensitiveData` | `false` | логировать значения параметров запросов EF Core |
| `RabbitMq:Host`, `RabbitMq:Port` | `localhost`, `5672` | адрес брокера |
| `RabbitMq:Username`, `RabbitMq:Password` | `guest`, пусто — пароль задаётся извне, без него процесс не стартует | учётные данные |
| `RabbitMq:VirtualHost` | `/` | виртуальный хост |
| `RabbitMq:EventExchange`, `RabbitMq:EventQueue` | `task-events`, `task-events` | обмен и очередь событий |
| `RabbitMq:DeadLetterExchange`, `RabbitMq:DeadLetterQueue` | `task-events-dlx`, `task-events-dlq` | куда попадают сообщения, которые не удалось разобрать |
| `RabbitMq:EndpointPrefix` | пусто | префикс всех имён топологии (`staging:task-events` и т. д.) |
| `RabbitMq:PrefetchCount` | `10` | prefetch сырого потребителя |
| `TaskEvents:Transport` | `Both` | как доставлять события слушателю: `Both`, `Http` или `Queue` |
| `TaskEvents:ListenerBaseUrl` | пусто — адрес задаётся извне | куда API отправляет синхронный `POST /api/task-events`; без него процесс не стартует, если канал включает HTTP |
| `TaskEvents:ListenerTimeoutSeconds` | `2` | сколько секунд ждём ответ слушателя (1..60) |
| `OpenTelemetry:OtlpEndpoint` | пусто (экспорт выключен) | адрес OTLP-коллектора, например `http://localhost:4318` |
| `OpenApi:EnableSwagger` | `true` | включить Swagger UI |
| `Serilog:MinimumLevel` | `Information` | уровень логирования |

Слушатель, `src/TaskManagement.EventListener/appsettings.json`: `Listener:Mode`, секция `RabbitMq`,
`OpenTelemetry:OtlpEndpoint`, `OpenApi:EnableSwagger`, `Serilog`. Адрес HTTP-приёма событий в
appsettings не записан: локально его даёт профиль запуска (`http://localhost:8081` из
`Properties/launchSettings.json`), в контейнере — `ASPNETCORE_URLS` из `docker-compose.yml`
(`http://+:8081`).

Секция `RabbitMq` проверяется при старте процесса: отсутствующая секция, порт вне диапазона,
пустое имя очереди или виртуальный хост без `/` дают понятную ошибку вида
`Invalid RabbitMq configuration: ...` вместо неочевидного сбоя соединения позже. Секция
`TaskEvents` проверяется так же: неизвестное имя канала или HTTP-канал без адреса слушателя дают
`Invalid TaskEvents configuration: ...`.

Все ключи можно переопределить переменными окружения через `__`, например
`ConnectionStrings__postgres` или `RabbitMq__Host` (так сделано в `docker-compose.yml`).

### Секреты

Пароли не лежат в репозитории: в `appsettings.json` эти ключи пустые, значения приходят
из окружения. В `docker-compose.yml` они заданы переменными окружения контейнеров — там это
дефолтные креды локальных контейнеров PostgreSQL и RabbitMQ, а не секреты среды.

Локальный запуск без контейнеров приложения — переменные окружения:

```bash
export ConnectionStrings__postgres="Host=localhost;Port=5433;Database=taskmanager;Username=postgres;Password=postgres"
export RabbitMq__Password=guest
```

или user-secrets (значения не попадают в репозиторий и не мешают другим проектам):

```bash
cd src/TaskManagement.Api
dotnet user-secrets init
dotnet user-secrets set "ConnectionStrings:postgres" "Host=localhost;Port=5433;Database=taskmanager;Username=postgres;Password=postgres"
dotnet user-secrets set "RabbitMq:Password" "guest"
```

Если строка подключения не задана, API падает при старте с понятным сообщением
`Connection string 'ConnectionStrings:postgres' is not configured` вместо неочевидной
ошибки подключения к базе.

## Миграции

Миграции применяются при старте API. Добавлять и применять их вручную нужно только при
изменении модели:

```bash
export PATH="$PATH:$HOME/.dotnet/tools"

dotnet ef migrations add NewMigration \
  --project tools/TaskManagement.Migrations.Postgres \
  --startup-project tools/TaskManagement.Migrations.Postgres \
  --context TaskDbContext

export ConnectionStrings__postgres="Host=localhost;Port=5433;Database=taskmanager;Username=postgres;Password=postgres"

dotnet ef database update \
  --project tools/TaskManagement.Migrations.Postgres \
  --startup-project tools/TaskManagement.Migrations.Postgres \
  --context TaskDbContext
```

Design-time фабрика `PostgresDbContextFactory` читает `ConnectionStrings__postgres`, поэтому
пароль не фигурирует ни в командах, ни в файлах репозитория. Проверить, что модель и
миграции согласованы: `dotnet ef migrations has-pending-model-changes` (должно ответить
`No changes have been made to the model since the last migration`).

Схема: таблица `public.tasks` — `Id uuid PK`, `Title varchar(200)`, `Description varchar(4000)`,
`Status integer`, `UserId uuid`, `CreatedAt`/`UpdatedAt timestamp with time zone`,
`Version integer` (token оптимистической блокировки, `int` в C# — тип совпадает с моделью,
миграцией и snapshot).

## Тесты

Всё одним скриптом — он сам поднимает тестовую инфраструктуру:

```bash
./scripts/run-tests.sh              # unit + integration
./scripts/run-tests.sh unit         # только unit
./scripts/run-tests.sh integration  # только integration
```

**Unit — 164 теста** (`dotnet test tests/TaskManagement.UnitTests -c Release`): инварианты и
переходы статусов `TaskItem`, поведение `TaskService` (публикация событий, ошибки,
конкурентность), `EfTaskRepository` на InMemory-провайдере, валидаторы запросов, имена и
аргументы топологии RabbitMQ, валидация `RabbitMqOptions` (в том числе отказ старта при
незаданном пароле), каналы доставки событий (`TaskEvents:Transport`, обязательный адрес
слушателя, состав регистрированных транспортов), контракт публикуемого события (тип изменения,
имена статусов, отсутствие `PreviousStatus` у создания и удаления, отсутствие стрелки, когда
статус не менялся), доставка одного события обоим каналам с одним `EventId` и в порядке
«сначала слушатель, потом очередь», разбор payload события и приём события методом слушателя.

**Integration — 32 теста** (`dotnet test tests/TaskManagement.IntegrationTests -c Release`) на
настоящих PostgreSQL и RabbitMQ из `docker-compose.test.yml`: отдельный compose-проект
`task-management-it`, порты `127.0.0.1:5434` и `127.0.0.1:5673`, свой volume — с локальным
`docker compose` ничего не пересекается.

- схема после миграций: колонки и их типы, `Version` — `integer`, даты с таймзоной;
- `EfTaskRepository` и `TaskService` против PostgreSQL: CRUD, выборка только своих задач по
  свежести, рост `Version` на каждое изменение, `TaskConcurrencyException` на устаревшей
  версии строки и отсутствие изменений после конфликта;
- HTTP API целиком через `WebApplicationFactory`: `201` с `version: 1`, `400` на создании задачи
  сразу в `done`, `application/problem+json` на невалидное тело, `404`, список по пользователю,
  `PUT` с повтором текущего статуса, `PUT` с актуальной версией и с устаревшей (`409`),
  `DELETE` -> `204` -> `404`;
- публикация событий: `task.created`, `task.updated`, `task.deleted` доходят в очередь
  `task-events` ровно один раз, не смешиваются между задачами и содержат поля контракта.

Фикстура поднимает контейнеры, если они не запущены, ждёт их готовности, применяет миграции и
чистит очередь перед прогоном. Она же фиксирует `TaskEvents__Transport=Queue`: интеграционные
тесты читают ровно тот канал, который сами производят, и не зависят от запущенного слушателя.

## CI

`.github/workflows/ci.yml` (push и pull request): `setup-dotnet` 8.0.x, `docker compose -f
docker-compose.test.yml up -d --wait`, restore, аудит уязвимых пакетов (падает при находках),
Release-сборка, unit-тесты, интеграционные тесты; при падении логи тестовой инфраструктуры
выкладываются артефактом.

## Наблюдаемость

- Serilog: консоль + файлы `logs/task-api-.log` и `logs/task-event-listener-.log`
  (rotating daily), запросы API логируются через `UseSerilogRequestLogging`.
- OpenTelemetry: трассировки ASP.NET Core, HTTP-клиента и MassTransit; экспорт в OTLP.
  В `docker compose` поднят коллектор `otel-collector` (конфиг
  `observability/otel-collector.yaml`, экспорт в консоль). Чтобы включить экспорт у локального
  процесса, задайте `OpenTelemetry__OtlpEndpoint=http://localhost:4318`.

## Примечание

Папка `sql/` относится к отдельному заданию (табличная функция по платежам) и к работе этого
сервиса не относится.
