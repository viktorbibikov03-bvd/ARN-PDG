using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Regime;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Проверки календаря, формата ответа API и однозначного сопоставления
    /// контрольных пунктов
    /// </summary>
    [TestFixture]
    public sealed class PublicApiScheduleEdgeTests
    {
        /// <summary>
        /// Стабильный UID контрольного пункта в тестовом ответе Public API
        /// </summary>
        private const string Uid = "00000000-0000-0000-0000-000000000001";

        /// <summary>
        /// Контрольный пункт, для которого выбираются
        /// границы из тестового ответа API
        /// </summary>
        private static readonly ControlPoint Point =
            new(1, 1, "КП",
                [new ControlPointNode(564, true)]);

        /// <summary>
        /// Проверяет отклонение некорректного календаря и
        /// недостоверного диапазона напряжения в ответе API
        /// </summary>
        /// <param name="property">Имя календарного поля или границы
        /// графика, изменяемого в JSON</param>
        /// <param name="json">JSON-представление значения,
        /// подставляемого в ответ API</param>
        [TestCase("year", "-1")]
        [TestCase("year", "10000")]
        [TestCase("year", "1.5")]
        [TestCase("year", "\"NaN\"")]
        [TestCase("month", "13")]
        [TestCase("uMin", "526")]
        [TestCase("uMin", "0")]
        [TestCase("uMin", "null")]
        [TestCase("uMax", "\"NaN\"")]
        public void Read_RejectsInvalidCalendarOrBounds(
            string property, string json)
        {
            JsonNode root = Document();
            Rule(root)[property] = JsonNode.Parse(json);
            Assert.Throws<InvalidDataException>(() => Read(root));
        }

        /// <summary>
        /// Проверяет отклонение неверной даты и периода, в котором
        /// начало следует после конца
        /// </summary>
        /// <param name="start">Начальная дата периода действия в ответе
        /// API либо null для открытого начала</param>
        [TestCase("short")]
        [TestCase("2026-99-99")]
        [TestCase("2026-12-19")]
        public void Read_RejectsInvalidOrReversedValidityPeriod(string start)
        {
            JsonNode root = Document();
            Rule(root)["timeSpan"]!["validityPeriod"] =
                new JsonObject
                {
                    ["startDate"] = start, ["endDate"] = "2026-12-18"
                };
            Assert.Throws<InvalidDataException>(() => Read(root));
        }

        /// <summary>
        /// Проверяет отбор расчетных часов по начальной и конечной датам
        /// действия ограничений
        /// </summary>
        /// <param name="start">Начальная дата периода действия в
        /// ответе API либо null для открытого начала</param>
        /// <param name="end">Конечная дата периода действия в ответе
        /// API либо null для открытого конца</param>
        /// <param name="count">Ожидаемое количество часов после отбора
        /// по периоду действия</param>
        [TestCase("2026-12-01", "2026-12-31", 24)]
        [TestCase("2026-12-18", "2026-12-31", 1)]
        [TestCase("2026-11-01", "2026-11-30", 0)]
        [TestCase(null, null, 24)]
        public void Read_ValidityPeriodFiltersHours(
            string? start, string? end, int count)
        {
            JsonNode root = Document();
            Rule(root)["timeSpan"]!["validityPeriod"] =
                new JsonObject
                {
                    ["startDate"] = start, ["endDate"] = end
                };
            Assert.That(Read(root, true).Count, Is.EqualTo(count));
        }

        /// <summary>
        /// Проверяет отказ при неверном времени интервала или
        /// невозможности получить полный почасовой график
        /// </summary>
        /// <param name="name">Имя поля времени, в которое подставляется
        /// неверное значение</param>
        /// <param name="value">Текстовое значение, подставляемое в
        /// проверяемое поле JSON</param>
        [TestCase("startTime", "24:00:00")]
        [TestCase("startTime", "wrong")]
        [TestCase("endTime", "25:00:00")]
        [TestCase("endTime", "01:00:01")]
        public void Read_RejectsInvalidTimesOrIncompleteHours(
            string name, string value)
        {
            JsonNode root = Document();
            Rule(root)["timeSpan"]![name] = value;
            Assert.Throws<InvalidDataException>(() => Read(root));
        }

        /// <summary>
        /// Проверяет чтение чисел в строковом представлении и
        /// допустимость отсутствующей версии модели
        /// </summary>
        [Test]
        public void Read_NumericStringsAndMissingVersionAreSupported()
        {
            JsonNode root = Document();
            root.AsObject().Remove("modelVersion");

            foreach (string field in new[] { "year", "month", "uMin", "uMax" })
            {
                Rule(root)[field] = Rule(root)[field]!.ToString();
            }

            Assert.That(Read(root), Has.Count.EqualTo(24));
        }

        /// <summary>
        /// Проверяет пустое представление массива Lua при разрешенном
        /// отсутствии графиков
        /// </summary>
        /// <param name="value">Текстовое значение, подставляемое в
        /// проверяемое поле JSON</param>
        [TestCase("{}")]
        public void Read_EmptyLuaArrayIsAccepted(string value)
        {
            JsonNode root = Document();
            root["value"]![0]!["vcp"] = JsonNode.Parse(value);
            Assert.That(Read(root, true), Is.Empty);
        }

        /// <summary>
        /// Проверяет отклонение значения, которое нельзя разобрать
        /// как массив записей Lua
        /// </summary>
        /// <param name="value">Текстовое значение, подставляемое в
        /// проверяемое поле JSON</param>
        [TestCase("1")] [TestCase("null")] [TestCase("{\"unexpected\":1}")]
        public void Read_RejectsInvalidLuaArray(string value)
        {
            JsonNode root = Document();
            root["value"] = JsonNode.Parse(value);
            Assert.Throws<InvalidDataException>(() => Read(root));
        }

        /// <summary>
        /// Проверяет время первой расчетной точки и запрет противоречивых
        /// привязок одного КП
        /// </summary>
        [Test]
        public void Read_FirstHourAndBindingsAreValidated()
        {
            var settings = Settings();
            settings.FirstHourTime = "24:00:00";

            Assert.Throws<InvalidDataException>(() =>
                Read(Document(), false, settings));
            settings.FirstHourTime = "01:00:00";

            settings.ControlPointMap[" КП "] =
                "00000000-0000-0000-0000-000000000002";

            Assert.Throws<InvalidDataException>(() =>
                Read(Document(), false, settings));
            settings.ControlPointMap.Clear();
            Assert.Throws<InvalidDataException>(() =>
                Read(Document(), false, settings));

            settings.ControlPointMap["КП"] = "not-a-uid";

            Assert.Throws<InvalidDataException>(() =>
            Read(Document(), false, settings));
        }

        /// <summary>
        /// Проверяет отбор по часовому поясу и типу дня с сохранением
        /// исходных границ напряжения
        /// </summary>
        [Test]
        public void Read_TimeZoneAndDayTypeFilterWithoutChangingLimits()
        {
            var settings = Settings();
            settings.TimeZoneName = "Сибирь";
            Assert.That(Read(Document(), true, settings), Is.Empty);
            JsonNode root = Document();
            Rule(root)["timeZoneName"] = "Сибирь";
            Assert.That(Read(root, true, settings), Has.Count.EqualTo(24));
            Rule(root)["dayType"] = "Неизвестный день";
            Assert.That(Read(root, true, settings), Is.Empty);
        }

        /// <summary>
        /// Проверяет обязательные параметры подключения, календарь и
        /// соответствия контрольных пунктов
        /// </summary>
        [Test]
        public void Settings_RejectsIncompleteConnectionAndCalendar()
        {
            foreach (var change in new Action<PublicApiSettings>[]
            {
                s => s.TokenUrl = "http://example.test",
                s => s.ModelsUrl = "https://user:password@example.test",
                s => s.ModelUid = "wrong", s => s.ModelVersion = " ",
                s => s.TimeoutSeconds = 0, s => s.TimeoutSeconds = 601,
                s => s.ControlPointMap = null!, s => s.DayTypeOverrides = null!,
                s => s.AllDayTypes = null!, s => s.WorkdayType = " ",
                s => s.WeekendType = " ", s => s.AllDayTypes = [""],
                s => s.ControlPointMap["КП"] = " ",
                s => s.DayTypeOverrides["wrong"] = "Все дни",
                s => s.DayTypeOverrides["2026-12-17"] = " "
            })
            {
                var settings = Settings();
                change(settings);
                Assert.Throws<ArgumentException>(settings.Validate);
            }
        }

        /// <summary>
        /// Проверяет независимость, сортировку и удаление дублей при
        /// замене наблюдаемых объектов
        /// </summary>
        [Test]
        public void ObservedObjects_ReplacesWithIndependentSortedLists()
        {
            var original = new ObservedObjects([1], [2]);
            var source = new ObservedObjects([4, 3, 4], [6, 5]);
            original.ReplaceWith(source);

            Assert.That(original.NodeNumbers, Is.EqualTo([3, 4]));
            Assert.That(original.ReactorNumbers, Is.EqualTo([5, 6]));
            Assert.That(original.NodeNumbers, Is.Not.SameAs(source.NodeNumbers));
            Assert.Throws<ArgumentNullException>(() =>
                original.ReplaceWith(null!));
        }

        /// <summary>
        /// Проверяет сопоставление по имени, если UID непригоден и
        /// строгая привязка по UID отключена
        /// </summary>
        /// <param name="uid">JSON-представление отсутствующего или
        /// некорректного UID</param>
        [TestCase("null")]
        [TestCase("123")]
        [TestCase("\"not-a-guid\"")]
        public void Read_OptionalUidCanUseExplicitNameMapping(string uid)
        {
            JsonNode root = Document();
            root["value"]![0]!["vcp"]![0]!["uid"] = JsonNode.Parse(uid);
            var settings = Settings();
            settings.ControlPointMap.Clear();
            settings.RequireUidMapping = false;
            Assert.That(Read(root, false, settings), Has.Count.EqualTo(24));
        }

        /// <summary>
        /// Проверяет календарные шаблоны с нулевым годом/месяцем и
        /// интервал полного дня
        /// </summary>
        [Test]
        public void Read_WildcardCalendarAndFullDayIntervalsAreSupported()
        {
            JsonNode root = Document();
            Rule(root)["year"] = 0;
            Rule(root)["month"] = 0;
            Rule(root)["timeSpan"]!["endTime"] = "00:00:00";
            Assert.That(Read(root), Has.Count.EqualTo(24));
        }

        /// <summary>
        /// Проверяет выбор рабочего или выходного дня по календарю
        /// без явного переноса
        /// </summary>
        /// <param name="date">Дата суток ПДГ, по которой определяется
        /// календарный тип дня</param>
        /// <param name="dayType">Ожидаемый тип календарного дня
        /// из настроек API</param>
        [TestCase("2026-12-19", "Выходной")]
        [TestCase("2026-12-20", "Выходной")]
        [TestCase("2026-12-21", "Рабочий")]
        public void Read_UsesCalendarWithoutOverride(
            string date, string dayType)
        {
            JsonNode root = Document();
            Rule(root)["dayType"] = dayType;
            var settings = Settings();
            var bounds = new PublicApiScheduleReader(settings,
                new CalculationProtocol()).Read(root.ToJsonString(),
                    [Point], DateTime.Parse(date), true);

            Assert.That(bounds.Take(23), Has.Count.EqualTo(23));
            Assert.That(bounds.Take(23).All(
                item => item.LowerBound == 500), Is.True);
        }

        /// <summary>
        /// Проверяет отказ получения полного графика, если настроенный
        /// UID отсутствует в ответе API
        /// </summary>
        [Test]
        public void Read_MissingUidInStrictModeReportsMissingBinding()
        {
            JsonNode root = Document();
            root["value"]![0]!["vcp"]![0]!["uid"] =
                "00000000-0000-0000-0000-000000000099";
            var error = Assert.Throws<InvalidDataException>(() => Read(root))!;

            Assert.That(error.Message, Does.Contain("не вернул полных графиков"));
        }

        /// <summary>
        /// Проверяет отклонение null в обязательном текстовом поле
        /// набора ограничений
        /// </summary>
        [Test]
        public void Read_RejectsNullRequiredText()
        {
            JsonNode root = Document();
            Rule(root)["dayType"] = null;
            Assert.Throws<InvalidDataException>(() => Read(root));
        }

        /// <summary>
        /// Проверяет открытый период действия при отсутствии его
        /// начальной и конечной дат
        /// </summary>
        [Test]
        public void Read_AbsentValidityEndpointsLeavePeriodOpen()
        {
            JsonNode root = Document();
            Rule(root)["timeSpan"]!["validityPeriod"] = new JsonObject();
            Assert.That(Read(root), Has.Count.EqualTo(24));
        }

        /// <summary>
        /// Проверяет запрет пустого названия КП в настройках сопоставления API
        /// </summary>
        [Test]
        public void Settings_RejectsBlankControlPointName()
        {
            var settings = Settings();
            settings.ControlPointMap[" "] = Uid;
            Assert.Throws<ArgumentException>(settings.Validate);
        }

        /// <summary>
        /// Создает корректные настройки сопоставления тестового КП
        /// с UID Public API
        /// </summary>
        /// <returns>Корректные настройки API с привязкой
        /// тестового КП по UID</returns>
        private static PublicApiSettings Settings() =>
            new()
            {
                ControlPointMap =
                    new Dictionary<string, string> { ["КП"] = Uid }
            };

        /// <summary>
        /// Создает минимальный корректный ответ Public API с
        /// суточным графиком тестового КП
        /// </summary>
        /// <returns>Изменяемое дерево корректного тестового ответа API</returns>
        private static JsonNode Document() => JsonNode.Parse("""
            {
                "modelVersion":"7",
                "value":[
                {
                    "vcp":[
                    {
                        "uid":"00000000-0000-0000-0000-000000000001",
                        "name":"КП",
                        "limitSets":[
                        {
                            "year":2026,
                            "month":12,
                            "dayType":"Все дни",
                            "uMin":500,
                            "uMax":525,
                            "timeSpan":
                            {
                                "startTime":"00:00:00",
                                "endTime":"24:00:00"
                            }
                        }]
                    }]
                }]
            }
            """)!;

        /// <summary>
        /// Возвращает изменяемый набор ограничений тестового ответа API
        /// </summary>
        /// <param name="root">Изменяемое дерево тестового
        /// ответа Public API</param>
        /// <returns>Изменяемый объект первого набора
        /// ограничений тестового КП</returns>
        private static JsonNode Rule(JsonNode root) =>
            root["value"]![0]!["vcp"]![0]!["limitSets"]![0]!;

        /// <summary>
        /// Разбирает тестовый ответ API для одного КП и выбранных суток ПДГ
        /// </summary>
        /// <param name="root">Изменяемое дерево тестового
        /// ответа Public API</param>
        /// <param name="missing">Разрешено ли возвращать неполный
        /// график вместо отказа</param>
        /// <param name="settings">Настройки API; null выбирает
        /// стандартную конфигурацию тестового КП</param>
        /// <returns>Почасовые границы, полученные
        /// разборщиком из тестового ответа API</returns>
        private static IReadOnlyList<VoltageBounds> Read(JsonNode root,
            bool missing = false, PublicApiSettings? settings = null) =>
                new PublicApiScheduleReader(settings ?? Settings(),
                    new CalculationProtocol()).Read(root.ToJsonString(),
                        [Point], new DateTime(2026, 12, 17), missing);
    }
}
