using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using NUnit.Framework;
using VrdoPdg.Infrastructure;
using VrdoPdg.Model;
using VrdoPdg.Model.Entities;
using VrdoPdg.View.Layout;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Проверки изменения схемы JSON при смене
    /// основного узла контрольного пункта
    /// </summary>
    [TestFixture]
    public sealed class LayoutStorageEdgeTests
    {
        /// <summary>
        /// Изолированный временный каталог файлов текущего теста
        /// </summary>
        private string _root = string.Empty;

        /// <summary>
        /// Полный путь к файлу, изменяемому только в пределах текущего теста
        /// </summary>
        private string _path = string.Empty;

        /// <summary>
        /// Соответствие идентификаторов и названий энергосистем тестовой схемы
        /// </summary>
        private static readonly Dictionary<int, string> Systems =
            new()
            { [1] = "ОЭС Сибири" };

        /// <summary>
        /// Создает изолированные файлы и исходные данные для одного теста
        /// </summary>
        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "vrdo_json_" +
                Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
            _path = Path.Combine(_root, "hourly-layout.json");
        }

        /// <summary>
        /// Освобождает ресурсы и удаляет временные файлы текущего теста
        /// </summary>
        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_root, true);
        }

        /// <summary>
        /// Проверяет поиск существующего КП, создание недостающих разделов
        /// и удаление дублирующих столбцов
        /// </summary>
        /// <param name="mode">Вариант проверяемого сценария</param>
        [TestCase("empty")]
        [TestCase("system")]
        [TestCase("alias")]
        [TestCase("duplicate-column")]
        [TestCase("new-column")]
        public void Save_UpdatesMatchingPointOrCreatesMissingStructure(
            string mode)
        {
            JsonNode document = JsonNode.Parse("""
                {
                    "lowerVoltageBound":500,
                    "upperVoltageBound":525,
                    "powerSystems":[
                    {
                        "name":"ОЭС Сибири",
                        "blocks":[
                        {
                            "controlPoints":[
                            {
                                "name":"КП",
                                "groups":[
                                {
                                    "caption":"U сш",
                                    "columns":[
                                    {
                                        "kind":"BusVoltage",
                                        "number":564
                                    }]
                                }]
                            }]
                        }]
                    }]
                }
                """)!;

            var points = document["powerSystems"]![0]!["blocks"]![0]!
                ["controlPoints"]!.AsArray();
            var columns = points[0]!["groups"]![0]!["columns"]!.AsArray();

            if (mode == "empty")
            {
                document["powerSystems"]!.AsArray().Clear();
            }

            if (mode == "system")
            {
                points.Clear();
            }

            if (mode == "alias")
            {
                points[0]!["name"] = "Псевдоним";
            }

            if (mode == "duplicate-column")
            {
                columns.Add(new JsonObject
                {
                    ["kind"] = "BusVoltage",
                    ["number"] = 565
                });
            }

            if (mode == "new-column")
            {
                columns[0]!["number"] = 600;
            }

            File.WriteAllText(_path, document.ToJsonString());
            var before = Point("КП", 564);
            var after = Point("КП", 565);
            var storage = new HourlyLayoutStorage(_path);

            storage.UpdateMainNode(Systems, save =>
            {
                save(before, after);
                return after;
            }, json => HourlyLayout.Parse(json));

            var layout = HourlyLayout.Parse(storage.Read());
            var numbers = layout.GetObservedObjects().NodeNumbers;
            Assert.That(numbers, Does.Contain(565));
            Assert.That(numbers, Does.Not.Contain(564));

            if (mode == "new-column")
            {
                Assert.That(numbers, Does.Contain(600));
            }

            if (mode == "duplicate-column")
            {
                var saved = JsonNode.Parse(storage.Read())!;
                Assert.That(saved["powerSystems"]![0]!["blocks"]![0]!
                    ["controlPoints"]![0]!["groups"]![0]!["columns"]!
                        .AsArray(), Has.Count.EqualTo(1));
            }
        }

        /// <summary>
        /// Проверяет добавление первого основного узла с сохранением
        /// остальных столбцов и отсутствия BOM
        /// </summary>
        [Test]
        public void Save_PointWithoutPreviousMainNodeKeepsOtherColumns()
        {
            File.WriteAllText(_path, """
                {
                    "lowerVoltageBound":500,
                    "upperVoltageBound":525,
                    "powerSystems":[
                    {
                        "name":"ОЭС Сибири",
                        "blocks":[
                        {
                            "controlPoints":[
                            {
                                "name":"КП",
                                "groups":[
                                {
                                    "caption":"U сш",
                                    "columns":[
                                    {
                                        "kind":"BusVoltage",
                                        "number":600
                                    },
                                    {
                                        "kind":"GeneratorVoltage",
                                        "number":601
                                    }]
                                }]
                            }]
                        }]
                    }]
                }
                """, new System.Text.UTF8Encoding(false));

            var before =
                new ControlPoint(1, 1, "КП", []);
            var after = Point("КП", 565);
            var storage = new HourlyLayoutStorage(_path);
            storage.UpdateMainNode(Systems, save =>
                {
                    save(before, after);
                    return after;
                }, json => HourlyLayout.Parse(json));

            var numbers = HourlyLayout.Parse(
                storage.Read()).GetObservedObjects().NodeNumbers;
            Assert.That(numbers, Does.Contain(565));
            Assert.That(numbers, Does.Contain(600));
            Assert.That(numbers, Does.Contain(601));
            Assert.That(File.ReadAllBytes(_path).Take(3),
                Is.Not.EqualTo(new byte[] { 0xEF, 0xBB, 0xBF }));
        }

        /// <summary>
        /// Проверяет отказ изменения схемы при неоднозначном КП или
        /// неизвестной энергосистеме
        /// </summary>
        /// <param name="ambiguous">Признак неоднозначного КП;
        /// иначе проверяется отсутствие энергосистемы</param>
        [TestCase(true)]
        [TestCase(false)]
        public void Save_RejectsAmbiguousPointOrMissingPowerSystem(
            bool ambiguous)
        {
            string point = "{\"name\":\"КП\",\"groups\":[]}";

            File.WriteAllText(_path,
                "{\"lowerVoltageBound\":500,\"upperVoltageBound\":525," +
                "\"powerSystems\":[{\"name\":\"Система\",\"blocks\":[{" +
                "\"controlPoints\":[" + (ambiguous ? point + "," + point : "")
                + "]}]}]}");
            byte[] original = File.ReadAllBytes(_path);
            var storage = new HourlyLayoutStorage(_path);

            Assert.Throws<VrdoException>(() => storage.UpdateMainNode(
                new Dictionary<int, string>(), save =>
                {
                    var after = Point("КП", 565);
                    save(Point("КП", 564), after);
                    return after;
                }, json => HourlyLayout.Parse(json)));

            Assert.That(File.ReadAllBytes(_path), Is.EqualTo(original));
        }

        /// <summary>
        /// Проверяет сохранение причины ввода-вывода при чтении
        /// отсутствующего файла схемы
        /// </summary>
        [Test]
        public void Read_MissingFileRetainsIOException()
        {
            var error = Assert.Throws<InvalidDataException>(() =>
                new HourlyLayoutStorage(_path).Read())!;
            Assert.That(
                error.InnerException, Is.TypeOf<FileNotFoundException>());
        }

        /// <summary>
        /// Создает контрольный пункт с заданным именем и основным узлом
        /// для проверки схемы JSON
        /// </summary>
        /// <param name="name">Название создаваемого контрольного пункта</param>
        /// <param name="node">Номер узла в тестовой МТ или записи CSV</param>
        /// <returns>Задача выполнения тестового сценария и
        /// проверок его результата</returns>
        private static ControlPoint Point(string name, int node) =>
            new(1, 1, name,
                [new ControlPointNode(node, true)]);
    }
}
