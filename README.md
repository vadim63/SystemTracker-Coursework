# SystemTracker

Курсовая работа по СУБД. Приложение для Windows показывает загрузку процессора, памяти, дисков и сети, сохраняет историю измерений и помогает вести учёт оборудования, обслуживания и инцидентов.

## Запуск

Понадобятся Windows, .NET 7 SDK и PostgreSQL 16. Выполните команды в PowerShell из корня репозитория.

1. Создайте базу и загрузите демонстрационные данные. По запросу введите пароль пользователя postgres.

   ```powershell
   & "C:\Program Files\PostgreSQL\16\bin\psql.exe" -X -U postgres -d postgres -f .\db\install.sql
   ```

   Установщик создаёт базу `systracker` и запускает 37 проверок. Если база уже существует, установка остановится. Не запускайте `01_schema.sql` отдельно на рабочей базе — он удаляет схему `tracker`.

   При создании ролей PostgreSQL введите и подтвердите отдельные пароли для `tracker_app` и `tracker_dba`. Для уже существующих ролей пароли сохраняются.

2. Создайте локальный файл настроек.

   ```powershell
   if (!(Test-Path .\SystemTracker\appsettings.json)) {
       Copy-Item .\SystemTracker\appsettings.example.json .\SystemTracker\appsettings.json
   }
   notepad .\SystemTracker\appsettings.json
   ```

3. В поле `Database.Password` замените `YOUR_PASSWORD` на пароль роли `tracker_app` и сохраните файл. Локальный `appsettings.json` исключён из Git. Оставьте заглушку в шаблоне.

   По умолчанию приложение подключается к `localhost:5432` под ролью `tracker_app`. Другие параметры подключения можно указать в `SystemTracker/appsettings.json`.

4. Запустите приложение.

   ```powershell
   dotnet run --project .\SystemTracker\SystemTracker.csproj
   ```

## Тестовые пользователи

| Роль в приложении | Логин |
| --- | --- |
| Системный администратор | sysadmin |
| Администратор БД | dba |

Эти учётные записи нужны только для входа в демонстрационное приложение. Для ролей PostgreSQL выберите другие пароли.

## Данные

Для компьютера `WS-DEV-01` при установке создаётся история за 31 день. Снимки формируются каждые 15 минут, сведения о процессах и соединениях — каждый час. В базе также есть примеры оповещений, инцидентов и работ по обслуживанию.

В папке [db](db) находятся SQL-скрипты. Порядок установки задан в [install.sql](db/install.sql), примеры запросов собраны в [05_queries.sql](db/05_queries.sql).
