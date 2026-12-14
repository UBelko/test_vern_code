# Проверка FitnessClub

Из корня решения `dotnet test` выполняет все проверки проекта [WebApi.Tests](../WebApi.Tests). Для полного запуска нужны .NET 9 SDK, работающий Docker с Linux-контейнерами и POSIX для проверки SIGTERM. При первом запуске Docker загружает недостающие образы. Отдельно запускать Compose для тестов не требуется. Запуск самого API остаётся по [README](../README.md).

## Выбор группы

Каждый тест имеет одну основную категорию MSTest. Для сценариев Reqnroll ей соответствует тег `@BDD`.

| Группа | Команда | Что проверяет |
|---|---|---|
| Unit | `dotnet test --filter "TestCategory=Unit"` | [Правила сущностей](../WebApi.Tests/Domain) без Docker, БД и HTTP |
| Integration | `dotnet test --filter "TestCategory=Integration"` | Обработчики, HTTP через WebApplicationFactory, EF Core, транзакции, заполнение и квоты |
| BDD | `dotnet test --filter "TestCategory=BDD"` | [Приёмочные сценарии](../WebApi.Tests/Acceptance/Bookings.feature) на русском языке |
| E2E | `dotnet test --filter "TestCategory=E2E"` | [Отдельные процессы Kestrel](../WebApi.Tests/Runtime/HttpTests.cs), повтор после перезапуска, конкуренция и остановка |

Дополнительные категории могут пересекаться. Предметные области — `Enrollments`, `Waitlist`, `Schedule` и `Analytics`. Для отдельных проверок есть `Contract`, `Concurrency`, `Rollback`, `Quota`, `Smoke`, `Startup`, `Shutdown`, `Runtime`, `Database`, `Logging` и `Domain`.

```sh
dotnet test --filter "TestCategory=Logging"
dotnet test --filter "TestCategory=Database"
dotnet test --filter "TestCategory=Concurrency"
dotnet test --filter "TestCategory=Integration&TestCategory=Schedule"
dotnet test --filter "TestCategory=BDD&TestCategory=Waitlist"
dotnet test --filter "TestCategory=Contract|TestCategory=Rollback"
```

[Сценарии BDD](../WebApi.Tests/Acceptance/Bookings.feature) проверяют повтор покупки после изменения числа мест, два отказа при увеличении, выдачу группе, выход до освобождения мест и доступ к отчёту. [Шаги](../WebApi.Tests/Acceptance/BookingSteps.cs) используют тот же HTTP-клиент, что и остальные интеграционные тесты. После отказа проверяют ответ, карточку и данные в новом контексте EF. Код, который Reqnroll создаёт из Gherkin, остаётся в `obj`.

[Database](../WebApi.Tests/Runtime/PassConstraintTests.cs) проверяет отказ при записи второго абонемента и отрицательного остатка. После каждого отказа тест читает данные в новом контексте и через HTTP списывает ровно оставшийся баланс. [Logging](adr/006-logging.md) проверяет JSON реального процесса Kestrel, реакцию на прерывание запроса и отсутствие чувствительных значений при сбое.

## Изоляция

[Тестовое окружение](../WebApi.Tests/TestDatabase.cs) начинает работу при первом обращении к данным. Testcontainers параллельно запускает `postgres:16-alpine` и `redis:7-alpine` на свободных портах. Один процесс тестов использует одну пару. Два запуска получают разные базы. После прогона контейнеры удаляются. Модульные тесты не обращаются к этим службам.

Если задана хотя бы одна из переменных `TEST_POSTGRES` или `TEST_REDIS`, используются внешние службы. Для второй службы без переменной применяются параметры исходного Compose. Для своего окружения задайте обе переменные. Роль PostgreSQL должна иметь право создать и удалить отдельную БД. Для исходного Compose подходит следующий запуск в POSIX shell.

```sh
docker compose up -d --wait
TEST_POSTGRES='Host=localhost;Port=5433;Database=postgres;Username=club;Password=club' \
TEST_REDIS='localhost:6380,defaultDatabase=1' dotnet test
```

Во внешнем режиме имя БД имеет вид `club_tests_<GUID>`. Удаляется только созданная для прогона база. Ключи квоты Redis включают имя БД и истекают автоматически. Общая база Redis не очищается.

## Проверка перед сдачей

`make check` восстанавливает зависимости по lock-файлам, собирает Release, проверяет формат и модель EF, запускает тесты и сохраняет отчёт в `artifacts/tests/club.trx`. Команда требует, чтобы все тесты прошли без пропусков. На Windows проверка SIGTERM помечается как непроверенная. Для полного прогона используйте Linux с утилитой `kill`.
