using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;

using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;

namespace VrdoPdg.Infrastructure
{
    /// <summary>
    /// Разбирает ответ Lua и выбирает однозначные действующие границы
    /// по UID КП, календарю, периоду действия и времени расчетной точки.
    /// </summary>
    public sealed class PublicApiScheduleReader
    {
        /// <summary>
        /// Правила сопоставления объектов и выбора календарных графиков.
        /// </summary>
        private readonly PublicApiSettings _settings;

        /// <summary>
        /// Протокол предупреждений без файлов журналов.
        /// </summary>
        private readonly CalculationProtocol _protocol;

        /// <summary>
        /// Создает разборщик ответа Public API.
        /// </summary>
        /// <param name="settings">
        /// Настройки соответствия КП и часов графикам API.
        /// </param>
        /// <param name="protocol">
        /// Протокол загрузки данных.
        /// </param>
        public PublicApiScheduleReader(PublicApiSettings settings,
            CalculationProtocol protocol)
        {
            _settings = settings;
            _protocol = protocol;
        }

        /// <summary>
        /// Фактическая версия модели из последнего корректного ответа.
        /// </summary>
        public string? ModelVersion { get; private set; }

        /// <summary>
        /// Выбирает почасовые границы однозначно сопоставленных по UID КП.
        /// При allowMissing пропуски остаются для заполнения из БД/МТ.
        /// Противоречивые графики не используются как данные API.
        /// </summary>
        /// <param name="json">
        /// Ответ execute-script с оболочкой modelVersion/value.
        /// </param>
        /// <param name="controlPoints">
        /// Справочник контрольных пунктов приложения.
        /// </param>
        /// <param name="date">
        /// Дата суток ПДГ; не заменяется текущей датой компьютера.
        /// </param>
        /// <param name="allowMissing">
        /// Вернуть имеющиеся часы; пропуски заполнит сервис резерва БД/МТ.
        /// </param>
        /// <returns>
        /// Действующие границы с датой суток и временем получения.
        /// При allowMissing результат может содержать не все часы КП.
        /// </returns>
        public IReadOnlyList<VoltageBounds> Read(string json,
            IReadOnlyList<ControlPoint> controlPoints, DateTime date,
            bool allowMissing = false)
        {
            ArgumentNullException.ThrowIfNull(controlPoints);
            _settings.Validate();
            TimeSpan first = Clock(_settings.FirstHourTime);
            if (first >= TimeSpan.FromDays(1))
            {
                throw new InvalidDataException(
                    "Время первой точки должно быть меньше 24:00.");
            }

            using JsonDocument document = JsonDocument.Parse(json);
            JsonElement root = document.RootElement;
            ModelVersion = root.TryGetProperty("modelVersion", out var model)
                ? model.ToString() : null;
            List<JsonElement> points = Array(root.GetProperty("value"))
                .SelectMany(row => Array(row.GetProperty("vcp"))).ToList();
            ProtocolEntry group = _protocol.Add(ProtocolTag.Info,
                "Графики напряжения Public API",
                "Версия модели: " + ModelVersion
                + "; КП в ответе: " + points.Count);
            var result = new List<VoltageBounds>();
            DateTime receivedAt = DateTime.Now;
            ProtocolEntry? incompleteGroup = null;
            foreach (ControlPoint cp in controlPoints)
            {
                try
                {
                    JsonElement? point = FindPoint(points, cp.Name,
                        allowMissing);
                    if (!point.HasValue)
                    {
                        continue;
                    }

                    JsonElement[] rules = Array(point.Value.GetProperty(
                        "limitSets")).ToArray();
                    var complete = new List<VoltageBounds>();
                    for (int hour = 1; hour <= RegimeSnapshot.HourCount;
                        hour++)
                    {
                        DateTime instant = date.Date.Add(first)
                            .AddHours(hour - 1
                            + _settings.GraphTimeOffsetHours);
                        var limits = rules.Where(rule => Matches(rule,
                            instant)).Select(Bounds).Distinct().ToArray();
                        if (limits.Length == 0 && allowMissing)
                        {
                            continue;
                        }

                        if (limits.Length != 1)
                        {
                            throw new InvalidDataException("Час " + hour
                                + ": " + (limits.Length == 0
                                ? "нет действующих границ"
                                : "несколько разных диапазонов"));
                        }

                        complete.Add(new VoltageBounds(cp.Id, hour,
                            limits[0].Low, limits[0].High, receivedAt,
                            date.Date));
                    }

                    result.AddRange(complete);
                }
                catch (Exception exception) when (exception is
                    InvalidDataException or KeyNotFoundException
                    or InvalidOperationException or FormatException)
                {
                    _protocol.AddGrouped(ref incompleteGroup,
                        ProtocolTag.Warning,
                        "КП не получил полный график из Public API",
                        cp.Name, exception.Message, group);
                }
            }

            if (!allowMissing && controlPoints.Count > 0
                && result.Count == 0)
            {
                throw new InvalidDataException(
                    "Public API не вернул полных графиков выбранных КП. "
                    + "Проверьте соответствие КП, дату и тип дня.");
            }

            return result;
        }

        /// <summary>
        /// Находит КП по UID из настроек или подтвержденного справочника.
        /// Поиск по имени разрешается только при RequireUidMapping=false.
        /// </summary>
        /// <param name="points">
        /// Объекты VoltageControlPoint, полученные из API.
        /// </param>
        /// <param name="name">
        /// Наименование контрольного пункта в базе приложения.
        /// </param>
        /// <param name="allowMissing">
        /// Разрешить отсутствие UID для последующего заполнения из БД/МТ.
        /// </param>
        /// <returns>
        /// Единственный подходящий объект API или null при отсутствии.
        /// </returns>
        private JsonElement? FindPoint(List<JsonElement> points, string name,
            bool allowMissing)
        {
            string[] configured = _settings.ControlPointMap.Where(pair =>
                Equal(pair.Key, name)).Select(pair => pair.Value)
                .Distinct().ToArray();
            if (configured.Length > 1)
            {
                throw new InvalidDataException(
                    "В настройках несколько разных привязок этого КП.");
            }

            string? target = configured.SingleOrDefault()
                ?? (_settings.RequireUidMapping
                ? VoltageControlPointBindings.GetUid(name) : null);
            if (target == null && _settings.RequireUidMapping)
            {
                if (allowMissing)
                {
                    return null;
                }

                throw new InvalidDataException("Не задан UID КП.");
            }

            target ??= name;
            bool uid = Guid.TryParse(target, out Guid wanted);
            if (_settings.RequireUidMapping && !uid)
            {
                throw new InvalidDataException(
                    "В соответствии КП требуется UID объекта API.");
            }

            JsonElement[] matches = points.Where(point => uid
                ? Guid.TryParse(Text(point, "uid"), out Guid actual)
                    && actual == wanted
                : Equal(Text(point, "name"), target)).ToArray();
            if (matches.Length == 0 && allowMissing)
            {
                return null;
            }

            if (matches.Length != 1)
            {
                throw new InvalidDataException(matches.Length == 0
                    ? "КП не найден. Заполните PublicApi.ControlPointMap."
                    : "Соответствие КП неоднозначно. Укажите его UID.");
            }

            return matches[0];
        }

        /// <summary>
        /// Проверяет год, месяц, тип дня, даты и время действия границ.
        /// </summary>
        /// <param name="rule">
        /// Набор ограничений VCLimitSet из ответа API.
        /// </param>
        /// <param name="instant">
        /// Момент расчетной точки в шкале времени графиков API.
        /// </param>
        /// <returns>
        /// Ограничение действует в данной точке суток.
        /// </returns>
        private bool Matches(JsonElement rule, DateTime instant)
        {
            int year = Integer(rule, "year");
            int month = Integer(rule, "month");
            if (year < 0 || year > 9999 || month < 0 || month > 12)
            {
                throw new InvalidDataException("Некорректны год или месяц.");
            }

            if ((year != 0 && year != instant.Year)
                || (month != 0 && month != instant.Month))
            {
                return false;
            }

            string day = Text(rule, "dayType");
            if (!Equal(day, DayType(instant))
                && !_settings.AllDayTypes.Any(value => Equal(value, day)))
            {
                return false;
            }

            if (!string.IsNullOrWhiteSpace(_settings.TimeZoneName)
                && !Equal(Text(rule, "timeZoneName"),
                _settings.TimeZoneName))
            {
                return false;
            }

            JsonElement span = rule.GetProperty("timeSpan");
            if (span.TryGetProperty("validityPeriod", out var period)
                && period.ValueKind == JsonValueKind.Object)
            {
                DateTime? startDate = Date(period, "startDate");
                DateTime? endDate = Date(period, "endDate");
                if (startDate > endDate)
                {
                    throw new InvalidDataException(
                        "Начало периода действия позже конца.");
                }

                if (instant.Date < startDate || instant.Date > endDate)
                {
                    return false;
                }
            }

            TimeSpan start = Clock(Text(span, "startTime"));
            TimeSpan end = Clock(Text(span, "endTime"));
            if (start >= TimeSpan.FromDays(1))
            {
                throw new InvalidDataException(
                    "Начало временного интервала не может быть 24:00.");
            }

            TimeSpan time = instant.TimeOfDay;
            return start == end || (start < end
                ? time >= start && time < end
                : time >= start || time < end);
        }

        /// <summary>
        /// Возвращает тип дня с учетом явных праздников и переносов.
        /// </summary>
        /// <param name="date">
        /// Дата конкретной расчетной точки.
        /// </param>
        /// <returns>
        /// Имя типа дня из модели SCADA.
        /// </returns>
        private string DayType(DateTime date)
        {
            string key = date.ToString("yyyy-MM-dd",
                CultureInfo.InvariantCulture);
            return _settings.DayTypeOverrides.TryGetValue(key,
                out string? day) ? day
                : date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday
                ? _settings.WeekendType : _settings.WorkdayType;
        }

        /// <summary>
        /// Читает физически допустимый диапазон напряжения, кВ.
        /// </summary>
        /// <param name="rule">
        /// Действующий набор ограничений API.
        /// </param>
        /// <returns>
        /// Нижняя и верхняя границы диапазона.
        /// </returns>
        private static (double Low, double High) Bounds(JsonElement rule)
        {
            double low = Number(rule.GetProperty("uMin"));
            double high = Number(rule.GetProperty("uMax"));
            if (!double.IsFinite(low) || !double.IsFinite(high)
                || low <= 0 || low > high)
            {
                throw new InvalidDataException(
                    "Некорректны значения uMin/uMax.");
            }

            return (low, high);
        }

        /// <summary>
        /// Читает массив Lua, включая пустую таблицу, представленную {}.
        /// </summary>
        /// <param name="value">
        /// Массив JSON или пустой объект JSON от Lua.
        /// </param>
        /// <returns>
        /// Элементы массива; для пустой таблицы пустая последовательность.
        /// </returns>
        private static IEnumerable<JsonElement> Array(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Array)
            {
                return value.EnumerateArray().ToArray();
            }

            if (value.ValueKind == JsonValueKind.Object
                && !value.EnumerateObject().Any())
            {
                return System.Array.Empty<JsonElement>();
            }

            throw new InvalidDataException("API вернул неверный массив.");
        }

        /// <summary>
        /// Читает обязательное строковое поле JSON.
        /// </summary>
        /// <param name="value">
        /// Объект JSON с нужным полем.
        /// </param>
        /// <param name="name">
        /// Имя поля в ответе Lua.
        /// </param>
        /// <returns>
        /// Значение строкового поля.
        /// </returns>
        private static string Text(JsonElement value, string name)
        {
            return value.GetProperty(name).GetString()
                ?? throw new InvalidDataException("Пустое поле " + name);
        }

        /// <summary>
        /// Читает числовое значение, включая строковое представление API.
        /// </summary>
        /// <param name="value">
        /// Число JSON или строка с десятичной точкой.
        /// </param>
        /// <returns>
        /// Значение числа без округления границ графика.
        /// </returns>
        private static double Number(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Number
                && value.TryGetDouble(out double number))
            {
                return number;
            }

            if (value.ValueKind == JsonValueKind.String
                && double.TryParse(value.GetString(), NumberStyles.Float,
                CultureInfo.InvariantCulture, out number))
            {
                return number;
            }

            throw new InvalidDataException(
                "API вернул нечисловое значение границ или календаря.");
        }

        /// <summary>
        /// Читает обязательное целое календарное значение.
        /// </summary>
        /// <param name="value">
        /// Набор ограничений JSON.
        /// </param>
        /// <param name="name">
        /// Имя календарного поля year или month.
        /// </param>
        /// <returns>
        /// Целое число; явный ноль означает любое значение.
        /// </returns>
        private static int Integer(JsonElement value, string name)
        {
            double number = Number(value.GetProperty(name));
            if (!double.IsFinite(number) || number != Math.Truncate(number)
                || number < int.MinValue || number > int.MaxValue)
            {
                throw new InvalidDataException("Некорректное поле " + name);
            }

            return (int)number;
        }

        /// <summary>
        /// Читает календарную дату периода, не преобразуя ее часовой пояс.
        /// </summary>
        /// <param name="value">
        /// Объект validityPeriod.
        /// </param>
        /// <param name="name">
        /// Поле startDate или endDate.
        /// </param>
        /// <returns>
        /// Дата включительно либо null для открытого конца периода.
        /// </returns>
        private static DateTime? Date(JsonElement value, string name)
        {
            if (!value.TryGetProperty(name, out var item)
                || item.ValueKind == JsonValueKind.Null)
            {
                return null;
            }

            string text = item.GetString() ?? string.Empty;
            if (text.Length < 10 || !DateTime.TryParseExact(text[..10],
                "yyyy-MM-dd", CultureInfo.InvariantCulture,
                DateTimeStyles.None, out DateTime date))
            {
                throw new InvalidDataException(
                    "Некорректная дата периода " + name);
            }

            return date.Date;
        }

        /// <summary>
        /// Разбирает время суток, включая конец дня 24:00:00.
        /// </summary>
        /// <param name="value">
        /// Текст времени из API или настроек приложения.
        /// </param>
        /// <returns>
        /// Время в пределах от 00:00:00 до 24:00:00.
        /// </returns>
        private static TimeSpan Clock(string value)
        {
            if (value is "24:00" or "24:00:00")
            {
                return TimeSpan.FromDays(1);
            }

            if (!TimeSpan.TryParse(value, CultureInfo.InvariantCulture,
                out TimeSpan time) || time < TimeSpan.Zero
                || time > TimeSpan.FromDays(1))
            {
                throw new InvalidDataException("Некорректное время "
                    + value);
            }

            return time;
        }

        /// <summary>
        /// Сравнивает имена без учета регистра и повторных пробелов.
        /// Напряжение и обозначение шин из имени не удаляются.
        /// </summary>
        /// <param name="left">
        /// Имя из справочника приложения или настройки.
        /// </param>
        /// <param name="right">
        /// Имя объекта или типа дня из API.
        /// </param>
        /// <returns>
        /// Имена совпадают после нормализации пробелов и буквы ё.
        /// </returns>
        private static bool Equal(string left, string right)
        {
            string Normalize(string value) => Regex.Replace(value.Trim(),
                @"\s+", " ").Replace('ё', 'е').Replace('Ё', 'Е');
            return string.Equals(Normalize(left), Normalize(right),
                StringComparison.OrdinalIgnoreCase);
        }
    }
}
