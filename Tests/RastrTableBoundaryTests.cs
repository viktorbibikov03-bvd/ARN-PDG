using System;
using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;
using ASTRALib;
using NUnit.Framework;
using VrdoPdg.Infrastructure.Bars;
using VrdoPdg.Tests.Fakes;

namespace VrdoPdg.Tests
{
    /// <summary>
    /// Отсутствующие таблицы, отключенные узлы и значения COM-ячеек
    /// </summary>
    [TestFixture]
    [SuppressMessage("Interoperability", "CA1416",
        Justification = "Интерфейсы ASTRALib заменены управляемыми таблицами.")]
    public sealed class RastrTableBoundaryTests
    {
        /// <summary>
        /// Проверяет работу без таблиц реакторов/генераторов,
        /// отсутствие напряжения отключенного узла и откат пустой ячейки
        /// </summary>
        [Test]
        public void Adapter_OptionalTablesAndDisconnectedNodeAreSupported()
        {
            var cells = new Dictionary<string, object?>
            {
                ["ny"] = 564, ["name"] = "Узел", ["sta"] = true,
                ["vras"] = 999d, ["vzd"] = null, ["qmin"] = 0d,
                ["uhom"] = 500d
            };
            var table = Table(cells);
            var tables = DelegateProxy.For<Tables>((_, args) =>
                (string)args![0]! == "node" ? table : null);
            var rastr = DelegateProxy.For<IRastr>((method, _) =>
                method.Name == "get_Tables" ? tables : null);
            using var adapter = new RastrAdapter(() => rastr, _ => { });
            adapter.Open("managed.mptsmz");
            var catalog = adapter.ReadCatalog();

            Assert.That(catalog.GetNodeName(564), Is.EqualTo("Узел"));
            Assert.That(catalog.GetGenerator(13), Is.Null);
            Assert.That(adapter.GetGenerator(13), Is.Null);
            Assert.That(adapter.GetSwitchedDevice(9), Is.Null);
            Assert.That(adapter.GetNodeVoltage(564), Is.Null);
            Assert.That(adapter.GetNodeVoltage(999), Is.Null);
            Assert.That(adapter.GetNodeState(564)!.Voltage, Is.Zero);
            Assert.That(adapter.GetNodeState(564)!.IsOn, Is.False);
            adapter.UndoLastChange();
            adapter.SetNodeSetVoltage(564, 510);
            Assert.That(cells["vzd"], Is.EqualTo(510));
            adapter.UndoLastChange();
            Assert.That(cells["vzd"], Is.EqualTo(0));
        }

        /// <summary>
        /// Проверяет преобразование пустого ключа в ноль и сохранение
        /// первой строки при повторных ключах
        /// </summary>
        /// <param name="kind">Вариант проверяемого значения или устройства</param>
        [TestCase("null")]
        [TestCase("dbnull")]
        public void Table_NullKeysUseZeroAndDuplicateKeysKeepFirstRow(
            string kind)
        {
            object? key = kind == "null"
                ? null
                : DBNull.Value;
            var cells = new Dictionary<string, object?> { ["key"] = key };
            var table = Open(Table(cells, 2));

            Assert.That(table.Rows, Has.Count.EqualTo(1));
            Assert.That(table.TryFindRow(0, out int row), Is.True);
            Assert.That(row, Is.Zero);
        }

        /// <summary>
        /// Проверяет нормализацию null, DBNull и отсутствующего
        /// строкового представления ячейки
        /// </summary>
        /// <param name="kind">Вариант проверяемого значения или устройства</param>
        [TestCase("null")]
        [TestCase("dbnull")]
        [TestCase("null-text")]
        public void Table_NullTextIsNormalizedToEmptyString(string kind)
        {
            object? text = kind switch
            {
                "null" => null,
                "dbnull" => DBNull.Value,
                _ => new NullText()
            };
            var table = Open(Table(new Dictionary<string, object?>
            {
                ["key"] = 1,
                ["name"] = text
            }));

            Assert.That(table.ReadString("name", 0), Is.Empty);
        }

        /// <summary>
        /// Открывает управляемую таблицу через подмену ASTRALib и строит
        /// индекс строк по ключу
        /// </summary>
        /// <param name="table">Подмена таблицы, которую должен вернуть
        /// объект ASTRALib</param>
        /// <returns>Таблица с индексом строк по ключевому столбцу</returns>
        private static RastrTable Open(ITable table)
        {
            var tables = DelegateProxy.For<Tables>((_, _) => table);
            var rastr = DelegateProxy.For<IRastr>((_, _) => tables);

            return RastrTable.TryOpen(rastr, "test", "key")!;
        }

        /// <summary>
        /// Создает управляемую COM-таблицу с доступом к
        /// изменяемым ячейкам теста
        /// </summary>
        /// <param name="cells">Изменяемые значения ячеек по именам столбцов</param>
        /// <param name="count">Число строк управляемой подмены таблицы</param>
        /// <returns>Подмена COM-таблицы с заданными ячейками</returns>
        private static ITable Table(Dictionary<string, object?> cells,
            int count = 1)
        {
            var columns = DelegateProxy.For<Cols>((_, args) =>
            {
                string name = (string)args![0]!;

                return DelegateProxy.For<ICol>((method, values) =>
                {
                    if (method.Name != "set_Z")
                    {
                        return cells[name];
                    }
                    cells[name] = values![1];
                    return null;
                });
            });
            return DelegateProxy.For<ITable>((method, _) =>
                method.Name == "get_Cols" ? (object)columns : count);
        }

        /// <summary>
        /// Значение COM-ячейки, возвращающее null при преобразовании в строку
        /// </summary>
        private sealed class NullText
        {
            public override string ToString() => null!;
        }
    }
}
