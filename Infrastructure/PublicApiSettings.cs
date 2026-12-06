using System;
using System.Collections.Generic;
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
        /// Получать границы из API; false включает локальные настройки.
        /// </summary>
        public bool Enabled { get; set; } = true;

        /// <summary>
        /// Предварительная проверка API: полный ответ сохраняется в лог,
        /// привязка КП не проверяется и расчет ВРДО недоступен.
        /// </summary>
        public bool DiagnosticsOnly { get; set; }

        /// <summary>
        /// Путь к логу полного ответа; относительный путь отсчитывается
        /// от каталога программы. Каталог должен уже существовать.
        /// </summary>
        public string DiagnosticsLogPath { get; set; } =
            "PublicApi_voltage_limits.log";

        /// <summary>
        /// Адрес получения Bearer-токена через Windows Negotiate.
        /// </summary>
        public string TokenUrl { get; set; } =
            "https://web-epok-ido.odusb.so:9443/auth/nego/token";

        /// <summary>
        /// Корневой адрес API моделей из примера подключения в отчете.
        /// </summary>
        public string ModelsUrl { get; set; } =
            "https://web-epok-ido.odusb.so/api/public/object-models/v2.3/";

        /// <summary>
        /// Идентификатор объектной модели SCADA из отчета.
        /// </summary>
        public string ModelUid { get; set; } =
            "20000f1d-0000-0000-c000-0000006d746c";

        /// <summary>
        /// actual или явно заданный номер версии объектной модели.
        /// </summary>
        public string ModelVersion { get; set; } = "actual";

        /// <summary>
        /// Максимальное ожидание одного HTTP-запроса, секунд.
        /// </summary>
        public int TimeoutSeconds { get; set; } = 60;

        /// <summary>
        /// Файл даты ПДГ, используемый штатным макросом актуализации.
        /// </summary>
        public string ScheduleDateFile { get; set; } =
            @"D:\BarsMDP\Macro\Date\tDATE.txt";

        /// <summary>
        /// Формат даты в первой строке ScheduleDateFile.
        /// </summary>
        public string ScheduleDateFormat { get; set; } = "ddMMyy";

        /// <summary>
        /// Явная дата yyyy-MM-dd; пусто означает чтение файла даты ПДГ.
        /// </summary>
        public string ScheduleDate { get; set; } = string.Empty;

        /// <summary>
        /// Время точки МТ номер 1 в шкале времени мегаточки.
        /// Последующие точки отстоят на один час; 24-я может сменить дату.
        /// </summary>
        public string FirstHourTime { get; set; } = "01:00:00";

        /// <summary>
        /// Сдвиг времени МТ к времени графиков API, часов.
        /// Например, из UTC+7 в UTC+3: -4; при одинаковой шкале: 0.
        /// </summary>
        public double GraphTimeOffsetHours { get; set; }

        /// <summary>
        /// Тип дня для понедельника-пятницы, если нет явного исключения.
        /// </summary>
        public string WorkdayType { get; set; } = "Рабочий";

        /// <summary>
        /// Тип дня для субботы и воскресенья, если нет исключения.
        /// </summary>
        public string WeekendType { get; set; } = "Выходной";

        /// <summary>
        /// Типы дня, обозначающие график для любых дней недели.
        /// </summary>
        public string[] AllDayTypes { get; set; } =
            new[] { "Все дни", "Все", "Любой" };

        /// <summary>
        /// Праздники и переносы: дата yyyy-MM-dd и точное имя типа дня API.
        /// </summary>
        public Dictionary<string, string> DayTypeOverrides { get; set; } =
            new Dictionary<string, string>();

        /// <summary>
        /// Имя КП из БД и UID VoltageControlPoint; имеет приоритет над
        /// соответствиями из Excel, включенными в сборку. Точное имя API
        /// вместо UID допускается только при RequireUidMapping=false.
        /// </summary>
        public Dictionary<string, string> ControlPointMap { get; set; } =
            new Dictionary<string, string>();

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
            if (!double.IsFinite(GraphTimeOffsetHours)
                || Math.Abs(GraphTimeOffsetHours) > 24)
            {
                throw new ArgumentException(
                    "Некорректен сдвиг времени графиков Public API.");
            }

            if (ControlPointMap == null || DayTypeOverrides == null
                || AllDayTypes == null
                || string.IsNullOrWhiteSpace(WorkdayType)
                || string.IsNullOrWhiteSpace(WeekendType))
            {
                throw new ArgumentException(
                    "Не заполнены календарь или соответствие КП API.");
            }

            if (AllDayTypes.Any(string.IsNullOrWhiteSpace)
                || ControlPointMap.Any(pair =>
                string.IsNullOrWhiteSpace(pair.Key)
                || string.IsNullOrWhiteSpace(pair.Value))
                || DayTypeOverrides.Any(pair =>
                !DateTime.TryParseExact(pair.Key, "yyyy-MM-dd",
                CultureInfo.InvariantCulture, DateTimeStyles.None, out _)
                || string.IsNullOrWhiteSpace(pair.Value)))
            {
                throw new ArgumentException(
                    "Некорректны календарные исключения или привязки КП.");
            }
        }

        /// <summary>
        /// Проверяет только подключение, не требуя привязок КП и календаря
        /// для предварительного получения полного ответа API.
        /// </summary>
        public void ValidateConnection()
        {
            RequireHttps(TokenUrl);
            RequireHttps(ModelsUrl);
            if (!Guid.TryParse(ModelUid, out _)
                || string.IsNullOrWhiteSpace(ModelVersion)
                || TimeoutSeconds < 1 || TimeoutSeconds > 600)
            {
                throw new ArgumentException(
                    "Некорректны модель, версия или таймаут Public API.");
            }
        }

        /// <summary>
        /// Проверяет абсолютный HTTPS-адрес без встроенных учетных данных.
        /// </summary>
        /// <param name="address">
        /// Адрес сервера из настроек приложения.
        /// </param>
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
