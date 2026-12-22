using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.InteropServices;
using ASTRALib;
using NUnit.Framework;
using VrdoPdg.Infrastructure.Bars;
using VrdoPdg.Tests.Fakes;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Проверки таблиц и отказов адаптера ASTRALib через управляемые
    /// подмены COM-интерфейсов
    /// </summary>
    [TestFixture]
    [SuppressMessage("Interoperability", "CA1416",
        Justification = "COM-интерфейсы заменены управляемыми таблицами.")]
    public sealed class RastrAdapterEdgeTests
    {
        /// <summary>
        /// Проверяет каталог и состояния узлов, реакторов и генераторов,
        /// включая отсутствующие и отключенные элементы
        /// </summary>
        [Test]
        public void CatalogAndStates_ReadAllThreeTables()
        {
            using var adapter = Adapter(
                out var nodes, out var reactors, out var generators);
            var catalog = adapter.ReadCatalog();
            Assert.That(catalog.GetNodeName(564), Is.EqualTo("Узел"));
            Assert.That(catalog.GetReactorName(9), Is.EqualTo("Реактор"));
            Assert.That(catalog.GetGenerator(13)!.NodeNumber, Is.EqualTo(564));
            var node = adapter.GetNodeState(564)!;
            Assert.That(node.IsOn, Is.True);
            Assert.That(node.Voltage, Is.EqualTo(510));
            var controlled = adapter.GetControlledDevice(564)!;
            Assert.That(controlled.ReactivePower, Is.EqualTo(10));
            Assert.That(controlled.MinReactivePower, Is.EqualTo(-100));
            Assert.That(controlled.MaxReactivePower, Is.EqualTo(100));
            var generator = adapter.GetGenerator(13)!;
            Assert.That(generator.IsOn, Is.True);
            Assert.That(generator.SetVoltage, Is.EqualTo(515));
            Assert.That(adapter.GetSwitchedDevice(9)!.IsOn, Is.True);
            Assert.That(adapter.GetNodeState(999), Is.Null);
            Assert.That(adapter.GetControlledDevice(999), Is.Null);
            Assert.That(adapter.GetGenerator(999), Is.Null);
            Assert.That(adapter.GetSwitchedDevice(999), Is.Null);
            generators["Node"] = 999;
            Assert.That(adapter.GetGenerator(13), Is.Null);
            generators["Node"] = 564;
            nodes["sta"] = true;
            Assert.That(adapter.GetGenerator(13)!.IsOn, Is.False);
            nodes["sta"] = false;
            generators["sta"] = true;
            Assert.That(adapter.GetGenerator(13)!.IsOn, Is.False);
            adapter.SetSwitchedDeviceState(9, false);
            Assert.That(reactors["sta"], Is.EqualTo(true));
            adapter.UndoLastChange();
            Assert.That(reactors["sta"], Is.EqualTo(false));
        }

        /// <summary>
        /// Проверяет диагностические результаты при закрытом адаптере,
        /// отсутствующей таблице или неизвестном номере элемента
        /// </summary>
        [Test]
        public void MissingTablesAndRowsGiveExplicitResults()
        {
            using var adapter = new RastrAdapter();
            Assert.Throws<InvalidOperationException>(() =>
                adapter.ReadCatalog());
            Assert.Throws<InvalidOperationException>(() =>
                adapter.GetNodeVoltage(1));
            Assert.Throws<InvalidOperationException>(() =>
                adapter.CalculateRegime());
            Assert.Throws<InvalidOperationException>(() =>
                adapter.SetSwitchedDeviceState(9, true));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                adapter.ReadSavedHour(0));
            Assert.Throws<ArgumentOutOfRangeException>(() =>
                adapter.ReadSavedHour(25));
            Assert.That(adapter.GetSwitchedDevice(1), Is.Null);
            using var populated = Adapter(out _, out _, out _);
            Assert.Throws<InvalidOperationException>(() =>
                populated.SetNodeSetVoltage(999, 510));
            Assert.Throws<InvalidOperationException>(() =>
                populated.SetSwitchedDeviceState(999, true));
        }

        /// <summary>
        /// Проверяет откат уже записанных пределов Q при отказе записи
        /// задания напряжения
        /// </summary>
        [Test]
        public void ControlledVoltage_PartialWriteIsUndoneOnFailure()
        {
            bool fail = true;
            using var adapter = Adapter(out var nodes, out _, out _,
                name => name == "vzd" && fail);

            Assert.Throws<COMException>(() =>
                adapter.SetControlledDeviceVoltage(564, 520, -50, 50));
            Assert.That(nodes["qmin"], Is.EqualTo(-100d));
            Assert.That(nodes["qmax"], Is.EqualTo(100d));
            Assert.That(nodes["vzd"], Is.EqualTo(515d));
            fail = false;
            adapter.SetControlledDeviceVoltage(564, 520, -50, 50);
            adapter.UndoLastChange();
            Assert.That(nodes["qmin"], Is.EqualTo(-100d));
        }

        /// <summary>
        /// Проверяет отказ чтения сохраненного часа и значения по
        /// умолчанию для null/DBNull в ячейках
        /// </summary>
        [Test]
        public void ReadFailuresReturnFalseAndNullableCellsUseDefaults()
        {
            using var adapter =
                Adapter(out var nodes, out _, out _, failRead: true);
            Assert.That(adapter.ReadSavedHour(1), Is.False);
            nodes["sta"] = DBNull.Value;
            nodes["vras"] = DBNull.Value;
            nodes["name"] = DBNull.Value;
            nodes["qg"] = null;
            Assert.That(adapter.GetNodeState(564)!.Voltage, Is.Zero);
            Assert.That(adapter.GetControlledDevice(564)!.ReactivePower, Is.Zero);
            Assert.That(adapter.ReadCatalog().GetNodeName(564), Is.Empty);
            using var missingName = Adapter(out var noName, out _, out _);
            noName.Remove("name");
            Assert.That(missingName.ReadCatalog().GetNodeName(564), Is.Empty);
        }

        /// <summary>
        /// Проверяет обработку отсутствующей COM-таблицы с сохранением
        /// диагностической причины
        /// </summary>
        /// <exception cref="COMException">Подмена имитирует отсутствие
        /// COM-таблицы, столбца либо отказ записи ячейки</exception>
        [Test]
        public void MissingComTableIsReportedWithoutLosingOriginalFailure()
        {
            var tables = DelegateProxy.For<Tables>((_, _) =>
                throw new COMException("Нет таблицы"));
            var rastr = DelegateProxy.For<IRastr>((_, _) => tables);
            using var adapter = new RastrAdapter();
            typeof(RastrAdapter).GetField("_rastr", BindingFlags.NonPublic |
                BindingFlags.Instance)!.SetValue(adapter, rastr);

            Assert.DoesNotThrow(() => typeof(RastrAdapter).GetMethod(
                "RefreshTables", BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(adapter, null));
            Assert.Throws<InvalidOperationException>(() => adapter.ReadCatalog());
        }

        /// <summary>
        /// Создает адаптер над управляемыми таблицами узлов, реакторов и
        /// генераторов с заданными отказами
        /// </summary>
        /// <param name="nodes">Возвращаемые изменяемые ячейки
        /// таблицы узлов</param>
        /// <param name="reactors">Возвращаемые изменяемые ячейки
        /// таблицы реакторов</param>
        /// <param name="generators">Возвращаемые изменяемые ячейки
        /// таблицы генераторов</param>
        /// <param name="failWrite">Условие имитации отказа записи
        /// по имени столбца</param>
        /// <param name="failRead">Нужно ли имитировать неуспешный код
        /// чтения сохраненного часа</param>
        /// <returns>Адаптер над подготовленными управляемыми таблицами</returns>
        /// <exception cref="NotSupportedException">Подмена выдает исключение
        /// при обращении к неподдерживаемой операции внешнего интерфейса</exception>
        private static RastrAdapter Adapter(
            out Dictionary<string, object?> nodes,
            out Dictionary<string, object?> reactors,
            out Dictionary<string, object?> generators,
            Func<string, bool>? failWrite = null, bool failRead = false)
        {
            nodes = new Dictionary<string, object?>
            {
                ["ny"] = 564, ["name"] = " Узел ", ["sta"] = false,
                ["vras"] = 510d, ["vzd"] = 515d, ["qg"] = 10d,
                ["qmin"] = -100d, ["qmax"] = 100d, ["uhom"] = 500d
            };
            reactors = new Dictionary<string, object?>
                { ["Id"] = 9, ["Name"] = "Реактор", ["sta"] = false,
                    ["b"] = -100d, ["Qr"] = -30d };
            generators = new Dictionary<string, object?>
                { ["Num"] = 13, ["Node"] = 564, ["Name"] = "ТГ",
                    ["sta"] = false };
            var nodeTable = Table(nodes, failWrite);
            var reactorTable = Table(reactors, null);
            var generatorTable = Table(generators, null);
            var tables = DelegateProxy.For<Tables>((_, args) =>
                (string)args![0]! switch
                {
                    "node" => nodeTable, "Reactors" => reactorTable,
                    "Generator" => generatorTable, _ => null
                });
            var rastr = DelegateProxy.For<IRastr>((method, _) =>
                method.Name switch
                {
                    "get_Tables" => tables,
                    "ReadPnt" => failRead
                        ? (RastrRetCode)1
                        : RastrRetCode.AST_OK,
                    _ => throw new NotSupportedException(method.Name)
                });
            var result = new RastrAdapter();

            typeof(RastrAdapter).GetField("_rastr", BindingFlags.NonPublic |
                BindingFlags.Instance)!.SetValue(result, rastr);
            typeof(RastrAdapter).GetMethod("RefreshTables",
                BindingFlags.NonPublic | BindingFlags.Instance)!
                    .Invoke(result, null);

            return result;
        }

        /// <summary>
        /// Создает управляемую COM-таблицу с доступом к
        /// изменяемым ячейкам теста</summary>
        /// <param name="cells">Изменяемые значения ячеек по
        /// именам столбцов</param>
        /// <param name="fail">Условие имитации отказа записи
        /// по имени столбца</param>
        /// <returns>Подмена COM-таблицы с заданными ячейками</returns>
        /// <exception cref="COMException">Подмена имитирует отсутствие
        /// COM-таблицы, столбца либо отказ записи ячейки</exception>
        private static ITable Table(Dictionary<string, object?> cells,
            Func<string, bool>? fail)
        {
            var columns = DelegateProxy.For<Cols>((_, args) =>
            {
                string name = (string)args![0]!;

                if (!cells.TryGetValue(name, out object? _))
                {
                    throw new COMException("Нет столбца");
                }

                return DelegateProxy.For<ICol>((method, values) =>
                {
                    if (method.Name == "set_Z")
                    {
                        if (fail?.Invoke(name) == true &&
                            !Equals(cells[name], values![1]))
                        {
                            throw new COMException("Запись запрещена");
                        }

                        cells[name] = values![1];
                        return null;
                    }
                    return cells[name];
                });
            });

            return DelegateProxy.For<ITable>((method, _) =>
                method.Name == "get_Cols" ? (object)columns : 1);
        }
    }
}
