# Fitness Club API

Нужны .NET 9 SDK и Docker.

[Пользователи и сценарии](docs/USER_STORIES.md) · [Описание решения](SOLUTION.md) · [Проверки](docs/TESTING.md) · [Решения по спорным случаям](docs/DECISIONS.md)

## Запуск

```
docker compose up -d
dotnet run --project WebApi
```

Приложение слушает `http://localhost:5080`, Swagger — `http://localhost:5080/swagger`,
проверка живости — `http://localhost:5080/health`. Миграции и начальные данные применяются
при старте.

Если Compose установлен как отдельная команда `docker-compose`, вместо первой команды
можно выполнить `make up`. Скрипт поддерживает оба варианта и ждёт готовности служб.

Занятия в начальных данных расставлены относительно момента первого запуска. Чтобы получить
свежий набор, пересоздайте базу:

```
docker compose down -v
docker compose up -d
```

## Миграции

```
dotnet tool restore
dotnet dotnet-ef migrations add <Name> --project DataAccessLayer --startup-project WebApi
```

Применяются при следующем запуске приложения.

## Тесты

```
dotnet test
```

По умолчанию Testcontainers запускает отдельные PostgreSQL и Redis и удаляет их после прогона.
Достаточно работающего Docker. Для проверки SIGTERM нужен Linux с утилитой `kill`.
Модульные тесты можно запустить без Docker командой `dotnet test --filter "TestCategory=Unit"`.
Подключение к уже запущенным службам описано в [инструкции для тестов](docs/TESTING.md#изоляция).

## Учётные данные

Пароль у всех пользователей — `Password123!`.

| Роль | Логины |
|---|---|
| `user` | `user001@club.test` … `user200@club.test` |
| `admin` | `admin001@club.test` … `admin005@club.test` |

Вход — `POST /auth/login` с телом `{ "email": "...", "password": "..." }`,
в ответе `accessToken`.
