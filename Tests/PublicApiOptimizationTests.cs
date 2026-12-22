using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Protocol;
using VrdoPdg.Model.Services;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Проверки выбора графиков после индексации UID и разбора календаря
    /// </summary>
    [TestFixture]
    public sealed class PublicApiOptimizationTests
    {
        /// <summary>
        /// UID тестового объекта API
        /// </summary>
        private const string Uid = "00000000-0000-0000-0000-000000000001";

        /// <summary>
        /// КП с именем, отличающимся от имени API
        /// </summary>
        private static readonly ControlPoint _point =
            new ControlPoint(1, 1, "КП теста",
                new[] { new ControlPointNode(564, true) }, 500);

        /// <summary>
        /// Переход суток использует календарь следующего дня
        /// </summary>
        /// <param name="text">Дата суток ПДГ</param>
        [TestCase("2026-12-04")]
        [TestCase("2026-12-31")]
        public void Read_Point24UsesNextCalendarDate(string text)
        {
            DateTime day = DateTime.Parse(text);
            DateTime next = day.AddDays(1);
            PublicApiSettings settings = Settings();
            settings.DayTypeOverrides[next.ToString("yyyy-MM-dd")] =
                "Выходной";
            var current = Rule(500, day.Year, day.Month, "Рабочий");
            var tomorrow = Rule(490, next.Year, next.Month, "Выходной");

            var bounds = Read(settings, day, false,
                Point(new[] { current, tomorrow }));

            Assert.That(bounds.Count, Is.EqualTo(24));
            Assert.That(bounds[22].LowerBound, Is.EqualTo(500));
            Assert.That(bounds[23].LowerBound, Is.EqualTo(490));
            Assert.That(bounds.All(item => item.ScheduleDate == day),
                Is.True);
        }

        /// <summary>
        /// Полуоткрытые ночной и дневной интервалы не пересекаются
        /// </summary>
        [Test]
        public void Read_OvernightIntervalKeepsExactBoundaries()
        {
            var night = Rule(490, start: "22:00:00", end: "06:00:00");
            var daytime = Rule(500, start: "06:00:00", end: "22:00:00");
            var bounds = Read(Settings(), new DateTime(2026, 12, 6), false,
                Point(new[] { night, daytime }));

            Assert.That(bounds[4].LowerBound, Is.EqualTo(490));
            Assert.That(bounds[5].LowerBound, Is.EqualTo(500));
            Assert.That(bounds[20].LowerBound, Is.EqualTo(500));
            Assert.That(bounds[21].LowerBound, Is.EqualTo(490));
            Assert.That(bounds[23].LowerBound, Is.EqualTo(490));
        }

        /// <summary>
        /// Неоднозначный UID не выбирается по первому совпадению
        /// </summary>
        [Test]
        public void Read_DuplicateUidRejectsAmbiguousPoint()
        {
            Assert.Throws<InvalidDataException>(() => Read(Settings(),
                new DateTime(2026, 12, 6), false,
                Point(new[] { Rule(500) }), Point(new[] { Rule(490) })));
        }

        /// <summary>
        /// Противоречащие диапазоны не образуют частичный график
        /// </summary>
        [Test]
        public void Read_ConflictingLimitsRejectsPoint()
        {
            Assert.Throws<InvalidDataException>(() => Read(Settings(),
                new DateTime(2026, 12, 6), false,
                Point(new[] { Rule(500), Rule(490) })));
        }

        /// <summary>
        /// Неприменимый старый набор не требует остальных полей
        /// </summary>
        [Test]
        public void Read_InactiveRuleDoesNotInvalidateCurrentGraph()
        {
            var old = new Dictionary<string, object?>
            {
                ["year"] = 2025, ["month"] = 12
            };
            var bounds = Read(Settings(), new DateTime(2026, 12, 6), false,
                Point(new[] { old, Rule(500) }));

            Assert.That(bounds.Count, Is.EqualTo(24));
            Assert.That(bounds.All(item => item.LowerBound == 500), Is.True);
        }

        /// <summary>
        /// Индекс имен сохраняет нормализацию пробелов и буквы ё
        /// </summary>
        [Test]
        public void Read_NameMappingNormalizesWhitespace()
        {
            PublicApiSettings settings = Settings();
            settings.RequireUidMapping = false;
            settings.ControlPointMap[_point.Name] = "КП  БЕРЁЗА";
            var bounds = Read(settings, new DateTime(2026, 12, 6), false,
                Point(new[] { Rule(500) }, name: " КП Береза "));

            Assert.That(bounds.Count, Is.EqualTo(24));
        }

        /// <summary>
        /// Пропуски API дополняются БД, затем классом напряжения
        /// </summary>
        [Test]
        public void Read_PartialGraphPreservesFallbackPriority()
        {
            DateTime day = new DateTime(2026, 12, 6);
            var api = Read(Settings(), day, true,
                Point(new[] { Rule(505, end: "06:00:00") }));
            var saved = new[] { new VoltageBounds(1, 6, 498, 520,
                day.AddDays(-1), day.AddDays(-1)) };
            var bounds = new VoltageScheduleFallback(
                new CalculationProtocol()).Merge(new[] { _point }, day,
                api, saved);

            Assert.That(bounds.Count, Is.EqualTo(24));
            Assert.That(bounds.Single(item => item.Hour == 5).LowerBound,
                Is.EqualTo(505));
            Assert.That(bounds.Single(item => item.Hour == 6),
                Is.SameAs(saved[0]));
            Assert.That(bounds.Single(item => item.Hour == 7).LowerBound,
                Is.EqualTo(500));
        }

        /// <summary>
        /// Отсутствие UID в настройках включает резерв БД и класса узла.
        /// Поиск по имени разрешается только явным отключением режима UID
        /// </summary>
        /// <param name="requireUid">Требовать UID в настройках</param>
        [TestCase(true)]
        [TestCase(false)]
        public void Read_MissingUidUsesConfiguredFallback(bool requireUid)
        {
            DateTime day = new DateTime(2026, 12, 6);
            var settings = new PublicApiSettings
            {
                RequireUidMapping = requireUid
            };
            var point = new ControlPoint(1, 1, "Барнаульская",
                new[] { new ControlPointNode(564, true) }, 500);
            var response = new
            {
                name = point.Name,
                uid = "49bbccbf-f177-43e8-aaeb-a2d0e2867b4f",
                limitSets = new[] { Rule(505) }
            };
            string json = JsonSerializer.Serialize(new
            {
                modelVersion = 9019,
                value = new[] { new { vcp = new[] { response } } }
            });
            var protocol = new CalculationProtocol();
            var api = new PublicApiScheduleReader(settings, protocol).Read(
                json, new[] { point }, day, allowMissing: true);
            var saved = new[] { new VoltageBounds(point.Id, 1, 498, 520,
                day.AddDays(-1), day.AddDays(-1)) };
            var bounds = new VoltageScheduleFallback(protocol).Merge(
                new[] { point }, day, api, saved);

            Assert.That(bounds.Count, Is.EqualTo(24));

            if (requireUid)
            {
                Assert.That(api, Is.Empty);
                Assert.That(bounds.Single(item => item.Hour == 1),
                    Is.SameAs(saved[0]));
                Assert.That(bounds.Single(item => item.Hour == 2).LowerBound,
                    Is.EqualTo(500));
                Assert.That(bounds.Single(item => item.Hour == 2).UpperBound,
                    Is.EqualTo(525));
            }
            else
            {
                Assert.That(api.Count, Is.EqualTo(24));
                Assert.That(bounds.All(item => item.LowerBound == 505),
                    Is.True);
            }
        }

        /// <summary>
        /// Создает привязку КП к UID тестового объекта
        /// </summary>
        /// <returns>Настройки выбора графиков</returns>
        private static PublicApiSettings Settings()
        {
            var settings = new PublicApiSettings();
            settings.ControlPointMap[_point.Name] = Uid;
            return settings;
        }

        /// <summary>
        /// Создает правило без преобразования календарных дат
        /// </summary>
        /// <param name="low">Нижняя граница</param>
        /// <param name="year">Год графика</param>
        /// <param name="month">Месяц графика</param>
        /// <param name="day">Тип дня</param>
        /// <param name="start">Начало интервала</param>
        /// <param name="end">Конец интервала</param>
        /// <returns>Набор ограничений API</returns>
        private static Dictionary<string, object?> Rule(double low,
            int year = 2026, int month = 12, string day = "Все дни",
            string start = "00:00:00", string end = "24:00:00")
        {
            return new Dictionary<string, object?>
            {
                ["year"] = year, ["month"] = month, ["dayType"] = day,
                ["uMin"] = low, ["uMax"] = 525,
                ["timeSpan"] = new { startTime = start, endTime = end }
            };
        }

        /// <summary>
        /// Создает объект ответа API
        /// </summary>
        /// <param name="rules">Наборы ограничений</param>
        /// <param name="name">Имя объекта API</param>
        /// <returns>Объект VoltageControlPoint</returns>
        private static object Point(object rules, string name = "Другой КП")
        {
            return new { uid = Uid, name, limitSets = rules };
        }

        /// <summary>
        /// Разбирает ответ без сетевого обращения
        /// </summary>
        /// <param name="settings">Настройки графиков</param>
        /// <param name="day">Дата ПДГ</param>
        /// <param name="allowMissing">Разрешение пропусков</param>
        /// <param name="points">Объекты API</param>
        /// <returns>Полученные почасовые границы</returns>
        private static IReadOnlyList<VoltageBounds> Read(
            PublicApiSettings settings, DateTime day, bool allowMissing,
            params object[] points)
        {
            string json = JsonSerializer.Serialize(new { modelVersion = 9019,
                value = new[] { new { vcp = points } } });

            return new PublicApiScheduleReader(settings,
                new CalculationProtocol()).Read(json, new[] { _point }, day,
                allowMissing);
        }
    }
}
