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

## Регрессионные проверки

- [HTTP-контракт](../WebApi.Tests/Contracts/ContractTests.cs) проверяет реальные тела всех восьми успешных ответов и свойства Swagger по независимому списку полей ТЗ. Для ошибок сверяются форматы тела, у 409 также проверяются причины по каждой команде.
- [Границы расписания](../WebApi.Tests/Contracts/QueryContractTests.cs) проверяют пустую дробную часть, время без смещения, UTC и смещение от UTC.
- [Проверки времени](../WebApi.Tests/Enrollments/ChangeTests.cs) удерживают строку занятия в PostgreSQL, дожидаются блокировки отмены и меняют показания часов. Отдельно проверяется покупка и увеличение брони при переходе через полночь UTC.
- [Проверки очереди](../WebApi.Tests/Waitlist/WaitlistTests.cs) удерживают абонемент второго клиента, пока первая группа занимает все места. Отдельные сценарии проверяют пропуск неоплачиваемых заявок, повторное использование ключа и откат при сбое.

В дополнительном прогоне на отдельной БД проверена очередь из 10 000 заявок на одно место. Первые 257 клиентов имели нулевой баланс. Бронь получил клиент на позиции 258, остальные 9 742 остались в очереди. Повтор отмены сохранил один возврат и одно списание. В отдельном наборе из 200 000 занятий на 24 места для каждого занятия созданы две брони по одному месту. Отчёт верно показал суммарную вместимость 4 800 000 мест и 400 000 занятых мест. Эти проверки объёма выполнены отдельно от штатного набора тестов.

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
