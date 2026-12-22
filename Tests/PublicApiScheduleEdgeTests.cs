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
    /// 
    /// </summary>
    [TestFixture]
    public sealed class PublicApiScheduleEdgeTests
    {
        /// <summary>
        /// 
        /// </summary>
        private const string Uid = "00000000-0000-0000-0000-000000000001";

        /// <summary>
        /// 
        /// </summary>
        private static readonly ControlPoint Point =
            new ControlPoint(1, 1, "КП",
                new[] { new ControlPointNode(564, true) });

        /// <summary>
        /// 
        /// </summary>
        /// <param name="property"></param>
        /// <param name="json"></param>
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
        /// 
        /// </summary>
        /// <param name="start"></param>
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
        /// 
        /// </summary>
        /// <param name="start"></param>
        /// <param name="end"></param>
        /// <param name="count"></param>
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
        /// 
        /// </summary>
        /// <param name="name"></param>
        /// <param name="value"></param>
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
        /// 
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
        /// 
        /// </summary>
        /// <param name="value"></param>
        [TestCase("{}")]
        public void Read_EmptyLuaArrayIsAccepted(string value)
        {
            JsonNode root = Document();
            root["value"]![0]!["vcp"] = JsonNode.Parse(value);
            Assert.That(Read(root, true), Is.Empty);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="value"></param>
        [TestCase("1")] [TestCase("null")] [TestCase("{\"unexpected\":1}")]
        public void Read_RejectsInvalidLuaArray(string value)
        {
            JsonNode root = Document();
            root["value"] = JsonNode.Parse(value);
            Assert.Throws<InvalidDataException>(() => Read(root));
        }

        /// <summary>
        /// 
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
        /// 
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
        /// 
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
                s => s.WeekendType = " ", s => s.AllDayTypes = new[] { "" },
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
        /// 
        /// </summary>
        [Test]
        public void ObservedObjects_ReplacesWithIndependentSortedLists()
        {
            var original = new ObservedObjects(new[] { 1 }, new[] { 2 });
            var source = new ObservedObjects(new[] { 4, 3, 4 }, new[] { 6, 5 });
            original.ReplaceWith(source);

            Assert.That(original.NodeNumbers, Is.EqualTo(new[] { 3, 4 }));
            Assert.That(original.ReactorNumbers, Is.EqualTo(new[] { 5, 6 }));
            Assert.That(original.NodeNumbers, Is.Not.SameAs(source.NodeNumbers));
            Assert.Throws<ArgumentNullException>(() =>
                original.ReplaceWith(null!));
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="uid"></param>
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
        /// 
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
        /// 
        /// </summary>
        /// <param name="date"></param>
        /// <param name="dayType"></param>
        [TestCase("2026-12-19", "Выходной")]
        [TestCase("2026-12-20", "Выходной")]
        [TestCase("2026-12-21", "Рабочий")]
        public void Read_UsesCalendarWithoutOverride(string date, string dayType)
        {
            JsonNode root = Document();
            Rule(root)["dayType"] = dayType;
            var settings = Settings();
            var bounds = new PublicApiScheduleReader(settings,
                new CalculationProtocol()).Read(root.ToJsonString(),
                    new[] { Point }, DateTime.Parse(date), true);

            Assert.That(bounds.Take(23), Has.Count.EqualTo(23));
            Assert.That(bounds.Take(23).All(
                item => item.LowerBound == 500), Is.True);
        }

        /// <summary>
        /// 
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
        /// 
        /// </summary>
        [Test]
        public void Read_RejectsNullRequiredText()
        {
            JsonNode root = Document();
            Rule(root)["dayType"] = null;
            Assert.Throws<InvalidDataException>(() => Read(root));
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void Read_AbsentValidityEndpointsLeavePeriodOpen()
        {
            JsonNode root = Document();
            Rule(root)["timeSpan"]!["validityPeriod"] = new JsonObject();
            Assert.That(Read(root), Has.Count.EqualTo(24));
        }

        /// <summary>
        /// 
        /// </summary>
        [Test]
        public void Settings_RejectsBlankControlPointName()
        {
            var settings = Settings();
            settings.ControlPointMap[" "] = Uid;
            Assert.Throws<ArgumentException>(settings.Validate);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <returns></returns>
        private static PublicApiSettings Settings() =>
            new PublicApiSettings
            {
                ControlPointMap =
                    new Dictionary<string, string> { ["КП"] = Uid }
            };

        /// <summary>
        /// 
        /// </summary>
        /// <returns></returns>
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
        /// 
        /// </summary>
        /// <param name="root"></param>
        /// <returns></returns>
        private static JsonNode Rule(JsonNode root) =>
            root["value"]![0]!["vcp"]![0]!["limitSets"]![0]!;

        /// <summary>
        /// 
        /// </summary>
        /// <param name="root"></param>
        /// <param name="missing"></param>
        /// <param name="settings"></param>
        /// <returns></returns>
        private static IReadOnlyList<VoltageBounds> Read(JsonNode root,
            bool missing = false, PublicApiSettings? settings = null) =>
                new PublicApiScheduleReader(settings ?? Settings(),
                    new CalculationProtocol()).Read(root.ToJsonString(),
                        new[] { Point }, new DateTime(2026, 12, 17), missing);
    }
}
