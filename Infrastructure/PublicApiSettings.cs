using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using System.Linq;

namespace VrdoPdg.Infrastructure
{
    /// <summary>
    /// Адреса Public API и правила выбора почасовых границ напряжения.
    /// Windows-аутентификация использует учетную запись процесса.
    /// </summary>
    public sealed class PublicApiSettings
    {
        /// <summary>
        /// Получать границы из API; false включает локальные настройки
        /// </summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// Адрес получения Bearer-токена через Windows Negotiate
        /// </summary>
        [SuppressMessage("Design", "CA1056",
            Justification = "Строка является частью формата " +
                "appsettings.json; адрес проверяется в " +
                "ValidateConnection.")]
        public string TokenUrl { get; set; } =
            "https://web-epok-ido.odusb.so:9443/auth/nego/token";

        /// <summary>
        /// Корневой адрес API моделей из примера подключения в отчете
        /// </summary>
        [SuppressMessage("Design", "CA1056",
            Justification = "Строка является частью формата " +
                "appsettings.json; адрес проверяется в " +
                "ValidateConnection.")]
        public string ModelsUrl { get; set; } =
            "https://web-epok-ido.odusb.so/api/public/object-models/v2.3/";

        /// <summary>
        /// Идентификатор объектной модели SCADA из отчета
        /// </summary>
        public string ModelUid { get; set; } =
            "20000f1d-0000-0000-c000-0000006d746c";

        /// <summary>
        /// actual или явно заданный номер версии объектной модели
        /// </summary>
        public string ModelVersion { get; set; } = "actual";

        /// <summary>
        /// Максимальное ожидание одного HTTP-запроса, секунд
        /// </summary>
        public int TimeoutSeconds { get; set; } = 60;

        /// <summary>
        /// Файл даты ПДГ, используемый штатным макросом актуализации
        /// </summary>
        public string ScheduleDateFile { get; set; } =
            @"D:\BarsMDP\Macro\Date\tDATE.txt";

        /// <summary>
        /// Формат даты в первой строке ScheduleDateFile
        /// </summary>
        public string ScheduleDateFormat { get; set; } = "ddMMyy";

        /// <summary>
        /// Явная дата yyyy-MM-dd; пусто означает чтение файла даты ПДГ
        /// </summary>
        public string ScheduleDate { get; set; } = string.Empty;

        /// <summary>
        /// Время точки МТ номер 1 в шкале времени мегаточки.
        /// Последующие точки отстают на один час, 24-я сменяет дату (00:00:00)
        /// </summary>
        public string FirstHourTime { get; set; } = "01:00:00";

        /// <summary>
        /// Тип дня для понедельника-пятницы
        /// </summary>
        public string WorkdayType { get; set; } = "Рабочий";

        /// <summary>
        /// Тип дня для субботы и воскресенья
        /// </summary>
        public string WeekendType { get; set; } = "Выходной";

        /// <summary>
        /// Типы дня, обозначающие график для любых дней недели.
        /// </summary>
        [SuppressMessage("Performance", "CA1819",
            Justification = "Свойство заменяется при десериализации " +
                "настроек; сохраняется формат JSON и " +
                "публичный контракт.")]
        public string[] AllDayTypes { get; set; } =
        [
            "Все дни",
            "Все",
            "Любой"
        ];

        /// <summary>
        /// Праздники и переносы: дата yyyy-MM-dd и точное имя типа дня API.
        /// </summary>
        [SuppressMessage("Usage", "CA2227",
            Justification = "Свойство заменяется при десериализации " +
                "настроек; сохраняется формат JSON и " +
                "публичный контракт.")]
        public Dictionary<string, string> DayTypeOverrides { get; set; } =
            [];

        /// <summary>
        /// Имя КП из БД и UID VoltageControlPoint из appsettings.json.
        /// </summary>
        [SuppressMessage("Usage", "CA2227",
            Justification = "Свойство заменяется при десериализации " +
                "настроек; сохраняется формат JSON и " +
                "публичный контракт.")]
        public Dictionary<string, string> ControlPointMap { get; set; } =
            [];

        /// <summary>
        /// Сопоставлять КП только по UID. Для неизвестных UID применяются
        /// последние границы БД, затем диапазон по классу узла МТ.
        /// </summary>
        public bool RequireUidMapping { get; set; } = true;

        /// <summary>
        /// Необязательное точное имя группы VCTimeZone для отбора графика.
        /// Это имя объекта API, а не идентификатор часового пояса ОС.
        /// </summary>
        public string TimeZoneName { get; set; } = string.Empty;

        /// <summary>
        /// Проверяет адреса и ограничения настроек перед первым запросом.
        /// </summary>
        public void Validate()
        {
            ValidateConnection();

            if (ControlPointMap == null || DayTypeOverrides == null ||
                AllDayTypes == null || string.IsNullOrWhiteSpace(WorkdayType)
                || string.IsNullOrWhiteSpace(WeekendType))
            {
                throw new ArgumentException(
                    "Не заполнены календарь или соответствие КП API.");
            }

            if (AllDayTypes.Any(string.IsNullOrWhiteSpace) ||
                ControlPointMap.Any(pair =>
                    string.IsNullOrWhiteSpace(pair.Key) ||
                    string.IsNullOrWhiteSpace(pair.Value)) ||
                DayTypeOverrides.Any(pair => !DateTime.TryParseExact(pair.Key,
                    "yyyy-MM-dd", CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out _) ||
                    string.IsNullOrWhiteSpace(pair.Value)))
            {
                throw new ArgumentException(
                    "Некорректны календарные исключения или привязки КП.");
            }
        }

        /// <summary>
        /// Проверяет адреса, модель, версию и таймаут подключения к API.
        /// </summary>
        public void ValidateConnection()
        {
            RequireHttps(TokenUrl);
            RequireHttps(ModelsUrl);

            if (!Guid.TryParse(ModelUid, out _) ||
                string.IsNullOrWhiteSpace(ModelVersion) ||
                TimeoutSeconds < 1 || TimeoutSeconds > 600)
            {
                throw new ArgumentException(
                    "Некорректны модель, версия или таймаут Public API.");
            }
        }

        /// <summary>
        /// Проверяет абсолютный HTTPS-адрес без встроенных учетных данных
        /// </summary>
        /// <param name="address">Адрес сервера из настроек приложения</param>
        private static void RequireHttps(string address)
        {
            if (!Uri.TryCreate(address, UriKind.Absolute, out Uri? uri)
                || uri.Scheme != Uri.UriSchemeHttps
                || !string.IsNullOrEmpty(uri.UserInfo))
            {
                throw new ArgumentException(
                    "В настройках Public API требуется HTTPS-адрес.");
            }
        }
    }
}
