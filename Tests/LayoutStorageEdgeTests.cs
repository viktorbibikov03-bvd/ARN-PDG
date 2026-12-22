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
    /// 
    /// </summary>
    [TestFixture]
    public sealed class LayoutStorageEdgeTests
    {
        /// <summary>
        /// 
        /// </summary>
        private string _root = string.Empty;

        /// <summary>
        /// 
        /// </summary>
        private string _path = string.Empty;

        /// <summary>
        /// 
        /// </summary>
        private static readonly Dictionary<int, string> Systems =
            new Dictionary<int, string> { [1] = "ОЭС Сибири" };

        /// <summary>
        /// 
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
        /// 
        /// </summary>
        [TearDown]
        public void TearDown()
        {
            Directory.Delete(_root, true);
        }

        /// <summary>
        /// 
        /// </summary>
        /// <param name="mode"></param>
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
        /// 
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
                new ControlPoint(1, 1, "КП", Array.Empty<ControlPointNode>());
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
        /// 
        /// </summary>
        /// <param name="ambiguous"></param>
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
        /// 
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
        /// 
        /// </summary>
        /// <param name="name"></param>
        /// <param name="node"></param>
        /// <returns></returns>
        private static ControlPoint Point(string name, int node) =>
            new ControlPoint(1, 1, name,
                new[] { new ControlPointNode(node, true) });
    }
}
