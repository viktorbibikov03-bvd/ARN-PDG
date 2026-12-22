using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model.Entities;
using VrdoPdg.Model.Regime;
using VrdoPdg.Model.Services;
using VrdoPdg.Tests.Fakes;
using VrdoPdg.View;
using VrdoPdg.View.Layout;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Совместимость JSON и независимость источников без классов-оберток.
    /// </summary>
    [TestFixture]
    public sealed class LayoutWrapperRemovalTests
    {
        /// <summary>Прежний формат с двумя отдельными блоками.</summary>
        private const string LayoutJson = """
            {
              "lowerVoltageBound": 500,
              "upperVoltageBound": 525,
              "powerSystems": [
                {
                  "name": "ОЭС Сибири",
                  "blocks": [
                    {
                      "note": "сохранить",
                      "controlPoints": [
                        {
                          "name": "Барнаульская",
                          "groups": [
                            {
                              "caption": "U сш",
                              "columns": [
                                { "kind": "BusVoltage", "number": 564 }
                              ]
                            },
                            {
                              "caption": "СКРМ",
                              "columns": [
                                { "kind": "Reactor", "number": 9 }
                              ]
                            }
                          ]
                        }
                      ]
                    },
                    {
                      "controlPoints": [
                        {
                          "name": "КП 220 кВ",
                          "lowerVoltageBound": 220,
                          "upperVoltageBound": 252,
                          "groups": [
                            {
                              "caption": "U сш",
                              "columns": [
                                { "kind": "BusVoltage", "number": 7000 }
                              ]
                            }
                          ]
                        }
                      ]
                    }
                  ]
                }
              ]
            }
            """;

        /// <summary>
        /// Прежний формат сохраняет границы блоков, виды столбцов и границы
        /// напряжения. Регистр имен свойств остается нечувствительным
        /// </summary>
        /// <param name="upperCase">Имена свойств записаны
        /// в верхнем регистре</param>
        [TestCase(false)]
        [TestCase(true)]
        public void Parse_LegacyJson_KeepsBlocksAndBounds(bool upperCase)
        {
            string json = upperCase
                ? LayoutJson.Replace("powerSystems", "POWERSYSTEMS")
                    .Replace("blocks", "BLOCKS")
                        .Replace("controlPoints", "CONTROLPOINTS")
                : LayoutJson;

            HourlyLayout layout = HourlyLayout.Parse(json);

            Assert.That(layout.PowerSystems[0].Blocks.Count, Is.EqualTo(2));
            Assert.That(layout.PowerSystems[0].Blocks[0][0].Name,
                Is.EqualTo("Барнаульская"));
            Assert.That(layout.PowerSystems[0].Blocks[1][0].LowerVoltageBound,
                Is.EqualTo(220));
            Assert.That(layout.GetObservedObjects().NodeNumbers,
                Is.EqualTo(new[] { 564, 7000 }));
            Assert.That(layout.GetObservedObjects().ReactorNumbers,
                Is.EqualTo(new[] { 9 }));
        }

        /// <summary>
        /// Отсутствующий либо пустой вместо массива controlPoints
        /// не превращается в корректный блок при преобразовании
        /// </summary>
        /// <param name="remove">Удалить свойство, иначе присвоить null</param>
        [TestCase(false)]
        [TestCase(true)]
        public void Parse_MissingControlPoints_RejectsBlock(bool remove)
        {
            JsonNode root = JsonNode.Parse(LayoutJson)!;
            JsonObject block =
                root["powerSystems"]![0]!["blocks"]![0]!.AsObject();

            if (remove)
            {
                block.Remove("controlPoints");
            }
            else
            {
                block["controlPoints"] = null;
            }

            Assert.Throws<InvalidDataException>(() =>
                HourlyLayout.Parse(root.ToJsonString()));
        }

        /// <summary>
        /// Сохранение узла использует прежний JSON, сохраняет блоки и
        /// посторонние свойства без добавления служебных классов
        /// </summary>
        [Test]
        public void SaveMainNode_KeepsLegacyJsonStructureAndExtraProperties()
        {
            string directory = Path.Combine(Path.GetTempPath(),
                "vrdo_layout_" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
            string path = Path.Combine(directory, "hourly-layout.json");

            try
            {
                File.WriteAllText(path, LayoutJson);
                var scenario = new RegulationScenario();
                var service = new ControlPointNodeService(
                    scenario.Repository, new HourlyLayoutStorage(path),
                    scenario.Protocol);

                var saved = service.Save(1, 565, null);
                JsonNode root = JsonNode.Parse(File.ReadAllText(path))!;
                JsonArray blocks =
                    root["powerSystems"]![0]!["blocks"]!.AsArray();

                Assert.That(blocks.Count, Is.EqualTo(2));

                Assert.That(blocks[0]!["note"]!.GetValue<string>(),
                    Is.EqualTo("сохранить"));

                Assert.That(blocks[0]!["controlPoints"],
                    Is.TypeOf<JsonArray>());

                Assert.That(saved.Layout.PowerSystems[0].Blocks[0][0]
                    .Groups[0].Columns[0].Number, Is.EqualTo(565));

                var loaded = HourlyLayout.Parse(
                    new HourlyLayoutStorage(path).Read());

                Assert.That(loaded.PowerSystems[0].Blocks[1][0].Name,
                    Is.EqualTo("КП 220 кВ"));
            }
            finally
            {
                Directory.Delete(directory, true);
            }
        }

        /// <summary>
        /// Совпадающие номера узлов двух сеансов разрешаются через разные
        /// идентификаторы КП, графики и каталоги
        /// </summary>
        [Test]
        public void Comparison_SameNodeDifferentPointIds_KeepsSourceIndexes()
        {
            SessionData first = CreateSession(1, 495, "ПС первого расчета");
            SessionData second = CreateSession(42, 510, "ПС второго расчета");

            var firstResult = new CalculationResult(1, DateTime.Now,
                DateTime.Now, first, first.InitialRegime,
                Array.Empty<UnresolvedViolation>());

            var secondResult = new CalculationResult(2, DateTime.Now,
                DateTime.Now, second, second.InitialRegime,
                Array.Empty<UnresolvedViolation>());

            HourlyLayout layout = HourlyLayout.Parse(LayoutJson);
            var point = layout.PowerSystems[0].Blocks[0][0];

            var model = HourlyTableModel.CreateComparison(layout,
                firstResult, secondResult);

            Assert.That(model.Sources[0].Regime,
                Is.SameAs(firstResult.After));
            Assert.That(model.Sources[1].Regime,
                Is.SameAs(secondResult.After));
            Assert.That(model.GetBounds(0, point, 564, 1).LowerBound,
                Is.EqualTo(495));
            Assert.That(model.GetBounds(1, point, 564, 1).LowerBound,
                Is.EqualTo(510));
            Assert.That(model.GetObjectName(point.Groups[0].Columns[0]),
                Is.EqualTo("ПС первого расчета" + Environment.NewLine
                    + "ПС второго расчета"));
            string description = model.GetControlPointDescription(point);
            Assert.That(description,
                Does.Contain("Сверху: ПС первого расчета (495 - 515)"));
            Assert.That(description,
                Does.Contain("Снизу: ПС второго расчета (510 - 530)"));
        }

        /// <summary>
        /// Создает независимый сеанс с заданным КП и каталогом
        /// </summary>
        /// <param name="pointId">Идентификатор КП для того же узла</param>
        /// <param name="lower">Нижняя граница графика</param>
        /// <param name="name">Наименование узла в каталоге МТ</param>
        /// <returns>Данные отдельного сеанса</returns>
        private static SessionData CreateSession(int pointId, double lower,
            string name)
        {
            SessionData source = new RegulationScenario().CreateSession();

            var point = new ControlPoint(pointId, 1, "КП",
                source.ControlPoints[0].Nodes, 500);

            var bounds = Enumerable.Range(1, 24).Select(hour =>
                new VoltageBounds(pointId, hour, lower, lower + 20,
                    DateTime.Now));

            var catalog = new MegapointCatalog(new Dictionary<int, string>
            {
                [564] = name
            }, new Dictionary<int, string>(), new MegapointGenerator[0]);

            return new SessionData(source.MegapointPath, source.SmpSmzuPath,
                source.SmpSmzuDocument, source.PowerSystems, new[] { point },
                source.Devices, new VoltageSchedule(bounds),
                source.InitialRegime, new Dictionary<int, int>(),
                source.FixedDeviceHours, source.LoadedAt, catalog);
        }
    }
}
