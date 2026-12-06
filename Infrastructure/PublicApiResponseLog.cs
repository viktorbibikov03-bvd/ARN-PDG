using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace VrdoPdg.Infrastructure
{
    /// <summary>
    /// Сохраняет полный ответ Lua в один UTF-8-лог без создания каталогов.
    /// Ответ авторизации и заголовки с токеном сюда не передаются.
    /// </summary>
    public sealed class PublicApiResponseLog
    {
        /// <summary>
        /// Настройки модели для заголовка диагностического файла.
        /// </summary>
        private readonly PublicApiSettings _settings;

        /// <summary>
        /// Создает запись в существующем каталоге программы или настроек.
        /// </summary>
        /// <param name="settings">
        /// Настройки модели и пути диагностического лога.
        /// </param>
        public PublicApiResponseLog(PublicApiSettings settings)
        {
            _settings = settings;
            if (string.IsNullOrWhiteSpace(settings.DiagnosticsLogPath))
            {
                throw new ArgumentException("Не задан путь к логу API.");
            }

            FullPath = Path.GetFullPath(Path.IsPathRooted(
                settings.DiagnosticsLogPath)
                    ? settings.DiagnosticsLogPath
                    : Path.Combine(AppContext.BaseDirectory,
                        settings.DiagnosticsLogPath));
        }

        /// <summary>
        /// Полный путь к единственному перезаписываемому файлу лога.
        /// </summary>
        public string FullPath { get; }

        /// <summary>
        /// Сохраняет весь JSON, включая поля, не используемые расчетом.
        /// Даже неожиданный ответ сохраняется для ручной проверки.
        /// </summary>
        /// <param name="response">
        /// Полное тело ответа execute-script после запроса Lua.
        /// </param>
        /// <returns>
        /// Число КП, число наборов, версия и наличие раздела графиков.
        /// </returns>
        public (int Points, int Limits, string Version, bool HasData)
            WriteResponse(string response)
        {
            string formatted = response;
            string version = "не указана";
            int pointCount = 0;
            int limitCount = 0;
            bool hasData = false;
            string? parseError = null;
            try
            {
                using JsonDocument document = JsonDocument.Parse(response);
                JsonElement root = document.RootElement;
                formatted = JsonSerializer.Serialize(root,
                    new JsonSerializerOptions
                    {
                        WriteIndented = true,
                        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
                    });
                if (root.ValueKind == JsonValueKind.Object)
                {
                    if (root.TryGetProperty("modelVersion", out var model))
                    {
                        version = model.ToString();
                    }

                    if (root.TryGetProperty("value", out var records))
                    {
                        foreach (JsonElement row in Items(records))
                        {
                            if (row.ValueKind != JsonValueKind.Object
                                || !row.TryGetProperty("vcp", out var points))
                            {
                                continue;
                            }

                            hasData |= points.ValueKind == JsonValueKind.Array
                                || points.ValueKind == JsonValueKind.Object;
                            foreach (JsonElement point in Items(points))
                            {
                                pointCount++;
                                if (point.ValueKind == JsonValueKind.Object
                                    && point.TryGetProperty("limitSets",
                                    out var sets))
                                {
                                    foreach (JsonElement unused in
                                        Items(sets))
                                    {
                                        limitCount++;
                                    }
                                }
                            }
                        }
                    }
                }
            }
            catch (JsonException exception)
            {
                parseError = exception.Message;
            }

            StringBuilder text = Header();
            text.AppendLine("Состояние: ответ execute-script получен.");
            text.AppendLine("Версия модели в ответе: " + version);
            text.AppendLine("КП в ответе: " + pointCount);
            text.AppendLine("Наборов ограничений: " + limitCount);
            if (!hasData)
            {
                text.AppendLine("Раздел графиков value/vcp не обнаружен.");
            }

            if (parseError != null)
            {
                text.AppendLine("Ответ не является JSON: " + parseError);
            }

            text.AppendLine();
            text.AppendLine("ПОЛНЫЙ ОТВЕТ PUBLIC API:");
            text.AppendLine(formatted);
            Write(text.ToString());
            return (pointCount, limitCount, version, hasData);
        }

        /// <summary>
        /// Заменяет прежний ответ описанием новой неуспешной попытки.
        /// Токены и тело ответа сервера авторизации не сохраняются.
        /// </summary>
        /// <param name="exception">
        /// Ошибка подключения или выполнения запроса Public API.
        /// </param>
        public void WriteFailure(Exception exception)
        {
            StringBuilder text = Header();
            text.AppendLine("Состояние: ответ execute-script не получен.");
            text.AppendLine("Ошибка: " + exception.Message);
            Write(text.ToString());
        }

        /// <summary>
        /// Формирует время выгрузки и параметры модели без учетных данных.
        /// </summary>
        /// <returns>
        /// Начало файла с явным указанием предварительного режима.
        /// </returns>
        private StringBuilder Header()
        {
            var text = new StringBuilder();
            text.AppendLine("ПРЕДВАРИТЕЛЬНАЯ ПРОВЕРКА PUBLIC API");
            text.AppendLine("Время: " + DateTimeOffset.Now.ToString("O"));
            text.AppendLine("Модель: " + _settings.ModelUid);
            text.AppendLine("Запрошенная версия: " + _settings.ModelVersion);
            text.AppendLine("Ответ не фильтруется по UID, дате и типу дня.");
            return text;
        }

        /// <summary>
        /// Записывает один файл в UTF-8 с BOM для просмотра в Windows.
        /// </summary>
        /// <param name="text">
        /// Полный текст текущей попытки, заменяющий предыдущую выгрузку.
        /// </param>
        private void Write(string text)
        {
            File.WriteAllText(FullPath, text, new UTF8Encoding(true));
        }

        /// <summary>
        /// Перечисляет элементы массива; пустая Lua-таблица {} дает ноль.
        /// </summary>
        /// <param name="value">
        /// Часть исходного ответа JSON.
        /// </param>
        /// <returns>
        /// Элементы массива без преобразования или отбора содержимого.
        /// </returns>
        private static IEnumerable<JsonElement> Items(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement item in value.EnumerateArray())
                {
                    yield return item;
                }
            }
        }
    }
}
