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
    /// по UID КП, календарю, периоду действия и времени расчетной точки
    /// </summary>
    /// <remarks>
    /// Создает разборщик ответа Public API
    /// </remarks>
    /// <param name="settings">Настройки соответствия КП и
    /// часов графикам API</param>
    /// <param name="protocol">Протокол загрузки данных</param>
    public sealed partial class PublicApiScheduleReader(
        PublicApiSettings settings, CalculationProtocol protocol)
    {
        /// <summary>
        /// Правила сопоставления объектов и выбора календарных графиков
        /// </summary>
        private readonly PublicApiSettings _settings = settings;

        /// <summary>
        /// Протокол предупреждений без файлов журналов
        /// </summary>
        private readonly CalculationProtocol _protocol = protocol;

        /// <summary>
        /// Фактическая версия модели из последнего корректного ответа
        /// </summary>
        public string? ModelVersion { get; private set; }

        /// <summary>
        /// Выбирает почасовые границы однозначно сопоставленных по UID КП.
        /// При allowMissing пропуски остаются для заполнения из БД
        /// </summary>
        /// <param name="json">Ответ execute-script с оболочкой
        /// modelVersion/value</param>
        /// <param name="controlPoints">Список контрольных пунктов </param>
        /// <param name="date">Дата суток ПДГ</param>
        /// <param name="allowMissing">Возврат имеющихся часов</param>
        /// <returns>Действующие границы с датой суток и
        /// временем получения</returns>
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
                ? model.ToString()
                : null;

            List<JsonElement> points = [.. Array(root.GetProperty("value"))
                .SelectMany(row => Array(row.GetProperty("vcp")))];

            ProtocolEntry group = _protocol.Add(ProtocolTag.Info,
                "Графики напряжения Public API",
                "Версия модели: " + ModelVersion);

            var byUid = new Dictionary<Guid, List<JsonElement>>();
            var byName = new Dictionary<string, List<JsonElement>>(
                StringComparer.OrdinalIgnoreCase);

            IndexPoints(points, byUid, byName);

            var bindings = _settings.ControlPointMap.GroupBy(pair =>
                Normalize(pair.Key), StringComparer.OrdinalIgnoreCase).
                    ToDictionary(items => items.Key, items => items.Select(
                        item => item.Value).Distinct().ToArray(),
                        StringComparer.OrdinalIgnoreCase);

            DateTime[] instants = [.. Enumerable.Range(0,
                RegimeSnapshot.HourCount).Select(index => date.Date.
                    Add(first).AddHours(index))];

            var result = new List<VoltageBounds>();
            DateTime receivedAt = DateTime.Now;
            ProtocolEntry? incompleteGroup = null;

            foreach (ControlPoint cp in controlPoints)
            {
                try
                {
                    JsonElement? point = FindPoint(
                        byUid, byName, bindings, cp.Name, allowMissing);

                    if (!point.HasValue)
                    {
                        continue;
                    }

                    result.AddRange(ReadPointBounds(point.Value, cp.Id,
                        instants, date, receivedAt, allowMissing));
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

            if (!allowMissing && controlPoints.Count > 0 &&
                result.Count == 0)
            {
                throw new InvalidDataException(
                    "Public API не вернул полных графиков выбранных КП. " +
                    "Проверьте соответствие КП, дату и тип дня.");
            }

            return result;
        }

        /// <summary>
        /// Строит индексы объектов API по UID и нормализованному имени
        /// </summary>
        private void IndexPoints(IEnumerable<JsonElement> points,
            Dictionary<Guid, List<JsonElement>> byUid,
            Dictionary<string, List<JsonElement>> byName)
        {
            foreach (JsonElement point in points)
            {
                if (point.TryGetProperty("uid", out JsonElement identifier) &&
                    identifier.ValueKind == JsonValueKind.String &&
                    Guid.TryParse(identifier.GetString(), out Guid uid))
                {
                    AddPoint(byUid, uid, point);
                }

                if (!_settings.RequireUidMapping &&
                    point.TryGetProperty("name", out JsonElement name) &&
                    name.ValueKind == JsonValueKind.String)
                {
                    AddPoint(byName, Normalize(name.GetString()!), point);
                }
            }

        }

        /// <summary>
        /// Выбирает границы одного КП; неполный результат
        /// при ошибке не публикуется
        /// </summary>
        private List<VoltageBounds> ReadPointBounds(JsonElement point,
            int controlPointId, DateTime[] instants, DateTime date,
            DateTime receivedAt, bool allowMissing)
        {
            JsonElement[] rules = [.. Array(point.GetProperty(
                "limitSets"))];
            var hourly = instants.Select(_ =>
                new List<(double Low, double High)>()).ToArray();

            foreach (JsonElement rule in rules)
            {
                int[] hours = GetHours(rule, instants);

                if (hours.Length == 0)
                {
                    continue;
                }

                var bounds = Bounds(rule);

                foreach (int index in hours)
                {
                    hourly[index].Add(bounds);
                }
            }

            var complete = new List<VoltageBounds>();

            for (int hour = 1; hour <= RegimeSnapshot.HourCount; hour++)
            {
                var limits = hourly[hour - 1].Distinct().ToArray();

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

                complete.Add(new VoltageBounds(controlPointId, hour,
                    limits[0].Low, limits[0].High, receivedAt,
                    date.Date));
            }

            return complete;
        }

        /// <summary>
        /// Добавляет объект в индекс, сохраняя неоднозначные ключи
        /// </summary>
        /// <typeparam name="TKey">Тип ключа индекса</typeparam>
        /// <param name="index">Объекты по ключам</param>
        /// <param name="key">UID или нормализованное имя</param>
        /// <param name="point">Объект API</param>
        private static void AddPoint<TKey>(
            Dictionary<TKey, List<JsonElement>> index, TKey key,
            JsonElement point) where TKey : notnull
        {
            if (!index.TryGetValue(key, out List<JsonElement>? matches))
            {
                matches = [];
                index.Add(key, matches);
            }

            matches.Add(point);
        }

        /// <summary>
        /// Находит единственный объект по UID или точному имени
        /// </summary>
        /// <param name="byUid">Индекс объектов по UID</param>
        /// <param name="byName">Индекс нормализованных имен</param>
        /// <param name="bindings">Привязки КП из настроек</param>
        /// <param name="name">Наименование КП</param>
        /// <param name="allowMissing">Разрешение пропусков</param>
        /// <returns>Объект API либо null при разрешенном пропуске</returns>
        private JsonElement? FindPoint(
            Dictionary<Guid, List<JsonElement>> byUid,
            Dictionary<string, List<JsonElement>> byName,
            Dictionary<string, string[]> bindings, string name,
            bool allowMissing)
        {
            bindings.TryGetValue(Normalize(name), out string[]? configured);
            configured ??= [];

            if (configured.Length > 1)
            {
                throw new InvalidDataException(
                    "В настройках несколько разных привязок этого КП.");
            }

            string? target = configured.SingleOrDefault();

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

            List<JsonElement>? matches;

            if (uid)
            {
                byUid.TryGetValue(wanted, out matches);
            }
            else
            {
                byName.TryGetValue(Normalize(target), out matches);
            }

            if (matches == null && allowMissing)
            {
                return null;
            }

            if (matches == null || matches.Count != 1)
            {
                throw new InvalidDataException(matches == null
                    ? "КП не найден. Заполните PublicApi.ControlPointMap."
                    : "Соответствие КП неоднозначно. Укажите его UID.");
            }

            return matches[0];
        }

        /// <summary>
        /// Разбирает календарь набора один раз и выбирает расчетные часы.
        /// Границы неактуального набора не считываются
        /// </summary>
        /// <param name="rule">Набор ограничений API</param>
        /// <param name="instants">Время расчетных точек</param>
        /// <returns>Индексы точек, попавших в интервал</returns>
        private int[] GetHours(JsonElement rule, DateTime[] instants)
        {
            int[] hours = GetCalendarHours(rule, instants);

            if (hours.Length == 0 || !string.IsNullOrWhiteSpace(
                _settings.TimeZoneName) && !Equal(Text(rule, "timeZoneName"),
                _settings.TimeZoneName))
            {
                return [];
            }

            JsonElement span = rule.GetProperty("timeSpan");

            hours = FilterValidityPeriod(span, hours, instants);
            if (hours.Length == 0)
            {
                return hours;
            }

            TimeSpan start = Clock(Text(span, "startTime"));
            TimeSpan end = Clock(Text(span, "endTime"));

            if (start >= TimeSpan.FromDays(1))
            {
                throw new InvalidDataException(
                    "Начало временного интервала не может быть 24:00.");
            }

            return [.. hours.Where(index => IsWithinTimeWindow(
                instants[index].TimeOfDay, start, end))];
        }

        /// <summary>
        /// Отбирает расчетные точки по году, месяцу и типу дня
        /// </summary>
        private int[] GetCalendarHours(JsonElement rule, DateTime[] instants)
        {
            int year = Integer(rule, "year");
            int month = Integer(rule, "month");

            if (year < 0 || year > 9999 || month < 0 || month > 12)
            {
                throw new InvalidDataException("Некорректны год или месяц.");
            }

            int[] hours = [.. Enumerable.Range(0, instants.Length).Where(index =>
                (year == 0 || year == instants[index].Year) &&
                (month == 0 || month == instants[index].Month))];

            if (hours.Length == 0)
            {
                return hours;
            }

            string day = Text(rule, "dayType");
            bool allDays = _settings.AllDayTypes.Any(
                value => Equal(value, day));
            hours = [.. hours.Where(index => allDays ||
                Equal(day, DayType(instants[index])))];

            return hours;
        }

        /// <summary>
        /// Отбирает точки по открытым или закрытым датам действия графика
        /// </summary>
        private static int[] FilterValidityPeriod(JsonElement span,
            int[] hours, DateTime[] instants)
        {
            if (span.TryGetProperty("validityPeriod", out var period) &&
                period.ValueKind == JsonValueKind.Object)
            {
                DateTime? startDate = Date(period, "startDate");
                DateTime? endDate = Date(period, "endDate");

                if (startDate > endDate)
                {
                    throw new InvalidDataException(
                        "Начало периода действия позже конца.");
                }

                hours = [.. hours.Where(index => !(instants[index].Date
                    < startDate || instants[index].Date > endDate))];

            }

            return hours;
        }

        /// <summary>
        /// Проверяет полуоткрытый дневной или ночной интервал
        /// </summary>
        private static bool IsWithinTimeWindow(TimeSpan time,
            TimeSpan start, TimeSpan end)
        {
            return start == end || (start < end
                ? time >= start && time < end
                : time >= start || time < end);
        }

        /// <summary>
        /// Возвращает тип дня с учетом явных праздников и переносов
        /// </summary>
        /// <param name="date">Дата конкретной расчетной точки</param>
        /// <returns>Имя типа дня из модели SCADA</returns>
        private string DayType(DateTime date)
        {
            string key = date.ToString("yyyy-MM-dd",
                CultureInfo.InvariantCulture);
            return _settings.DayTypeOverrides.TryGetValue(key, out string? day)
                ? day
                : date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday
                    ? _settings.WeekendType
                    : _settings.WorkdayType;
        }

        /// <summary>
        /// Читает физически допустимый диапазон напряжения, кВ
        /// </summary>
        /// <param name="rule">Действующий набор ограничений API</param>
        /// <returns>Нижняя и верхняя границы диапазона</returns>
        private static (double Low, double High) Bounds(JsonElement rule)
        {
            double low = Number(rule.GetProperty("uMin"));
            double high = Number(rule.GetProperty("uMax"));

            if (!double.IsFinite(low) || !double.IsFinite(high) ||
                low <= 0 || low > high)
            {
                throw new InvalidDataException(
                    "Некорректны значения uMin/uMax.");
            }
            return (low, high);
        }

        /// <summary>
        /// Читает массив Lua, включая пустую таблицу, представленную {}
        /// </summary>
        /// <param name="value">Массив JSON</param>
        /// <returns>Элементы массива</returns>
        private static JsonElement[] Array(JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Array)
            {
                return [.. value.EnumerateArray()];
            }

            if (value.ValueKind == JsonValueKind.Object &&
                !value.EnumerateObject().Any())
            {
                return [];
            }

            throw new InvalidDataException("API вернул неверный массив.");
        }

        /// <summary>
        /// Читает обязательное строковое поле JSON
        /// </summary>
        /// <param name="value">Объект JSON с нужным полем</param>
        /// <param name="name">Имя поля в ответе Lua</param>
        /// <returns>Значение строкового поля</returns>
        private static string Text(JsonElement value, string name)
        {
            return value.GetProperty(name).GetString()
                ?? throw new InvalidDataException("Пустое поле " + name);
        }

        /// <summary>
        /// Читает числовое значение, включая строковое представление API.
        /// </summary>
        /// <param name="value">Число JSON или строка с десятичной точкой</param>
        /// <returns>Значение числа без округления границ графика</returns>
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
        /// Читает обязательное целое календарное значение
        /// </summary>
        /// <param name="value">Набор ограничений JSON</param>
        /// <param name="name">Имя календарного поля year или month</param>
        /// <returns>Целое число ноль означает любое значение</returns>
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
        /// Читает календарную дату периода, не преобразуя ее часовой пояс
        /// </summary>
        /// <param name="value">Объект validityPeriod</param>
        /// <param name="name">Поле startDate или endDate</param>
        /// <returns>Дата, либо null для открытого конца периода</returns>
        private static DateTime? Date(JsonElement value, string name)
        {
            if (!value.TryGetProperty(name, out var item) ||
                item.ValueKind == JsonValueKind.Null)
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
        /// <param name="value">Текст времени из API или настроек приложения</param>
        /// <returns>Время в пределах от 00:00:00 до 24:00:00</returns>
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
                throw new InvalidDataException("Некорректное время " + value);
            }

            return time;
        }

        /// <summary>
        /// Сравнивает имена без учета регистра и повторных пробелов.
        /// Напряжение и обозначение шин из имени не удаляются.
        /// </summary>
        /// <param name="left">Имя из справочника приложения</param>
        /// <param name="right">Имя объекта или типа дня из API</param>
        /// <returns>Совпадение имен после нормализации
        /// пробелов и буквы ё</returns>
        private static bool Equal(string left, string right)
        {
            return string.Equals(Normalize(left), Normalize(right),
                StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Нормализует пробелы и букву ё для индексов и сравнения имен.
        /// </summary>
        /// <param name="value">Имя из API или настроек</param>
        /// <returns>Нормализованное имя</returns>
        private static string Normalize(string value)
        {
            return MyRegex().Replace(value.Trim(), " ").
                Replace('ё', 'е').Replace('Ё', 'Е');
        }

        /// <summary>
        /// Возвращает сгенерированное регулярное выражение для поиска
        /// последовательностей пробельных символов
        /// </summary>
        /// <returns>Регулярное выражение, сопоставляющее один или несколько
        /// пробельных символов подряд</returns>
        [GeneratedRegex(@"\s+")]
        private static partial Regex MyRegex();
    }
}
